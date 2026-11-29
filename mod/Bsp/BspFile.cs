using System.Buffers.Binary;
using System.Text;
#nullable enable

namespace HL1MapLoader.Bsp;

public sealed class BspFile
{
    public const int HeaderLumps = 15;

    public const int LumpEntities = 0;
    public const int LumpPlanes = 1;
    public const int LumpTextures = 2;
    public const int LumpVertexes = 3;
    public const int LumpVisibility = 4;
    public const int LumpNodes = 5;
    public const int LumpTexinfo = 6;
    public const int LumpFaces = 7;
    public const int LumpLighting = 8;
    public const int LumpClipnodes = 9;
    public const int LumpLeafs = 10;
    public const int LumpMarksurfaces = 11;
    public const int LumpEdges = 12;
    public const int LumpSurfedges = 13;
    public const int LumpModels = 14;

    public const int TexSpecial = 1;
    public const byte NoLightmapStyle = 255;
    public const int MaxLightmaps = 4;

    public byte[] Data;
    public int Version;
    public readonly (int Ofs, int Len)[] Lumps = new (int, int)[HeaderLumps];

    public List<Plane> Planes = new();
    public List<BspVector3> Vertexes = new();
    public List<Edge> Edges = new();
    public List<int> Surfedges = new();
    public List<TexInfo> Texinfo = new();
    public List<Face> Faces = new();
    public List<Model> Models = new();
    public Dictionary<string, Miptex> WadTextures = new(StringComparer.OrdinalIgnoreCase);

    public Miptex? Resolve(Miptex embedded)
    {
        if (embedded.Indices.Length > 0 && embedded.Width > 0 && embedded.Height > 0)
            return embedded;
        return WadTextures.TryGetValue(embedded.Name, out var wad) ? wad : null;
    }
    public List<Miptex> Miptexes = new();
    public List<Entity> Entities = new();

