using HL1MapLoader.Bsp;

namespace HL1MapLoader.Unity;

public sealed class PageRect
{
    public int MeshIndex;
    public int X;
    public int Y;
    public int Width;
    public int Height;
    public int Pad;
    public int TexX;
    public int TexY;
}

public sealed class Page
{
    public int Size;
    public byte[] Pixels = Array.Empty<byte>();
    public List<PageRect> Rects { get; } = new();
}

public sealed class BakedAtlas
{
    public static bool DebugRects = false;
    public static string DebugTextures = "";
    public static System.Action<string> Log;
    public static System.Action<Page, int, int, int, int, string> DebugRectDump;

    public List<Page> Pages { get; } = new();
    public int FaceCount;
    public long PixelCount;
}

public static class BakedAtlasBuilder
{
    public static bool DebugMarkers;
    public static int TransparentTexels;
    public static int TransparentFaces;
    public static float Gain = 1f;
    public static float Gamma = 1f;
    public static int UnresolvedTexture;
    public static int ResolvedFromWad;
    public static BakedAtlas Build(BspFile bsp, List<FaceMesh> meshes, int pageSize = 1024)
    {
        var textures = new Dictionary<string, Miptex>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in bsp.Miptexes)
        {
            var resolved = bsp.Resolve(m);
            if (resolved is not null && resolved.Width > 0 && resolved.Height > 0 && resolved.Indices.Length > 0)
                textures.TryAdd(m.Name, resolved);
        }

        var rects = new List<(int mesh, int x, int y, int w, int h)>();
        for (var i = 0; i < meshes.Count; i++)
        {
            var mesh = meshes[i];
            var sky = IsSkyTexture(mesh.Texture);
            if ((mesh.Special || mesh.LmSamples.Length == 0) && !sky)
                continue;
            if (!textures.TryGetValue(mesh.Texture, out var tex) || tex.Width == 0 || tex.Indices.Length == 0)
            {
                UnresolvedTexture++;
                continue;
            }
            var x = (int)MathF.Floor(Min(mesh.S));
            var y = (int)MathF.Floor(Min(mesh.T));
            var texW = textures[mesh.Texture].Width;
            var texH = textures[mesh.Texture].Height;
            var w = Math.Min((int)MathF.Floor(Max(mesh.S)) - x + 1, texW);
            var h = Math.Min((int)MathF.Floor(Max(mesh.T)) - y + 1, texH);
            if (w <= 0 || h <= 0)
                continue;
            rects.Add((i, x, y, w, h));
        }

        var atlas = new BakedAtlas { FaceCount = rects.Count };
        var order = Enumerable.Range(0, rects.Count).OrderByDescending(i => rects[i].h).ToList();

        var pages = new List<Page>();
        var page = NewPage(pages, pageSize);
        var x0 = 0;
        var y0 = 0;
        var rowH = 0;

        foreach (var i in order)
        {
            var (meshIndex, rx, ry, w, h) = rects[i];
            w += 2;
            h += 2;
            if (x0 + w > pageSize)
            {
                x0 = 0;
                y0 += rowH;
                rowH = 0;
            }
            if (y0 + h > pageSize)
            {
                page = NewPage(pages, pageSize);
                x0 = 0;
                y0 = 0;
                rowH = 0;
            }
            var mesh = meshes[meshIndex];
            BakeInto(page, mesh, textures[mesh.Texture], rx, ry, x0, y0, w, h);
            page.Rects.Add(new PageRect { MeshIndex = meshIndex, X = x0, Y = y0, Width = w, Height = h, TexX = rx, TexY = ry });
            if (BakedAtlas.DebugRects)
                BakedAtlas.Log?.Invoke($"atlas rect [page {pages.Count - 1}]: {mesh.Texture} x={x0} y={y0} w={w} h={h} texX={rx} texY={ry} src={textures[mesh.Texture].Width}x{textures[mesh.Texture].Height}");
            if (BakedAtlas.DebugRects)
            {
                var z = 0;
                for (var q = 0; q < w * h; q++)
                    if (page.Pixels[((y0 + q / w) * page.Size + (x0 + q % w)) * 4 + 3] == 0) z++;
                BakedAtlas.Log?.Invoke($"   alpha0 in {mesh.Texture}: {z}/{w * h}");
            }
            if (BakedAtlas.DebugTextures.Length > 0)
            {
                var want = new System.Collections.Generic.HashSet<string>(BakedAtlas.DebugTextures.Split(','),
                    System.StringComparer.OrdinalIgnoreCase);
                if (want.Contains(mesh.Texture))
                    BakedAtlas.DebugRectDump?.Invoke(page, x0, y0, w, h, mesh.Texture);
            }
            atlas.PixelCount += (long)w * h;
            x0 += w;
            rowH = Math.Max(rowH, h);
        }

