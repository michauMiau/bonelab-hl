using System;
using System.Collections.Generic;
using System.Numerics;

namespace HL1MapLoader.HlModel;

public sealed class StudioBone
{
    public string Name = "";
    public int Parent;
    public float[] Value = new float[6];
    public float[] Scale = new float[6];
}

public sealed class StudioSequence
{
    public string Label = "";
    public float Fps;
    public int Flags;
    public int Activity;
    public int NumFrames;
    public int NumBlends;
    public int AnimIndex;
    public int SeqGroup;
    public Vector3 LinearMovement;
    public Vector3 BbMin, BbMax;
    public List<StudioEvent> Events = new();
}

public sealed class StudioEvent
{
    public int Frame;
    public int EventId;
    public int Type;
    public string Options = "";
}

public sealed class StudioTexture
{
    public string Name = "";
    public int Flags;
    public int Width;
    public int Height;
    public byte[] Rgba = Array.Empty<byte>();
}

public sealed class StudioMesh
{
    public int SkinRef;
    public readonly List<int> Triangles = new();
    public readonly List<int> FlatVerts = new();
    public readonly List<int> FlatNormals = new();
    public readonly List<byte> FlatBones = new();
    public readonly List<Vector2> FlatUVs = new();
}

public sealed class StudioModelPart
{
    public string Name = "";
    public readonly List<StudioMesh> Meshes = new();
    public readonly List<Vector3> Vertices = new();
    public readonly List<Vector3> Normals = new();
}

public sealed class StudioBodypart
{
    public string Name = "";
    public int Base = 1;
    public readonly List<StudioModelPart> Models = new();
}

public sealed class StudioHitbox
{
    public int Bone;
    public int Group;
    public Vector3 Min, Max;
}

public sealed class StudioAttachment
{
    public string Name = "";
    public int Bone;
    public Vector3 Origin;
}

public sealed class StudioFile
{
    public string Name = "";
    public int Version;
    public Vector3 EyePosition;
    public Vector3 Min, Max, BbMin, BbMax;
    public int Flags;
    public int Body;
    public int Skin;
    public short[] SkinRefTable = Array.Empty<short>();
    public int NumSkinRef;
    public int NumSkinFamilies;
    public readonly List<StudioBone> Bones = new();
    public readonly List<StudioSequence> Sequences = new();
    public readonly List<StudioBodypart> Bodyparts = new();
    public readonly List<StudioTexture> Textures = new();
    public readonly List<StudioHitbox> Hitboxes = new();
    public readonly List<StudioAttachment> Attachments = new();
    public byte[] Data = Array.Empty<byte>();
    public static bool FlipTriangles = true;

    const int HeaderSize = 244;
    const int BoneSize = 112;
    const int SeqSize = 176;
    const int EventSize = 80;
    const int TextureSize = 80;
    const int BodypartSize = 76;
    const int ModelSize = 112;
    const int MeshSize = 20;
    const int HitboxSize = 32;
    const int AttachmentSize = 88;

