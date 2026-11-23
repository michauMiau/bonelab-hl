using HL1MapLoader.Bsp;
using UnityEngine;

namespace HL1MapLoader.Unity;

public static class MapBuilder
{
    public static float UnitScale = 0.0254f;

    public static GameObject Build(BspFile bsp, List<FaceMesh> meshes, BakedAtlas atlas, Transform parent, System.Action<string> log = null)
    {
        _shaderLog = log;
        var shader = FindShader();
        if (shader is null)
            throw new InvalidOperationException("no usable shader found");

        var root = new GameObject("HL1Map");
        root.transform.SetParent(parent, false);
        if (RenderLayer >= 0)
            SetLayer(root, RenderLayer);

        foreach (var page in atlas.Pages)
        {
            var go = new GameObject("Atlas" + page.Size);
            go.transform.SetParent(root.transform, false);
            var mesh = BuildMesh(page, meshes, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            var mat = new Material(shader) { name = "HL1Atlas" + page.Size };
            var tex = CreateTexture(page);
            foreach (var prop in new[] { "_MainTex", "_BaseMap", "_Texture" })
                mat.SetTexture(prop, tex);
            mat.SetFloat("_Cull", 0f);
            mat.SetFloat("_ZWrite", 1f);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.SetFloat("_Cutoff", AlphaCutoff);
            mat.renderQueue = 2450;
            if (mat.HasProperty("_AlphaClip"))
                mat.SetFloat("_AlphaClip", 1f);
            mat.EnableKeyword("_ALPHATEST_ON");
            log?.Invoke($"material props: hasCutoff {mat.HasProperty("_Cutoff")} hasBaseMap {mat.HasProperty("_BaseMap")} hasMainTex {mat.HasProperty("_MainTex")} queue {mat.renderQueue}");
            foreach (var sh in new[] { "Universal Render Pipeline/Unlit", "Sprites/Default", "Universal Render Pipeline/Lit (PBR Workflow)", "SLZ/Falloff", "Unlit/Texture" })
            {
                var found = Shader.Find(sh);
                if (found is null) { log?.Invoke($"probe {sh}: NOT FOUND"); continue; }
                var probe = new Material(found);
                log?.Invoke($"probe {sh}: Cutoff {probe.HasProperty("_Cutoff")} AlphaClip {probe.HasProperty("_AlphaClip")} Surface {probe.HasProperty("_Surface")} BlendMode {probe.HasProperty("_BlendMode")} EmissionMap {probe.HasProperty("_EmissionMap")} BaseColor {probe.HasProperty("_BaseColor")} Alpha {probe.HasProperty("_Alpha")}");
                UnityEngine.Object.Destroy(probe);
            }
            log?.Invoke($"alpha test: shader {mat.shader.name} keyword {mat.IsKeywordEnabled("_ALPHATEST_ON")} cutoff {mat.GetFloat("_Cutoff")}");
            mr.sharedMaterial = mat;
            var col = go.AddComponent<MeshCollider>();
            if (ApplySurfaces)
            if (ApplySurfaces && page.Rects.Count > 0)
                Unity.SurfaceMapper.Apply(mf, meshes[page.Rects[0].MeshIndex].Texture, log);
            col.sharedMesh = ColliderMesh != null ? ColliderMesh : mesh;
            if (page == atlas.Pages[0])
            {
                LogPageStats(page, log);
                log?.Invoke($"shader {shader?.name ?? "NULL"}, uv {UvRange(mesh)}, mainTex set: {mat.mainTexture != null}");
                log?.Invoke($"cutout quads: {HolesQuads} (real holes for cutout textures)");
                if (DumpAtlas)
                    DumpPage(page, 0);
            }
        }
        BuildLadders(root, log);
        return root;
    }

    /// <summary>
    /// A { texture is a cutout: the transparent texels must be real holes, because
    /// the shader's alpha test does not clip in game. Emit one quad per opaque
    /// horizontal run, positioned by the face's own texture axes.
    /// </summary>
    static void BuildHoles(Page page, PageRect r, FaceMesh m, bool flip, Vector3 normal,
        Il2CppSystem.Collections.Generic.List<Vector3> verts,
        Il2CppSystem.Collections.Generic.List<Vector2> uvs,
        Il2CppSystem.Collections.Generic.List<Vector3> normals,
        Il2CppSystem.Collections.Generic.List<int> tris)
    {
        var sl2 = m.SAxis[0] * m.SAxis[0] + m.SAxis[1] * m.SAxis[1] + m.SAxis[2] * m.SAxis[2];
        var tl2 = m.TAxis[0] * m.TAxis[0] + m.TAxis[1] * m.TAxis[1] + m.TAxis[2] * m.TAxis[2];
        if (sl2 < 1e-12f || tl2 < 1e-12f || m.Positions.Length == 0)
            return;
        var s0 = m.S[0];
        var t0 = m.T[0];
        var n = m.Positions.Length;
        Vector3 P(float s, float t)
        {
            for (var i = 1; i + 1 < n; i++)
            {
                var ax = m.S[0]; var ay = m.T[0];
                var bx = m.S[i]; var by = m.T[i];
                var cx = m.S[i + 1]; var cy = m.T[i + 1];
                var d = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy);
                if (Math.Abs(d) < 1e-12f) continue;
                var u = ((by - cy) * (s - cx) + (cx - bx) * (t - cy)) / d;
                var v = ((cy - ay) * (s - cx) + (ax - cx) * (t - cy)) / d;
                var w = 1f - u - v;
                if (u < -0.01f || v < -0.01f || w < -0.01f) continue;
                var p0 = m.Positions[0]; var p1 = m.Positions[i]; var p2 = m.Positions[i + 1];
                return ToUnityPoint(new Bsp.BspVector3(
                    p0.X * w + p1.X * u + p2.X * v,
                    p0.Y * w + p1.Y * u + p2.Y * v,
                    p0.Z * w + p1.Z * u + p2.Z * v));
            }
            return ToUnityPoint(m.Positions[0]);
        }
        var quads = 0;
        for (var yy = 0; yy < r.Height; yy++)
        {
            var xx = 0;
            while (xx < r.Width)
            {
                if (page.Pixels[((r.Y + yy) * page.Size + (r.X + xx)) * 4 + 3] == 0) { xx++; continue; }
                var x1 = xx;
                while (x1 < r.Width && page.Pixels[((r.Y + yy) * page.Size + (r.X + x1)) * 4 + 3] != 0) x1++;
                var sA = r.TexX + xx; var sB = r.TexX + x1;
                var tA = r.TexY + yy; var tB = r.TexY + yy + 1;
                var b = verts.Count;
                verts.Add(P(sA, tA)); verts.Add(P(sB, tA)); verts.Add(P(sB, tB)); verts.Add(P(sA, tB));
                var u0 = (float)(r.X + xx) / page.Size; var u1 = (float)(r.X + x1) / page.Size;
                var v0 = (float)(r.Y + yy) / page.Size; var v1 = (float)(r.Y + yy + 1) / page.Size;
                uvs.Add(new Vector2(u0, v0)); uvs.Add(new Vector2(u1, v0));
                uvs.Add(new Vector2(u1, v1)); uvs.Add(new Vector2(u0, v1));
                for (var i = 0; i < 4; i++) normals.Add(normal);
                if (flip) { tris.Add(b); tris.Add(b + 2); tris.Add(b + 1); tris.Add(b); tris.Add(b + 3); tris.Add(b + 2); }
                else { tris.Add(b); tris.Add(b + 1); tris.Add(b + 2); tris.Add(b); tris.Add(b + 2); tris.Add(b + 3); }
                quads++;
                xx = x1;
            }
        }
        HolesQuads += quads;
    }