    public BspFile(byte[] data)
    {
        Data = data;
        if (data.Length < 4 + HeaderLumps * 8)
            throw new BspException("file too small for a BSP header");

        Version = BinaryPrimitives.ReadInt32LittleEndian(data);
        if (Version != 30)
            throw new BspException($"unsupported BSP version {Version}, expected 30");

        for (var i = 0; i < HeaderLumps; i++)
        {
            var at = 4 + i * 8;
            var ofs = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at, 4));
            var len = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at + 4, 4));
            Lumps[i] = (ofs, len);
        }

        ValidateLumps();
    }

    public static BspFile Load(string path) => new(File.ReadAllBytes(path));

    void ValidateLumps()
    {
        for (var i = 0; i < HeaderLumps; i++)
        {
            var (ofs, len) = Lumps[i];
            if (ofs < 0 || len < 0 || ofs + len > Data.Length)
                throw new BspException($"lump {i} out of range: ofs={ofs} len={len}");
        }
    }

    public ReadOnlySpan<byte> Lump(int index)
    {
        var (ofs, len) = Lumps[index];
        return Data.AsSpan(ofs, len);
    }

    public void Parse()
    {
        ParsePlanes();
        ParseVertexes();
        ParseEdges();
        ParseSurfedges();
        ParseTexinfo();
        ParseFaces();
        ParseModels();
        ParseMiptexes();
        ParseEntities();
    }

    void ParsePlanes()
    {
        var raw = Lump(LumpPlanes);
        for (var o = 0; o + 20 <= raw.Length; o += 20)
        {
            Planes.Add(new Plane(
                new BspVector3(F32(raw, o), F32(raw, o + 4), F32(raw, o + 8)),
                F32(raw, o + 12),
                BinaryPrimitives.ReadInt32LittleEndian(raw.Slice(o + 16, 4))));
        }
    }

    void ParseVertexes()
    {
        var raw = Lump(LumpVertexes);
        for (var o = 0; o + 12 <= raw.Length; o += 12)
            Vertexes.Add(new BspVector3(F32(raw, o), F32(raw, o + 4), F32(raw, o + 8)));
    }

    void ParseEdges()
    {
        var raw = Lump(LumpEdges);
        for (var o = 0; o + 4 <= raw.Length; o += 4)
            Edges.Add(new Edge(
                BinaryPrimitives.ReadUInt16LittleEndian(raw.Slice(o, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(raw.Slice(o + 2, 2))));
    }

    void ParseSurfedges()
    {
        var raw = Lump(LumpSurfedges);
        for (var o = 0; o + 4 <= raw.Length; o += 4)
            Surfedges.Add(BinaryPrimitives.ReadInt32LittleEndian(raw.Slice(o, 4)));
    }

    void ParseTexinfo()
    {
        var raw = Lump(LumpTexinfo);
        for (var o = 0; o + 40 <= raw.Length; o += 40)
        {
            var vecs = new float[8];
            for (var i = 0; i < 8; i++)
                vecs[i] = F32(raw, o + i * 4);
            Texinfo.Add(new TexInfo(
                vecs,
                BinaryPrimitives.ReadInt32LittleEndian(raw.Slice(o + 32, 4)),
                BinaryPrimitives.ReadInt32LittleEndian(raw.Slice(o + 36, 4))));
        }
    }

    void ParseFaces()
    {
        var raw = Lump(LumpFaces);
        for (var o = 0; o + 20 <= raw.Length; o += 20)
        {
            var styles = new byte[MaxLightmaps];
            for (var i = 0; i < MaxLightmaps; i++)
                styles[i] = raw[o + 12 + i];
            Faces.Add(new Face(
                BinaryPrimitives.ReadInt16LittleEndian(raw.Slice(o, 2)),
                BinaryPrimitives.ReadInt16LittleEndian(raw.Slice(o + 2, 2)),
                BinaryPrimitives.ReadInt32LittleEndian(raw.Slice(o + 4, 4)),
                BinaryPrimitives.ReadInt16LittleEndian(raw.Slice(o + 8, 2)),
                BinaryPrimitives.ReadInt16LittleEndian(raw.Slice(o + 10, 2)),
                styles,
                BinaryPrimitives.ReadInt32LittleEndian(raw.Slice(o + 16, 4))));
        }
    }

    void ParseModels()
    {
        var raw = Lump(LumpModels);
        for (var o = 0; o + 64 <= raw.Length; o += 64)
        {
            var f = new float[9];
            for (var i = 0; i < 9; i++)
                f[i] = F32(raw, o + i * 4);
            var headnode = new int[4];
            for (var i = 0; i < 4; i++)
                headnode[i] = BinaryPrimitives.ReadInt32LittleEndian(raw.Slice(o + 36 + i * 4, 4));
            Models.Add(new Model(
                new BspVector3(f[0], f[1], f[2]),
                new BspVector3(f[3], f[4], f[5]),
                new BspVector3(f[6], f[7], f[8]),
                headnode,
                BinaryPrimitives.ReadInt32LittleEndian(raw.Slice(o + 52, 4)),
                BinaryPrimitives.ReadInt32LittleEndian(raw.Slice(o + 56, 4)),
                BinaryPrimitives.ReadInt32LittleEndian(raw.Slice(o + 60, 4))));
        }
    }

    public int DeclaredMiptexCount;
    public int PlaceholderMiptexCount;
    public int ExternalMiptexCount;

    void PlaceholderMiptex()
    {
        PlaceholderMiptexCount++;
        Miptexes.Add(new Miptex("", 0, 0, Array.Empty<byte>(), Array.Empty<byte>()));
    }

    void ExternalMiptex(string name, int w, int h)
    {
        ExternalMiptexCount++;
        Miptexes.Add(new Miptex(name, w, h, Array.Empty<byte>(), Array.Empty<byte>()));
    }

    void ParseMiptexes()
    {
        var raw = Lump(LumpTextures);
        if (raw.Length < 4)
            return;
        var count = BinaryPrimitives.ReadInt32LittleEndian(raw.Slice(0, 4));
        DeclaredMiptexCount = count;
        for (var i = 0; i < count; i++)
        {
            var offAt = 4 + i * 4;
            if (offAt + 4 > raw.Length)
            {
                PlaceholderMiptex();
                continue;
            }
            var baseOffset = BinaryPrimitives.ReadInt32LittleEndian(raw.Slice(offAt, 4));
            if (baseOffset < 0 || baseOffset + 24 > raw.Length)
            {
                PlaceholderMiptex();
                continue;
            }
            var nameBytes = raw.Slice(baseOffset, 16);
            var z = nameBytes.IndexOf((byte)0);
            var name = Encoding.Latin1.GetString(nameBytes.Slice(0, z < 0 ? 16 : z));
            var w = BinaryPrimitives.ReadUInt32LittleEndian(raw.Slice(baseOffset + 16, 4));
            var h = BinaryPrimitives.ReadUInt32LittleEndian(raw.Slice(baseOffset + 20, 4));
            var mips = new uint[4];
            for (var m = 0; m < 4; m++)
                mips[m] = BinaryPrimitives.ReadUInt32LittleEndian(raw.Slice(baseOffset + 24 + m * 4, 4));
            if (mips[0] < 0 || baseOffset + mips[0] + (long)w * h > raw.Length)
            {
                ExternalMiptex(name, (int)w, (int)h);
                continue;
            }
            var p0 = baseOffset + (int)mips[0];
            var indices = raw.Slice(p0, (int)(w * h)).ToArray();
            var palOff = p0 + MipChainSize((int)w, (int)h);
            if (palOff + 2 > raw.Length)
            {
                Miptexes.Add(new Miptex(name, (int)w, (int)h, indices, Array.Empty<byte>()));
                continue;
            }
            var palSize = BinaryPrimitives.ReadUInt16LittleEndian(raw.Slice(palOff, 2));
            var palLen = Math.Min((int)palSize * 3, Math.Max(0, raw.Length - (palOff + 2)));
            var palette = raw.Slice(palOff + 2, palLen).ToArray();
            Miptexes.Add(new Miptex(name, (int)w, (int)h, indices, palette));
        }
    }

    public static int MipChainSize(int width, int height)
    {
        var total = 0;
        var w = width;
        var h = height;
        for (var i = 0; i < 4; i++)
        {
            total += w * h;
            w = Math.Max(w / 2, 1);
            h = Math.Max(h / 2, 1);
        }
        return total;
    }

    void ParseEntities()
    {
        var text = Encoding.Latin1.GetString(Lump(LumpEntities).ToArray());
        Entity? cur = null;
        for (var i = 0; i < text.Length;)
        {
            var ch = text[i];
            if (ch == '{')
            {
                cur = new Entity();
                i++;
            }
            else if (ch == '}')
            {
                if (cur is not null)
                {
                    Entities.Add(cur);
                    cur = null;
                }
                i++;
            }
            else if (ch == '"')
            {
                var key = ReadQuoted(text, ref i);
                while (i < text.Length && char.IsWhiteSpace(text[i]))
                    i++;
                var val = i < text.Length && text[i] == '"' ? ReadQuoted(text, ref i) : "";
                if (cur is not null)
                    cur.Keys[key] = val;
            }
            else
            {
                i++;
            }
        }
        foreach (var e in Entities)
        {
            if (e.Keys.TryGetValue("origin", out var o))
            {
                var parts = o.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 3 &&
                    float.TryParse(parts[0], out var x) &&
                    float.TryParse(parts[1], out var y) &&
                    float.TryParse(parts[2], out var z))
                    e.Origin = new BspVector3(x, y, z);
            }
        }
    }

    static string ReadQuoted(string text, ref int i)
    {
        var j = text.IndexOf('"', i + 1);
        if (j < 0)
        {
            i = text.Length;
            return "";
        }
        var s = text.Substring(i + 1, j - i - 1);
        i = j + 1;
        return s;
    }

    public Entity Worldspawn()
    {
        foreach (var e in Entities)
            if (e.Keys.TryGetValue("classname", out var c) && c == "worldspawn")
                return e;
        throw new BspException("no worldspawn entity");
    }

    public List<string> WadPaths()
    {
        var list = new List<string>();
        if (!Worldspawn().Keys.TryGetValue("wad", out var wad))
            return list;
        foreach (var p in wad.Split(';'))
            if (p.Length > 0)
                list.Add(p);
        return list;
    }

    public byte[] LightingLump => Lump(LumpLighting).ToArray();

    static float F32(ReadOnlySpan<byte> s, int o) =>
        BinaryPrimitives.ReadSingleLittleEndian(s.Slice(o, 4));
}