    public static StudioFile Load(byte[] data, byte[] textureData = null, string name = null)
    {
        var f = new StudioFile { Data = data, Name = name ?? "" };
        if (data.Length < HeaderSize)
            throw new ArgumentException("studio model too small");
        if (BitConverter.ToInt32(data, 0) != 0x54534449) // "IDST"
            throw new ArgumentException("not a studio model");
        f.Version = BitConverter.ToInt32(data, 4);
        f.Name = CStr(data, 8, 64);
        f.EyePosition = V3(data, 76);
        f.Min = V3(data, 88);
        f.Max = V3(data, 100);
        f.BbMin = V3(data, 112);
        f.BbMax = V3(data, 124);
        f.Flags = BitConverter.ToInt32(data, 136);

        var numBones = I32(data, 140);
        var boneIndex = I32(data, 144);
        var numHitboxes = I32(data, 156);
        var hitboxIndex = I32(data, 160);
        var numSeq = I32(data, 164);
        var seqIndex = I32(data, 168);
        var numTextures = I32(data, 180);
        var textureIndex = I32(data, 184);
        var textureDataIndex = I32(data, 188);
        var numSkinRef = I32(data, 192);
        var numSkinFamilies = I32(data, 196);
        var skinIndex = I32(data, 200);
        var numBodyparts = I32(data, 204);
        var bodypartIndex = I32(data, 208);
        var numAttachments = I32(data, 212);
        var attachmentIndex = I32(data, 216);

        var texSource = data;
        if (numTextures == 0 && textureData != null && textureData.Length >= HeaderSize)
        {
            numTextures = I32(textureData, 180);
            textureIndex = I32(textureData, 184);
            textureDataIndex = I32(textureData, 188);
            numSkinRef = I32(textureData, 192);
            numSkinFamilies = I32(textureData, 196);
            skinIndex = I32(textureData, 200);
            texSource = textureData;
        }

        for (var i = 0; i < numBones; i++)
        {
            var o = boneIndex + i * BoneSize;
            var b = new StudioBone { Name = CStr(data, o, 32), Parent = I32(data, o + 32) };
            for (var j = 0; j < 6; j++) b.Value[j] = F32(data, o + 64 + j * 4);
            for (var j = 0; j < 6; j++) b.Scale[j] = F32(data, o + 88 + j * 4);
            f.Bones.Add(b);
        }

        for (var i = 0; i < numSeq; i++)
        {
            var o = seqIndex + i * SeqSize;
            var s = new StudioSequence
            {
                Label = CStr(data, o, 32),
                Fps = F32(data, o + 32),
                Flags = I32(data, o + 36),
                Activity = I32(data, o + 40),
                NumFrames = I32(data, o + 56),
                NumBlends = I32(data, o + 120),
                AnimIndex = I32(data, o + 124),
                SeqGroup = I32(data, o + 156),
                LinearMovement = V3(data, o + 76),
                BbMin = V3(data, o + 96),
                BbMax = V3(data, o + 108),
            };
            var numEvents = I32(data, o + 48);
            var eventIndex = I32(data, o + 52);
            for (var e = 0; e < numEvents; e++)
            {
                var eo = eventIndex + e * EventSize;
                s.Events.Add(new StudioEvent
                {
                    Frame = I32(data, eo),
                    EventId = I32(data, eo + 4),
                    Type = I32(data, eo + 8),
                    Options = CStr(data, eo + 12, 64),
                });
            }
            f.Sequences.Add(s);
        }

        for (var i = 0; i < numTextures; i++)
        {
            var o = textureIndex + i * TextureSize;
            var t = new StudioTexture
            {
                Name = CStr(texSource, o, 64),
                Flags = I32(texSource, o + 64),
                Width = I32(texSource, o + 68),
                Height = I32(texSource, o + 72),
            };
            var offset = I32(texSource, o + 76);
            if (t.Width > 0 && t.Height > 0 && t.Width <= 4096 && t.Height <= 4096)
            {
                var pixels = offset;
                var need = t.Width * t.Height;
                if (pixels >= 0 && pixels + need + 768 <= texSource.Length)
                {
                    t.Rgba = BuildRgba(texSource, pixels, need);
                }
            }
            f.Textures.Add(t);
        }

        var skinRef = new short[Math.Max(0, numSkinRef * Math.Max(1, numSkinFamilies))];
        for (var i = 0; i < skinRef.Length; i++)
            skinRef[i] = (short)U16(texSource, skinIndex + i * 2);
        f.SkinRefTable = skinRef;
        f.NumSkinRef = numSkinRef;
        f.NumSkinFamilies = numSkinFamilies;

        for (var i = 0; i < numBodyparts; i++)
        {
            var o = bodypartIndex + i * BodypartSize;
            var bp = new StudioBodypart
            {
                Name = CStr(data, o, 64),
            };
            var numModels = I32(data, o + 64);
            var baseIndex = I32(data, o + 68);
            bp.Base = baseIndex > 0 ? baseIndex : 1;
            var modelIndex = I32(data, o + 72);
            for (var m = 0; m < numModels; m++)
            {
                var mo = modelIndex + m * ModelSize;
                var part = new StudioModelPart { Name = CStr(data, mo, 64) };
                var numMesh = I32(data, mo + 72);
                var meshIndex = I32(data, mo + 76);
                var numVerts = I32(data, mo + 80);
                var vertInfo = I32(data, mo + 84);
                var vertIndex = I32(data, mo + 88);
                var numNorms = I32(data, mo + 92);
                var normInfo = I32(data, mo + 96);
                var normIndex = I32(data, mo + 100);

                for (var v = 0; v < numVerts; v++)
                    part.Vertices.Add(V3(data, vertIndex + v * 12));
                for (var v = 0; v < numNorms; v++)
                    part.Normals.Add(V3(data, normIndex + v * 12));

                for (var k = 0; k < numMesh; k++)
                {
                    var ko = meshIndex + k * MeshSize;
                    var mesh = new StudioMesh
                    {
                        SkinRef = I32(data, ko + 8),
                    };
                    var triIndex = I32(data, ko + 4);
                    if (skinRef.Length > 0 && mesh.SkinRef >= 0 && mesh.SkinRef < numSkinRef)
                        mesh.SkinRef = skinRef[mesh.SkinRef];
                    DecodeTriangles(data, triIndex, mesh, vertInfo);
                    part.Meshes.Add(mesh);
                }
                bp.Models.Add(part);
            }
            f.Bodyparts.Add(bp);
        }

        for (var i = 0; i < numHitboxes; i++)
        {
            var o = hitboxIndex + i * HitboxSize;
            f.Hitboxes.Add(new StudioHitbox
            {
                Bone = I32(data, o),
                Group = I32(data, o + 4),
                Min = V3(data, o + 8),
                Max = V3(data, o + 20),
            });
        }

        for (var i = 0; i < numAttachments; i++)
        {
            var o = attachmentIndex + i * AttachmentSize;
            f.Attachments.Add(new StudioAttachment
            {
                Name = CStr(data, o, 32),
                Bone = I32(data, o + 36),
                Origin = V3(data, o + 40),
            });
        }

        return f;
    }