        if (page.Rects.Count == 0)
            pages.Clear();
        atlas.Pages.AddRange(pages);
        if (DebugMarkers)
            DrawMarkers(atlas);
        return atlas;
    }

    static Page NewPage(List<Page> pages, int size)
    {
        var p = new Page { Size = size, Pixels = new byte[size * size * 4] };
        pages.Add(p);
        return p;
    }

    static bool IsSkyTexture(string name) =>
        name != null && name.Equals("sky", System.StringComparison.OrdinalIgnoreCase);

    static void BakeInto(Page page, FaceMesh mesh, Miptex tex, int rx, int ry, int px, int py, int w, int h)
    {
        if (tex.Width <= 0 || tex.Height <= 0)
            return;
        var baseRgb = tex.ToRgb24();
        var name0 = tex.Name.Length > 0 ? tex.Name[0] : '\0';
        var fullbright = name0 == '~' || IsSkyTexture(tex.Name);
        var lmGain = new float[256];
        for (var i = 0; i < 256; i++)
            lmGain[i] = fullbright ? Gain : MathF.Pow(i / 255f, 1f / Math.Max(Gamma, 0.01f)) * Gain;
        var tw = tex.Width;
        var th = tex.Height;
        var lm = mesh.LmSamples;
        var lw = mesh.LmWidth;
        var lh = mesh.LmHeight;
        var los = mesh.LmOriginS;
        var lot = mesh.LmOriginT;
        var hasLm = lm.Length > 0 && lw > 0 && lh > 0;

        for (var yy = 0; yy < h; yy++)
        {
            var t = ry + yy;
            var tix = ((t % th) + th) % th;
            var luxT = hasLm ? Math.Clamp((int)MathF.Floor(t / 16f) - lot, 0, lh - 1) : 0;
            for (var xx = 0; xx < w; xx++)
            {
                var s = rx + xx;
                var six = ((s % tw) + tw) % tw;
                var bi = (tix * tw + six) * 3;
                var tr = IsTransparent(tex, tix * tw + six);
                if (tr) TransparentTexels++;
                var alpha = tr ? (byte)0 : (byte)255;
                var luxS = hasLm ? Math.Clamp((int)MathF.Floor(s / 16f) - los, 0, lw - 1) : 0;
                var li = (luxT * lw + luxS) * 3;
                var dst = ((py + yy) * page.Size + (px + xx)) * 4;
                var g0 = hasLm ? lmGain[lm[li]] : Gain;
                var g1 = hasLm ? lmGain[lm[li + 1]] : Gain;
                var g2 = hasLm ? lmGain[lm[li + 2]] : Gain;
                page.Pixels[dst] = Clamp255(baseRgb[bi] * g0);
                page.Pixels[dst + 1] = Clamp255(baseRgb[bi + 1] * g1);
                page.Pixels[dst + 2] = Clamp255(baseRgb[bi + 2] * g2);
                page.Pixels[dst + 3] = alpha;
            }
        }
    }

    public static bool IsTransparent(Miptex tex, int index)
    {
        if (tex.Indices.Length == 0 || tex.Name == null || tex.Name.Length == 0)
            return false;
        if (tex.Name[0] != '{')
            return false;
        var i = index % tex.Indices.Length;
        if (i < 0)
            i += tex.Indices.Length;
        return tex.Indices[i] == 255;
    }

    static byte Clamp255(float v) => (byte)Math.Clamp(v, 0f, 255f);

    static float Min(float[] a)
    {
        var m = float.MaxValue;
        foreach (var v in a) if (v < m) m = v;
        return m;
    }

    static float Max(float[] a)
    {
        var m = float.MinValue;
        foreach (var v in a) if (v > m) m = v;
        return m;
    }

    static void MarkRect(Page page, int x0, int y0, int w, int h)
    {
        void Put(int x, int y, byte r, byte g, byte b)
        {
            if (x < 0 || y < 0 || x >= page.Size || y >= page.Size) return;
            var i = (y * page.Size + x) * 4;
            page.Pixels[i] = r; page.Pixels[i + 1] = g; page.Pixels[i + 2] = b; page.Pixels[i + 3] = 255;
        }
        for (var y = 0; y < Math.Min(10, h); y++)
            for (var x = 0; x < Math.Min(10, w); x++)
                Put(x0 + x, y0 + y, 255, 255, 255);
        for (var y = Math.Max(0, h - 10); y < h; y++)
            for (var x = Math.Max(0, w - 10); x < w; x++)
                Put(x0 + x, y0 + y, 0, 0, 0);
        for (var i = 0; i < Math.Min(w, h); i += 2)
            Put(x0 + i, y0 + i, 255, 0, 0);
    }

    static void DrawMarkers(BakedAtlas atlas)
    {
        foreach (var page in atlas.Pages)
        {
            var size = page.Size;
            var px = page.Pixels;
            void Put(int x, int y, byte r, byte g, byte b)
            {
                if (x < 0 || y < 0 || x >= size || y >= size) return;
                var i = (y * size + x) * 4;
                px[i] = r; px[i + 1] = g; px[i + 2] = b; px[i + 3] = 255;
            }
            // white block top-left, black block bottom-right, red diagonal
            for (var y = 0; y < 24; y++)
                for (var x = 0; x < 24; x++)
                    Put(x, y, 255, 255, 255);
            for (var y = size - 24; y < size; y++)
                for (var x = size - 24; x < size; x++)
                    Put(x, y, 0, 0, 0);
            for (var i = 0; i < size; i += 4)
                Put(i, i, 255, 0, 0);
            for (var y = 0; y < size; y += 64)
                for (var x = 0; x < size; x++)
                    Put(x, y, 0, 255, 0);
            for (var x = 0; x < size; x += 64)
                for (var y = 0; y < size; y++)
                    Put(x, y, 0, 255, 0);
        }
    }
}
