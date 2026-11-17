namespace HL1MapLoader.Bsp;

public sealed class AtlasRect
{
    public int X;
    public int Y;
    public int Width;
    public int Height;
}

public static class LightmapAtlas
{
    public static List<AtlasRect> Pack(IReadOnlyList<(int w, int h)> sizes, int atlasSize)
    {
        var order = new int[sizes.Count];
        for (var i = 0; i < order.Length; i++) order[i] = i;
        Array.Sort(order, (a, b) => sizes[b].h.CompareTo(sizes[a].h));

        var placed = new AtlasRect[sizes.Count];
        var x = 0;
        var y = 0;
        var rowH = 0;
        foreach (var i in order)
        {
            var (w, h) = sizes[i];
            if (x + w > atlasSize)
            {
                x = 0;
                y += rowH;
                rowH = 0;
            }
            if (y + h > atlasSize)
                return new List<AtlasRect>();
            placed[i] = new AtlasRect { X = x, Y = y, Width = w, Height = h };
            x += w;
            rowH = Math.Max(rowH, h);
        }
        return placed.ToList();
    }

    public static int FittingSize(IReadOnlyList<(int w, int h)> sizes)
    {
        var total = 0L;
        foreach (var (w, h) in sizes)
            total += (long)w * h;
        var size = 512;
        while (size < 8192 && size * (long)size < total)
            size *= 2;
        return size;
    }
}