    static byte[] BuildRgba(byte[] src, int pixels, int count)
    {
        var rgba = new byte[count * 4];
        for (var i = 0; i < count; i++)
        {
            var idx = src[pixels + i];
            var p = pixels + count + idx * 3;
            rgba[i * 4] = src[p];
            rgba[i * 4 + 1] = src[p + 1];
            rgba[i * 4 + 2] = src[p + 2];
            rgba[i * 4 + 3] = 255;
        }
        return rgba;
    }

    static void DecodeTriangles(byte[] data, int triIndex, StudioMesh mesh, int vertInfo)
    {
        var o = triIndex;
        while (o + 2 <= data.Length)
        {
            var cmd = (int)(short)U16(data, o);
            o += 2;
            if (cmd == 0)
                break;
            var count = cmd < 0 ? -cmd : cmd;
            var fan = cmd < 0;
            var idx = new int[count];
            for (var i = 0; i < count; i++)
            {
                if (o + 8 > data.Length)
                    return;
                var vi = (int)(short)U16(data, o);
                var ni = (int)(short)U16(data, o + 2);
                var s = (short)U16(data, o + 4);
                var t = (short)U16(data, o + 6);
                o += 8;
                idx[i] = mesh.FlatVerts.Count;
                mesh.FlatVerts.Add(vi);
                mesh.FlatNormals.Add(ni);
                mesh.FlatBones.Add(vertInfo + vi < data.Length ? data[vertInfo + vi] : (byte)0);
                mesh.FlatUVs.Add(new Vector2(s, t));
                if (i >= 2)
                {
                    int a, b, c;
                    if (fan)
                    {
                        a = idx[0];
                        b = idx[i - 1];
                        c = idx[i];
                    }
                    else if ((i & 1) == 0)
                    {
                        a = idx[i - 2];
                        b = idx[i - 1];
                        c = idx[i];
                    }
                    else
                    {
                        a = idx[i - 2];
                        b = idx[i];
                        c = idx[i - 1];
                    }
                    // GoldSrc draws with glCullFace(GL_FRONT), so its triangles are
                    // wound opposite to Unity's CCW front faces.
                    if (FlipTriangles)
                        (b, c) = (c, b);
                    mesh.Triangles.Add(a);
                    mesh.Triangles.Add(b);
                    mesh.Triangles.Add(c);
                }
            }
        }
    }

    public int FindSequence(string label)
    {
        for (var i = 0; i < Sequences.Count; i++)
            if (string.Equals(Sequences[i].Label, label, StringComparison.OrdinalIgnoreCase))
                return i;
        return -1;
    }

    /// <summary>Frame index for a normalised 0..1 playback position, mirroring StudioEstimateFrame.</summary>
    public float EstimateFrame(StudioSequence s, float frame01)
    {
        var f = frame01 * (s.NumFrames - 1);
        if ((s.Flags & 0x0001) != 0)
        {
            if (s.NumFrames > 1)
                f -= (int)(f / (s.NumFrames - 1)) * (s.NumFrames - 1);
            if (f < 0)
                f += s.NumFrames - 1;
        }
        else
        {
            var last = s.NumFrames - 1.001f;
            if (f >= last)
                f = last;
            if (f < 0f)
                f = 0f;
        }
        return f;
    }

