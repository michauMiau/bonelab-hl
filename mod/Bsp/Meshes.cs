namespace HL1MapLoader.Bsp;

public sealed class FaceMesh
{
    public string Texture = "";
    public int TexWidth;
    public int TexHeight;
    public BspVector3[] Positions = Array.Empty<BspVector3>();
    public BspVector2[] TexUv = Array.Empty<BspVector2>();
    public BspVector2[] LmUv = Array.Empty<BspVector2>();
    public int LmWidth;
    public int LmHeight;
    public byte[] LmSamples = Array.Empty<byte>();
    public bool Special;
    public int Lightofs;
    public int Numstyles = 1;
    public BspVector3 PlaneNormal;
    public int ModelIndex;

    internal float[] S = Array.Empty<float>();
    internal float[] T = Array.Empty<float>();
    internal int LmOriginS;
    internal int LmOriginT;
    internal float[] SAxis = Array.Empty<float>();
    internal float[] TAxis = Array.Empty<float>();
    internal float SOff;
    internal float TOff;

    public int LightmapBytes => LmWidth * LmHeight * 3;
}

public static class MeshBuilder
{
    public static int SkipNoTexinfo;
    public static int SkipNoMiptex;
    public static int SkipDegenerate;
    public static int SkipInvisible;
    public static readonly System.Collections.Generic.HashSet<string> SkippedTex = new();
    public static int SkipModelRange;
    public static int Built;

    public static string Skipped() => "skipped textures: " + string.Join(", ", SkippedTex);

    public static string Stats() =>
        $"faces built {Built}, dropped: model range {SkipModelRange}, texinfo {SkipNoTexinfo}, miptex {SkipNoMiptex}, degenerate {SkipDegenerate}, invisible {SkipInvisible}, transparent texels {HL1MapLoader.Unity.BakedAtlasBuilder.TransparentTexels}";

    public static List<FaceMesh> BuildAll(BspFile bsp)
    {
        var all = new List<FaceMesh>();
        LadderFaces.Clear();
        for (var mi = 0; mi < bsp.Models.Count; mi++)
            all.AddRange(BuildModel(bsp, mi));
        Reconcile(bsp, all);
        return all;
    }

    public static readonly List<FaceMesh> LadderFaces = new();

    public static bool IsLadder(FaceMesh m)
    {
        var n = m.Texture;
        if (string.IsNullOrEmpty(n) || n[0] != '{')
            return false;
        if (n.IndexOf("ladder", StringComparison.OrdinalIgnoreCase) < 0)
            return false;
        return Math.Abs(Unity.MapBuilder.ToUnityDir(m.PlaneNormal).y) < 0.2f;
    }

    public static bool ShowTriggers;
    public static bool IncludeInvisible;

    static bool SkipTexture(string name)
    {
        if (IncludeInvisible)
            return false;
        var n = name.ToLowerInvariant();
        if (n == "aaatrigger")
            return !ShowTriggers;
        return n == "skip" || n == "hint";
    }

    public static List<FaceMesh> BuildModel(BspFile bsp, int modelIndex)
    {
        var model = bsp.Models[modelIndex];
        var lighting = bsp.LightingLump;
        var outMeshes = new List<FaceMesh>();

        for (var fi = model.Firstface; fi < model.Firstface + model.Numfaces; fi++)
        {
            if (fi < 0 || fi >= bsp.Faces.Count)
            {
                SkipModelRange++;
                continue;
            }
            var face = bsp.Faces[fi];
            if (face.Texinfo < 0 || face.Texinfo >= bsp.Texinfo.Count)
            {
                SkipNoTexinfo++;
                continue;
            }
            var ti = bsp.Texinfo[face.Texinfo];
            if (ti.Miptex < 0 || ti.Miptex >= bsp.Miptexes.Count)
            {
                SkipNoMiptex++;
                continue;
            }
            var tex = bsp.Miptexes[ti.Miptex];
            if (SkipTexture(tex.Name))
            {
                SkipInvisible++;
                SkippedTex.Add(tex.Name);
                continue;
            }

            var idx = FaceVertexIndices(bsp, face);
            if (idx.Count < 3)
            {
                SkipDegenerate++;
                continue;
            }
            Built++;

            var pts = new float[idx.Count][];
            var sAxis = new[] { ti.Vecs[0], ti.Vecs[1], ti.Vecs[2] };
            var tAxis = new[] { ti.Vecs[4], ti.Vecs[5], ti.Vecs[6] };
            var s = new float[idx.Count];
            var t = new float[idx.Count];
            for (var i = 0; i < idx.Count; i++)
            {
                var v = bsp.Vertexes[idx[i]];
                pts[i] = new[] { v.X, v.Y, v.Z };
                s[i] = v.X * sAxis[0] + v.Y * sAxis[1] + v.Z * sAxis[2] + ti.Vecs[3];
                t[i] = v.X * tAxis[0] + v.Y * tAxis[1] + v.Z * tAxis[2] + ti.Vecs[7];
            }

            var positions = new BspVector3[idx.Count];
            for (var i = 0; i < idx.Count; i++)
                positions[i] = new BspVector3(pts[i][0], pts[i][1], pts[i][2]);

            var special = (ti.Flags & BspFile.TexSpecial) != 0;
            int lmW = 0, lmH = 0;
            int lmOriginS = 0, lmOriginT = 0;
            if (face.Lit && !special)
                (lmW, lmH, lmOriginS, lmOriginT) = LightmapExtents(s, t);

            var mesh = new FaceMesh
            {
                ModelIndex = modelIndex,
                Texture = tex.Name,
                TexWidth = tex.Width,
                TexHeight = tex.Height,
                Positions = positions,
                TexUv = BuildUv(positions.Length, s, t, tex.Width, tex.Height),
                Special = special,
                Lightofs = face.Lightofs,
                Numstyles = Math.Max(1, face.Numstyles),
                PlaneNormal = face.Planenum >= 0 && face.Planenum < bsp.Planes.Count
                    ? bsp.Planes[face.Planenum].Normal
                    : new BspVector3(0f, 0f, 1f),
                S = s,
                T = t,
                LmOriginS = lmOriginS,
                LmOriginT = lmOriginT,
                SAxis = sAxis,
                TAxis = tAxis,
                SOff = ti.Vecs[3],
                TOff = ti.Vecs[7],
            };
            if (lmW > 0)
                ApplyLightmap(mesh, lighting, lmW, lmH, lmOriginS, lmOriginT);
            outMeshes.Add(mesh);
            if (IsLadder(mesh))
                LadderFaces.Add(mesh);
        }
        return outMeshes;
    }