    public static int HolesQuads;

    static Il2CppSLZ.Marrow.HandPose FindHandPose()
    {
        foreach (var p in UnityEngine.Resources.FindObjectsOfTypeAll<Il2CppSLZ.Marrow.HandPose>())
            return p;
        return null;
    }

    static void BuildLadders(GameObject root, Action<string> log)
    {
        var faces = Bsp.MeshBuilder.LadderFaces;
        if (faces.Count == 0)
            return;
        if (LadderMode == "off")
        {
            log?.Invoke($"ladders: {faces.Count} faces detected, ladder = off, nothing spawned");
            return;
        }
        if (LadderMode != "controller")
        {
            log?.Invoke($"ladders: unknown ladder mode '{LadderMode}', nothing spawned");
            return;
        }
        var pose = FindHandPose();
        if (pose is null)
            log?.Invoke("ladders: no HandPose found, the controller will be configured without one");
        var made = 0;
        foreach (var f in faces)
        {
            if (f.Positions.Length < 3)
                continue;
            try
            {
                    var go = new GameObject("HL1Ladder" + made);
                    go.transform.SetParent(root.transform, false);
                    var centroid = Vector3.zero;
                    foreach (var p in f.Positions) centroid += ToUnityPoint(p);
                    centroid /= f.Positions.Length;
                    go.transform.position = centroid;
                    var normal = ToUnityDir(f.PlaneNormal);
                    go.transform.rotation = Quaternion.LookRotation(normal, Vector3.up);
                    var host = go.AddComponent<Il2CppSLZ.Marrow.InteractableHost>();
                    host.IsStatic = true;
                    var ctl = go.AddComponent<Il2CppSLZ.Marrow.LadderVirtualController>();
                    ctl.host = host;
                    ctl.direction = Vector3.up;
                    ctl.normal = normal;
                    ctl.sideMemberOffset = f.TexWidth * UnitScale * 0.5f;
                    ctl.sideMemberHeight = f.TexHeight * UnitScale;
                    ctl.rungWidth = f.TexWidth * UnitScale;
                    ctl.rungRadius = 0.02f;
                    ctl.rungOffset = 32f * UnitScale;
                    ctl.rungCount = Math.Max(1, (int)MathF.Round(ctl.sideMemberHeight / Math.Max(ctl.rungOffset, 0.01f)));
                    ctl.handPose = pose;
                    ctl.GenerateGrips();
                    made++;
            }
            catch (System.Exception e)
            {
                log?.Invoke($"ladders: face {made} failed: {e.Message}");
            }
        }
        log?.Invoke($"ladders: {made}/{faces.Count} faces got a LadderVirtualController");
    }