    /// <summary>Bone local transforms for a sequence at a fractional frame.</summary>
    public void Evaluate(StudioSequence s, float frame, Vector3[] pos, Quaternion[] quat)
    {
        var iframe = (int)MathF.Floor(frame);
        var frac = frame - iframe;
        for (var i = 0; i < Bones.Count && i < pos.Length; i++)
        {
            var bone = Bones[i];
            var panim = s.AnimIndex + i * 12;
            var p = pos[i];
            p.X = bone.Value[0];
            p.Y = bone.Value[1];
            p.Z = bone.Value[2];
            if (panim + 12 <= Data.Length)
            {
                for (var j = 0; j < 3; j++)
                {
                    var off = U16(Data, panim + j * 2);
                    if (off != 0)
                        p = SetComponent(p, j, bone.Value[j] + ChannelValue(panim, off, iframe, frac) * bone.Scale[j]);
                }
            }
            pos[i] = p;

            var q = Quaternion.Identity;
            var angles = new Vector3(bone.Value[3], bone.Value[4], bone.Value[5]);
            if (panim + 12 <= Data.Length)
            {
                for (var j = 0; j < 3; j++)
                {
                    var off = U16(Data, panim + (j + 3) * 2);
                    if (off != 0)
                        angles = SetComponent(angles, j,
                            bone.Value[j + 3] + ChannelValue(panim, off, iframe, frac) * bone.Scale[j + 3]);
                }
            }
            q = AngleQuaternion(angles);
            quat[i] = q;
        }
    }

    float ChannelValue(int panim, int offset, int frame, float frac)
    {
        var p = panim + offset;
        var raw = U16(Data, p);
        var valid = raw & 0xFF;
        var total = (raw >> 8) & 0xFF;
        var k = frame;
        if (total < valid)
            k = 0;
        while (total <= k && valid > 0)
        {
            k -= total;
            p += (valid + 1) * 2;
            if (p + 2 > Data.Length)
                return 0f;
            raw = U16(Data, p);
            valid = raw & 0xFF;
            total = (raw >> 8) & 0xFF;
            if (total < valid)
                k = 0;
        }
        if (valid == 0)
            return 0f;
        float ValueAt(int idx)
        {
            var at = p + idx * 2;
            return at + 2 <= Data.Length ? (short)U16(Data, at) : (short)0;
        }
        if (valid > k)
        {
            if (valid > k + 1)
                return ValueAt(k + 1) * (1f - frac) + frac * ValueAt(k + 2);
            return ValueAt(k + 1);
        }
        if (total <= k + 1)
            return ValueAt(valid) * (1f - frac) + frac * ValueAt(valid + 2);
        return ValueAt(valid);
    }

    static Vector3 SetComponent(Vector3 v, int i, float value)
    {
        if (i == 0) v.X = value;
        else if (i == 1) v.Y = value;
        else v.Z = value;
        return v;
    }

    /// <summary>GoldSrc AngleQuaternion: angles in radians, XYZ order.</summary>
    public static Quaternion AngleQuaternion(Vector3 angles)
    {
        var sr = MathF.Sin(angles.X * 0.5f);
        var cr = MathF.Cos(angles.X * 0.5f);
        var sp = MathF.Sin(angles.Y * 0.5f);
        var cp = MathF.Cos(angles.Y * 0.5f);
        var sy = MathF.Sin(angles.Z * 0.5f);
        var cy = MathF.Cos(angles.Z * 0.5f);
        return new Quaternion(sr * cp * cy - cr * sp * sy,
                              cr * sp * cy + sr * cp * sy,
                              cr * cp * sy - sr * sp * cy,
                              cr * cp * cy + sr * sp * sy);
    }

    static Vector3 V3(byte[] d, int o) => new Vector3(F32(d, o), F32(d, o + 4), F32(d, o + 8));
    static float F32(byte[] d, int o) => BitConverter.ToSingle(d, o);
    static int I32(byte[] d, int o) => BitConverter.ToInt32(d, o);
    static ushort U16(byte[] d, int o) => BitConverter.ToUInt16(d, o);

    static string CStr(byte[] d, int o, int len)
    {
        var end = o;
        var max = Math.Min(o + len, d.Length);
        while (end < max && d[end] != 0)
            end++;
        return System.Text.Encoding.Latin1.GetString(d, o, end - o);
    }
}