public readonly record struct BspVector3(float X, float Y, float Z);
public readonly record struct Plane(BspVector3 Normal, float Dist, int Type);
public readonly record struct Edge(ushort A, ushort B);

public sealed class TexInfo
{
    public readonly float[] Vecs;
    public readonly int Miptex;
    public readonly int Flags;
    public TexInfo(float[] vecs, int miptex, int flags) { Vecs = vecs; Miptex = miptex; Flags = flags; }
}

public sealed class Face
{
    public readonly short Planenum;
    public readonly short Side;
    public readonly int Firstedge;
    public readonly short Numedges;
    public readonly short Texinfo;
    public readonly byte[] Styles;
    public readonly int Lightofs;

    public Face(short planenum, short side, int firstedge, short numedges, short texinfo, byte[] styles, int lightofs)
    {
        Planenum = planenum;
        Side = side;
        Firstedge = firstedge;
        Numedges = numedges;
        Texinfo = texinfo;
        Styles = styles;
        Lightofs = lightofs;
    }

    public bool Lit => Lightofs != -1;
    public int Numstyles
    {
        get
        {
            var n = 0;
            foreach (var s in Styles)
                if (s != BspFile.NoLightmapStyle)
                    n++;
            return n;
        }
    }
}

public sealed class Model
{
    public readonly BspVector3 Mins, Maxs, Origin;
    public readonly int[] Headnode;
    public readonly int Visleafs, Firstface, Numfaces;
    public Model(BspVector3 mins, BspVector3 maxs, BspVector3 origin, int[] headnode, int visleafs, int firstface, int numfaces)
    {
        Mins = mins; Maxs = maxs; Origin = origin; Headnode = headnode;
        Visleafs = visleafs; Firstface = firstface; Numfaces = numfaces;
    }
}

public sealed class Miptex
{
    public readonly string Name;
    public readonly int Width, Height;
    public readonly byte[] Indices;
    public readonly byte[] Palette;

    public Miptex(string name, int width, int height, byte[] indices, byte[] palette)
    {
        Name = name; Width = width; Height = height; Indices = indices; Palette = palette;
    }

    public byte[] ToRgb24()
    {
        var n = Indices.Length;
        var rgb = new byte[n * 3];
        if (Palette.Length < 3)
            return rgb;
        for (var i = 0; i < n; i++)
        {
            var idx = Indices[i] * 3;
            if (idx + 3 > Palette.Length)
                continue;
            rgb[i * 3] = Palette[idx];
            rgb[i * 3 + 1] = Palette[idx + 1];
            rgb[i * 3 + 2] = Palette[idx + 2];
        }
        return rgb;
    }
}

public sealed class Entity
{
    public Dictionary<string, string> Keys = new();
    public BspVector3? Origin;
}

public sealed class BspException : Exception
{
    public BspException(string message) : base(message) { }
}