    static System.Action<string> _shaderLog;

    static void SetLayer(GameObject go, int layer)
    {
        go.layer = layer;
        foreach (Transform child in go.transform)
            SetLayer(child.gameObject, layer);
    }

    public static Shader FindShader()
    {
        var all = UnityEngine.Resources.FindObjectsOfTypeAll<Shader>();
        _shaderLog?.Invoke($"shaders loaded: {all.Length}");
        Shader urpLit = null, urpUnlit = null, litmas = null, fallback = null;
        foreach (var s in all)
        {
            var n = s.name;
            if (n == "Universal Render Pipeline/Lit (PBR Workflow)") urpLit ??= s;
            else if (n == "Universal Render Pipeline/Unlit") urpUnlit ??= s;
            else if (n == "SLZ/LitMAS/LitMAS Standard") litmas ??= s;
            else if (fallback is null && n == "Unlit/Texture") fallback = s;
        }
        var names = new List<string>();
        foreach (var s in all)
            names.Add(s.name);
        _shaderLog?.Invoke("shader names: " + string.Join(", ", names));
        var pick = urpUnlit ?? urpLit ?? litmas ?? fallback ?? Shader.Find("Unlit/Texture");
        if (pick is not null)
            return pick;
        foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>())
        {
            var s = r.sharedMaterial?.shader;
            if (s is not null)
                return s;
        }
        return null;
    }

    public static bool DumpAtlas;
    public static bool NoCull;
    public static int RenderLayer = -1;
    public static Mesh ColliderMesh;

    static Mesh BuildCollider(Il2CppSystem.Collections.Generic.List<Vector3> verts,
        Il2CppSystem.Collections.Generic.List<Vector3> normals,
        Il2CppSystem.Collections.Generic.List<int> tris, string name)
    {
        var both = new Il2CppSystem.Collections.Generic.List<int>(tris.Count * 2);
        foreach (var t in tris)
            both.Add(t);
        for (var i = 0; i + 2 < tris.Count; i += 3)
        {
            both.Add(tris[i]);
            both.Add(tris[i + 2]);
            both.Add(tris[i + 1]);
        }
        var m = new Mesh { name = name };
        m.SetVertices(verts);
        m.SetNormals(normals);
        m.SetTriangles(both, 0);
        m.RecalculateBounds();
        return m;
    }
    public static bool ApplySurfaces;
    public static bool FlipV;
    public static bool FlipWinding;
    public static bool FlipU = false;
    public static float AlphaCutoff = 0.5f;
    public static string LadderMode = "controller";
    public static bool LogTextureAlpha = true;
    public static System.Action<string> AlphaLog;
    public static string DumpDir = "";

    public static string UvRange(Mesh mesh)
    {
        var uv = mesh.uv;
        if (uv.Length == 0)
            return "empty";
        var min = new Vector2(float.MaxValue, float.MaxValue);
        var max = new Vector2(float.MinValue, float.MinValue);
        foreach (var v in uv)
        {
            min = Vector2.Min(min, v);
            max = Vector2.Max(max, v);
        }
        return $"{min.x:0.000}/{min.y:0.000} .. {max.x:0.000}/{max.y:0.000}";
    }

    static void DumpPage(Page page, int index)
    {
        try
        {
            System.IO.Directory.CreateDirectory(DumpDir);
            var tex = CreateTexture(page);
            var png = global::UnityEngine.ImageConversion.EncodeToPNG(tex);
            var path = System.IO.Path.Combine(DumpDir, "page_" + index + ".png");
            System.IO.File.WriteAllBytes(path, png);
            UnityEngine.Object.Destroy(tex);
            int bx0 = 99999, by0 = 99999, bx1 = -1, by1 = -1;
            for (var y = 0; y < page.Size; y += 2)
                for (var x = 0; x < page.Size; x += 2)
                    if (page.Pixels[(y * page.Size + x) * 4 + 3] != 0)
                    {
                        if (x < bx0) bx0 = x; if (x > bx1) bx1 = x;
                        if (y < by0) by0 = y; if (y > by1) by1 = y;
                    }
            BakedAtlas.Log?.Invoke($"atlas dump wrote " + path + $" opaque bbox ({bx0},{by0})-({bx1},{by1})");
        }
        catch (System.Exception e)
        {
            BakedAtlas.Log?.Invoke("atlas dump FAILED: " + e);
        }
    }

    public static void LogPageStats(Page page, System.Action<string> log)
    {
        long sum = 0;
        var n = page.Size * page.Size * 4;
        for (var i = 0; i < n; i++)
            sum += page.Pixels[i];
        log($"  page {page.Size}x{page.Size} mean byte {sum / n}");
    }

    static Texture2D CreateTexture(Page page)
    {
        var tex = new Texture2D(page.Size, page.Size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            name = "HL1Atlas" + page.Size,
        };
        var pixels = new Color32[page.Size * page.Size];
        for (var i = 0; i < pixels.Length; i++)
            pixels[i] = new Color32(page.Pixels[i * 4], page.Pixels[i * 4 + 1], page.Pixels[i * 4 + 2], page.Pixels[i * 4 + 3]);
        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        if (LogTextureAlpha)
        {
            float mn = 255f, mx = 0f; var zeros = 0; var n = 0;
            for (var y = 0; y < page.Size; y += 7)
                for (var x = 0; x < page.Size; x += 7)
                {
                    var a = tex.GetPixel(x, y).a;
                    if (a < mn) mn = a;
                    if (a > mx) mx = a;
                    if (a < 0.05f) zeros++;
                    n++;
                }
            AlphaLog?.Invoke($"texture alpha: min {mn:F3} max {mx:F3} nearZero {zeros}/{n}");
        }
        return tex;
    }

    public static Mesh BuildMesh(Page page, List<FaceMesh> meshes, bool cutout)
    {
        var verts = new Il2CppSystem.Collections.Generic.List<UnityEngine.Vector3>();
        var uvs = new Il2CppSystem.Collections.Generic.List<UnityEngine.Vector2>();
        var normals = new Il2CppSystem.Collections.Generic.List<UnityEngine.Vector3>();
        var tris = new Il2CppSystem.Collections.Generic.List<int>();

        foreach (var r in page.Rects)
        {
            var m = meshes[r.MeshIndex];
            var n = m.Positions.Length;
            if (n < 3) continue;
            var name0 = m.Texture.Length > 0 ? m.Texture[0] : '\0';
            float sLo = float.MaxValue, sHi = float.MinValue, tLo = float.MaxValue, tHi = float.MinValue;
            for (var i = 0; i < n; i++)
            {
                sLo = Math.Min(sLo, m.S[i]); sHi = Math.Max(sHi, m.S[i]);
                tLo = Math.Min(tLo, m.T[i]); tHi = Math.Max(tHi, m.T[i]);
            }
            var wrapS = (sHi - sLo) > m.TexWidth;
            var wrapT = (tHi - tLo) > m.TexHeight;
            var baseIndex = verts.Count;
            var normal = ToUnityDir(m.PlaneNormal);
            var flip = FlipWinding ^ NeedsFlip(m);
            if (name0 == '{' && r.Width > 1 && r.Height > 1)
            {
                BuildHoles(page, r, m, flip, normal, verts, uvs, normals, tris);
                continue;
            }
            for (var i = 0; i < n; i++)
            {
                verts.Add(ToUnityPoint(m.Positions[i]));
                var flipU = FlipU ^ FaceMirrors(m);
                var s0 = (int)MathF.Floor(m.S[i]);
                var t0 = (int)MathF.Floor(m.T[i]);
                var su = wrapS ? Mod(s0 - r.TexX, m.TexWidth) : s0 - r.TexX;
                var sv = wrapT ? Mod(t0 - r.TexY, m.TexHeight) : t0 - r.TexY;
                var u = flipU ? (r.X + r.Width - su) / page.Size : (r.X + su) / page.Size;
                var v = FlipV ? (r.Y + r.Height - sv) / page.Size : (r.Y + sv) / page.Size;
                uvs.Add(new UnityEngine.Vector2(u, v));
                normals.Add(normal);
            }
            for (var i = 1; i + 1 < n; i++)
            {
                if (flip) { tris.Add(baseIndex); tris.Add(baseIndex + i + 1); tris.Add(baseIndex + i); }
                else { tris.Add(baseIndex); tris.Add(baseIndex + i); tris.Add(baseIndex + i + 1); }
            }
        }

        var mesh = new Mesh { name = "HL1Page" + page.Size };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetNormals(normals);
        mesh.SetTriangles(tris, 0);
        ColliderMesh = BuildCollider(verts, normals, tris, mesh.name + "_col");
        if (NoCull)
            mesh.bounds = new Bounds(new Vector3(0f, 0f, 0f), new Vector3(100000f, 100000f, 100000f));
        else
            mesh.RecalculateBounds();
        return mesh;
    }

    static float Mod(float a, float b)
    {
        var r = a % b;
        return r < 0f ? r + b : r;
    }

    static bool FaceMirrors(FaceMesh m)
    {
        var s = m.SAxis;
        var t = m.TAxis;
        var cx = s[1] * t[2] - s[2] * t[1];
        var cy = s[2] * t[0] - s[0] * t[2];
        var cz = s[0] * t[1] - s[1] * t[0];
        return cx * m.PlaneNormal.X + cy * m.PlaneNormal.Y + cz * m.PlaneNormal.Z > 0f;
    }

    static bool NeedsFlip(FaceMesh m)
    {
        var p = m.Positions;
        var nx = 0f; var ny = 0f; var nz = 0f;
        for (var i = 0; i < p.Length; i++)
        {
            var j = (i + 1) % p.Length;
            nx += (p[i].Y - p[j].Y) * (p[i].Z + p[j].Z);
            ny += (p[i].Z - p[j].Z) * (p[i].X + p[j].X);
            nz += (p[i].X - p[j].X) * (p[i].Y + p[j].Y);
        }
        return nx * m.PlaneNormal.X + ny * m.PlaneNormal.Y + nz * m.PlaneNormal.Z < 0f;
    }

    public static UnityEngine.Vector3 ToUnityPoint(Bsp.BspVector3 p) => new(p.X * UnitScale, p.Z * UnitScale, -p.Y * UnitScale);

    public static UnityEngine.Vector3 ToUnityDir(Bsp.BspVector3 d)
    {
        var v = new UnityEngine.Vector3(d.X, d.Z, -d.Y);
        var len = UnityEngine.Vector3.Magnitude(v);
        return len < 1e-9f ? UnityEngine.Vector3.up : v / len;
    }
}
