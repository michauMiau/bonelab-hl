using HL1MapLoader.Bsp;

namespace HL1MapLoader.Unity;

public sealed class PageRect
{
    public int MeshIndex;
    public int X;
    public int Y;
    public int Width;
    public int Height;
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
    public List<Page> Pages { get; } = new();
    public int FaceCount;
    public long PixelCount;
}

public static class BakedAtlasBuilder
{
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
            if (mesh.Special || mesh.LmSamples.Length == 0)
                continue;
            if (!textures.TryGetValue(mesh.Texture, out var tex) || tex.Width == 0 || tex.Indices.Length == 0)
            {
                UnresolvedTexture++;
                continue;
            }
            var x = (int)MathF.Floor(Min(mesh.S));
            var y = (int)MathF.Floor(Min(mesh.T));
            var w = (int)MathF.Ceiling(Max(mesh.S)) - x;
            var h = (int)MathF.Ceiling(Max(mesh.T)) - y;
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
            atlas.PixelCount += (long)w * h;
            x0 += w;
            rowH = Math.Max(rowH, h);
        }

        if (page.Rects.Count == 0)
            pages.Clear();
        atlas.Pages.AddRange(pages);
        return atlas;
    }

    static Page NewPage(List<Page> pages, int size)
    {
        var p = new Page { Size = size, Pixels = new byte[size * size * 3] };
        pages.Add(p);
        return p;
    }

    static void BakeInto(Page page, FaceMesh mesh, Miptex tex, int rx, int ry, int px, int py, int w, int h)
    {
        if (tex.Width <= 0 || tex.Height <= 0)
            return;
        var baseRgb = tex.ToRgb24();
        var lmGain = new float[256];
        for (var i = 0; i < 256; i++)
            lmGain[i] = MathF.Pow(i / 255f, 1f / Math.Max(Gamma, 0.01f)) * Gain;
        var tw = tex.Width;
        var th = tex.Height;
        var lm = mesh.LmSamples;
        var lw = mesh.LmWidth;
        var lh = mesh.LmHeight;
        var los = mesh.LmOriginS;
        var lot = mesh.LmOriginT;

        for (var yy = 0; yy < h; yy++)
        {
            var t = ry + yy;
            var tix = ((t % th) + th) % th;
            var luxT = Math.Clamp((int)MathF.Floor(t / 16f) - lot, 0, lh - 1);
            for (var xx = 0; xx < w; xx++)
            {
                var s = rx + xx;
                var six = ((s % tw) + tw) % tw;
                var bi = (tix * tw + six) * 3;
                var luxS = Math.Clamp((int)MathF.Floor(s / 16f) - los, 0, lw - 1);
                var li = (luxT * lw + luxS) * 3;
                var dst = ((py + yy) * page.Size + (px + xx)) * 3;
                page.Pixels[dst] = Clamp255(baseRgb[bi] * lmGain[lm[li]]);
                page.Pixels[dst + 1] = Clamp255(baseRgb[bi + 1] * lmGain[lm[li + 1]]);
                page.Pixels[dst + 2] = Clamp255(baseRgb[bi + 2] * lmGain[lm[li + 2]]);
            }
        }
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
}
