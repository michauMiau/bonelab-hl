using System.Buffers.Binary;
using System.Text;
#nullable enable

namespace HL1MapLoader.Bsp;

public sealed class Wad3
{
    public Dictionary<string, Miptex> Textures { get; } = new(StringComparer.OrdinalIgnoreCase);

    public static Wad3 Load(byte[] data)
    {
        var wad = new Wad3();
        if (data.Length < 12)
            throw new InvalidDataException("too small for a WAD3 header");
        if (Encoding.ASCII.GetString(data, 0, 4) is not ("WAD3" or "WAD2"))
            throw new InvalidDataException("not a WAD2/WAD3 file");
        var numlumps = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4, 4));
        var infoOfs = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8, 4));
        if (numlumps < 0 || infoOfs < 0 || infoOfs + numlumps * 32L > data.Length)
            throw new InvalidDataException("bad WAD3 directory");
        for (var i = 0; i < numlumps; i++)
        {
            var o = infoOfs + i * 32;
            var pos = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(o, 4));
            var size = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(o + 4, 4));
            var compression = data[o + 13];
            var name = Encoding.Latin1.GetString(data, o + 16, 16).Split('\0')[0];
            if (compression != 0 || name.Length == 0 || pos < 0 || pos + 24 > data.Length)
                continue;
            var m = ReadMiptex(data, pos, name);
            if (m is not null)
                wad.Textures[name] = m;
        }
        return wad;
    }

    public static Wad3 LoadPath(string path) => Load(File.ReadAllBytes(path));

    static Miptex? ReadMiptex(byte[] d, int b, string fallbackName)
    {
        var nameBytes = new byte[16];
        Array.Copy(d, b, nameBytes, 0, 16);
        var z = Array.IndexOf(nameBytes, (byte)0);
        var name = Encoding.Latin1.GetString(nameBytes, 0, z < 0 ? 16 : z);
        if (name.Length == 0)
            name = fallbackName;
        var w = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(b + 16, 4));
        var h = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(b + 20, 4));
        if (w == 0 || h == 0 || w > 4096 || h > 4096)
            return null;
        var mips0 = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(b + 24, 4));
        if (b + mips0 + (long)w * h > d.Length)
            return null;
        var p0 = b + (int)mips0;
        var indices = new byte[w * h];
        Array.Copy(d, p0, indices, 0, indices.Length);
        var palOff = p0 + BspFile.MipChainSize((int)w, (int)h);
        if (palOff + 2 > d.Length)
            return new Miptex(name, (int)w, (int)h, indices, Array.Empty<byte>());
        var palSize = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(palOff, 2));
        var palLen = Math.Min((int)palSize * 3, Math.Max(0, d.Length - (palOff + 2)));
        var palette = new byte[palLen];
        Array.Copy(d, palOff + 2, palette, 0, palLen);
        return new Miptex(name, (int)w, (int)h, indices, palette);
    }
}