    public static List<int> FaceVertexIndices(BspFile bsp, Face face)
    {
        var outList = new List<int>(face.Numedges);
        for (var i = 0; i < face.Numedges; i++)
        {
            var at = face.Firstedge + i;
            if (at < 0 || at >= bsp.Surfedges.Count)
                break;
            var se = bsp.Surfedges[at];
            var e = Math.Abs(se);
            if (e >= bsp.Edges.Count)
                continue;
            var edge = bsp.Edges[e];
            outList.Add(se >= 0 ? edge.A : edge.B);
        }
        return outList;
    }

    static BspVector2[] BuildUv(int n, float[] s, float[] t, float w, float h)
    {
        var uv = new BspVector2[n];
        for (var i = 0; i < n; i++)
            uv[i] = new BspVector2(s[i] / w, t[i] / h);
        return uv;
    }

    static (int w, int h, int os, int ot) LightmapExtents(float[] s, float[] t)
    {
        var minS = SnapFloor(Min(s) / 16f);
        var minT = SnapFloor(Min(t) / 16f);
        var maxS = SnapCeil(Max(s) / 16f);
        var maxT = SnapCeil(Max(t) / 16f);
        return (maxS - minS + 1, maxT - minT + 1, minS, minT);
    }

    public static void ApplyLightmap(FaceMesh mesh, byte[] lighting, int w, int h, int os, int ot)
    {
        mesh.LmWidth = w;
        mesh.LmHeight = h;
        mesh.LmOriginS = os;
        mesh.LmOriginT = ot;
        var n = mesh.Positions.Length;
        var uv = new BspVector2[n];
        for (var i = 0; i < n; i++)
            uv[i] = new BspVector2(
                (mesh.S[i] / 16f - os + 0.5f) / w,
                (mesh.T[i] / 16f - ot + 0.5f) / h);
        mesh.LmUv = uv;

        var block = w * h * 3;
        var start = mesh.Lightofs;
        if (start < 0 || start + block > lighting.Length)
        {
            mesh.LmSamples = Array.Empty<byte>();
            return;
        }
        mesh.LmSamples = lighting.Skip(start).Take(block).ToArray();
    }

    static void Reconcile(BspFile bsp, List<FaceMesh> meshes)
    {
        var lit = meshes.Where(m => m.LmSamples.Length > 0).OrderBy(m => m.Lightofs).ToList();
        var lumpLen = bsp.Lumps[BspFile.LumpLighting].Len;
        var lighting = bsp.LightingLump;
        for (var i = 0; i < lit.Count; i++)
        {
            var mesh = lit[i];
            var end = i + 1 < lit.Count ? lit[i + 1].Lightofs : lumpLen;
            var target = (end - mesh.Lightofs) / (mesh.Numstyles * 3);
            if (mesh.LmWidth * mesh.LmHeight == target)
                continue;
            int bestW = 0, bestH = 0, bestCost = int.MaxValue;
            for (var dw = -2; dw <= 2; dw++)
            for (var dh = -2; dh <= 2; dh++)
            {
                if (dw == 0 && dh == 0)
                    continue;
                var cw = mesh.LmWidth + dw;
                var ch = mesh.LmHeight + dh;
                if (cw <= 0 || ch <= 0 || cw * ch != target)
                    continue;
                var cost = Math.Abs(dw) + Math.Abs(dh);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestW = cw;
                    bestH = ch;
                }
            }
            if (bestW > 0)
                ApplyLightmap(mesh, lighting, bestW, bestH, mesh.LmOriginS, mesh.LmOriginT);
        }
    }

    static float Min(float[] a)
    {
        var m = float.MaxValue;
        foreach (var v in a)
            if (v < m) m = v;
        return m;
    }

    static float Max(float[] a)
    {
        var m = float.MinValue;
        foreach (var v in a)
            if (v > m) m = v;
        return m;
    }

    static int SnapFloor(float x, float eps = 1e-3f)
    {
        var r = MathF.Round(x);
        return MathF.Abs(x - r) <= eps ? (int)r : (int)MathF.Floor(x);
    }

    static int SnapCeil(float x, float eps = 1e-3f)
    {
        var r = MathF.Round(x);
        return MathF.Abs(x - r) <= eps ? (int)r : (int)MathF.Ceiling(x);
    }
}

public readonly record struct BspVector2(float X, float Y);
