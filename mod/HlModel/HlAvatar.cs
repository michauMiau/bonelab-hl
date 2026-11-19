using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Collections;
using Vector3 = UnityEngine.Vector3;
using Quaternion = UnityEngine.Quaternion;

namespace HL1MapLoader.HlModel;

/// <summary>
/// Runtime Half-Life studio model: bone hierarchy in GoldSrc coordinates under a
/// z-up -> y-up root, one SkinnedMeshRenderer per model, HL1 sequence playback.
/// </summary>
public sealed class HlAvatar
{
    public readonly StudioFile File;
    public readonly GameObject Root;
    public readonly Transform[] Bones;
    public readonly SkinnedMeshRenderer[] Renderers;
    public int CurrentSequence = -1;
    public float Playback;

    public string CurrentSequenceLabel =>
        CurrentSequence >= 0 && CurrentSequence < File.Sequences.Count
            ? File.Sequences[CurrentSequence].Label : "";

    public int SequenceFrames =>
        CurrentSequence >= 0 && CurrentSequence < File.Sequences.Count
            ? File.Sequences[CurrentSequence].NumFrames : 0;
    public static bool FlipV = false;
    public static int Body;
    public static int Skin;
    public float UnitScale = 0.0254f;
    public static bool UseSkinning = true;
    public static bool HitboxesEnabled = true;

    readonly System.Numerics.Vector3[] _pos;
    readonly System.Numerics.Quaternion[] _quat;

    HlAvatar(StudioFile file, GameObject root, Transform[] bones, SkinnedMeshRenderer[] renderers)
    {
        File = file;
        Root = root;
        Bones = bones;
        Renderers = renderers;
        _pos = new System.Numerics.Vector3[Math.Max(1, file.Bones.Count)];
        _quat = new System.Numerics.Quaternion[Math.Max(1, file.Bones.Count)];
    }

    public static HlAvatar Create(StudioFile file, Transform parent, Shader shader,
                                  Action<string> log = null, bool hitboxes = false)
    {
        var root = new GameObject("HLModel:" + (file.Name.Length > 0 ? file.Name : "model"));
        root.transform.SetParent(parent, false);
        // GoldSrc is z-up, Unity is y-up: rotate the whole rig by -90 deg about X.
        root.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

        var bones = new Transform[file.Bones.Count];
        for (var i = 0; i < file.Bones.Count; i++)
        {
            var go = new GameObject("Bone:" + file.Bones[i].Name);
            var b = file.Bones[i];
            go.transform.SetParent(b.Parent >= 0 && b.Parent < bones.Length ? bones[b.Parent] : root.transform, false);
            bones[i] = go.transform;
        }

        var renderers = new List<SkinnedMeshRenderer>();
        for (var bp = 0; bp < file.Bodyparts.Count; bp++)
        {
            var bodypart = file.Bodyparts[bp];
            // Half-Life picks one model per bodypart: (body / base) % nummodels
            var count = bodypart.Models.Count;
            var index = count > 0 ? (Body / bodypart.Base) % count : 0;
            if (index < 0 || index >= count)
                index = 0;
            var part = bodypart.Models[index];
            log?.Invoke($"bodypart {bp} '{bodypart.Name}': model {index}/{count} ({part.Name})");
            if (part.Meshes.Count == 0 || part.Vertices.Count == 0)
                continue;
            var renderer = BuildModel(file, part, bones, root.transform, shader, bp, index, log);
            if (renderer != null)
                renderers.Add(renderer);
        }

        var avatar = new HlAvatar(file, root, bones, renderers.ToArray());
        if (hitboxes && HitboxesEnabled)
            avatar.CreateHitboxes(log);
        if (file.Sequences.Count > 0)
            avatar.SetPose(0, 0f);
        return avatar;
    }

    static SkinnedMeshRenderer BuildModel(StudioFile file, StudioModelPart part, Transform[] bones,
                                          Transform parent, Shader shader, int bp, int model,
                                          Action<string> log)
    {
        var verts = new Il2CppSystem.Collections.Generic.List<Vector3>();
        var norms = new Il2CppSystem.Collections.Generic.List<Vector3>();
        var uvs = new Il2CppSystem.Collections.Generic.List<Vector2>();
        var boneIdx = new List<int>();
        var skinOrder = new List<int>();
        var skinTris = new Dictionary<int, Il2CppSystem.Collections.Generic.List<int>>();

        foreach (var sm in part.Meshes)
        {
            var start = verts.Count;
            var skinIndex = sm.SkinRef;
            if (file.NumSkinRef > 0)
            {
                var family = Skin % Math.Max(1, file.NumSkinFamilies);
                var at = family * file.NumSkinRef + sm.SkinRef;
                if (at >= 0 && at < file.SkinRefTable.Length)
                    skinIndex = file.SkinRefTable[at];
            }
            if (skinIndex < 0 || skinIndex >= file.Textures.Count)
                skinIndex = 0;
            var tex = skinIndex < file.Textures.Count ? file.Textures[skinIndex] : null;
            var tw = tex is { Width: > 0 } ? tex.Width : 1;
            var th = tex is { Height: > 0 } ? tex.Height : 1;
            for (var i = 0; i < sm.FlatVerts.Count; i++)
            {
                var vi = sm.FlatVerts[i];
                var ni = sm.FlatNormals[i];
                verts.Add(new Vector3(part.Vertices[vi].X, part.Vertices[vi].Y, part.Vertices[vi].Z));
                norms.Add(new Vector3(part.Normals[ni].X, part.Normals[ni].Y, part.Normals[ni].Z));
                var uv = sm.FlatUVs[i];
                uvs.Add(new Vector2(uv.X / tw, FlipV ? 1f - uv.Y / th : uv.Y / th));
                boneIdx.Add(sm.FlatBones[i]);
            }
            if (!skinTris.TryGetValue(skinIndex, out var list))
            {
                list = new Il2CppSystem.Collections.Generic.List<int>();
                skinTris[skinIndex] = list;
                skinOrder.Add(skinIndex);
            }
            foreach (var t in sm.Triangles)
                list.Add(t + start);
        }

        if (verts.Count == 0 || skinOrder.Count == 0)
            return null;

        var mesh = new Mesh { name = $"HLMesh bp{bp} m{model}" };
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = skinOrder.Count;
        for (var i = 0; i < skinOrder.Count; i++)
        {
            var tris = skinTris[skinOrder[i]];
            mesh.SetTriangles(tris, i);
        }
        var bind = new Matrix4x4[bones.Length];
        for (var i = 0; i < bind.Length; i++)
            bind[i] = Matrix4x4.identity;
        mesh.bindposes = bind;
        var perVertex = new NativeArray<byte>(boneIdx.Count, Allocator.Temp);
        var weights = new NativeArray<BoneWeight1>(boneIdx.Count, Allocator.Temp);
        for (var i = 0; i < boneIdx.Count; i++)
        {
            perVertex[i] = 1;
            var bi = boneIdx[i];
            if (bi < 0 || bi >= bones.Length)
                bi = 0;
            weights[i] = new BoneWeight1 { boneIndex = bi, weight = 1f };
        }
        mesh.SetBoneWeights(perVertex, weights);
        perVertex.Dispose();
        weights.Dispose();
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f);

        var go = new GameObject($"HLModel bp{bp} m{model}");
        go.transform.SetParent(parent, false);
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        var mats = new Material[skinOrder.Count];
        for (var i = 0; i < skinOrder.Count; i++)
        {
            mats[i] = new Material(shader) { name = $"HLMat bp{bp} m{model} s{skinOrder[i]}" };
            var skin = skinOrder[i];
            if (skin >= 0 && skin < file.Textures.Count && file.Textures[skin].Rgba.Length > 0)
            {
                var tex = BuildTexture(file.Textures[skin]);
                foreach (var prop in new[] { "_MainTex", "_BaseMap", "_Texture" })
                    mats[i].SetTexture(prop, tex);
            }
        }
        if (!UseSkinning)
        {
            var plain = go.AddComponent<MeshRenderer>();
            plain.materials = mats;
            log?.Invoke($"HLModel bp{bp} m{model}: {verts.Count} verts (unskinned), {skinOrder.Count} skins");
            return null;
        }
        var mr = go.AddComponent<SkinnedMeshRenderer>();
        mr.sharedMesh = mesh;
        mr.bones = bones;
        mr.rootBone = bones.Length > 0 ? bones[0] : go.transform;
        mr.updateWhenOffscreen = true;
        mr.materials = mats;
        log?.Invoke($"HLModel bp{bp} m{model}: {verts.Count} verts, {skinOrder.Count} skins, " +
                    $"submeshes={mesh.subMeshCount} idx={mesh.triangles.Length} " +
                    $"mats={mats.Length} shader={mats[0].shader?.name} tex={mats[0].mainTexture?.name} " +
                    string.Join(",", skinOrder));
        return mr;
    }



    static Texture2D BuildTexture(StudioTexture t)
    {
        var tex = new Texture2D(Mathf.Max(1, t.Width), Mathf.Max(1, t.Height), TextureFormat.RGBA32, false)
        {
            name = "HLTex:" + t.Name,
            filterMode = FilterMode.Bilinear,
        };
        var n = Mathf.Max(1, t.Width) * Mathf.Max(1, t.Height);
        var pixels = new Color32[n];
        for (var i = 0; i < n; i++)
        {
            var a = t.Rgba.Length >= (i + 1) * 4 ? t.Rgba[i * 4 + 3] : (byte)255;
            pixels[i] = new Color32(t.Rgba[i * 4], t.Rgba[i * 4 + 1], t.Rgba[i * 4 + 2], a);
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        return tex;
    }

    public void CreateHitboxes(Action<string> log = null)
    {
        foreach (var hb in File.Hitboxes)
        {
            if (hb.Bone < 0 || hb.Bone >= Bones.Length)
                continue;
            var go = new GameObject("Hitbox g" + hb.Group);
            go.transform.SetParent(Bones[hb.Bone], false);
            var col = go.AddComponent<BoxCollider>();
            var min = new Vector3(hb.Min.X, hb.Min.Y, hb.Min.Z);
            var max = new Vector3(hb.Max.X, hb.Max.Y, hb.Max.Z);
            var c = (min + max) * 0.5f;
            col.center = c;
            col.size = new Vector3(Mathf.Abs(max.x - min.x), Mathf.Abs(max.y - min.y), Mathf.Abs(max.z - min.z));
            log?.Invoke($"hitbox bone{hb.Bone} group{hb.Group} center=({c.x:F2},{c.y:F2},{c.z:F2}) " +
                        $"size=({col.size.x:F2},{col.size.y:F2},{col.size.z:F2})");
        }
    }

    public void Play(int index)
    {
        if (index < 0 || index >= File.Sequences.Count)
            return;
        CurrentSequence = index;
        Playback = 0f;
    }

    public bool Play(string label)
    {
        var i = File.FindSequence(label);
        if (i < 0)
            return false;
        Play(i);
        return true;
    }

    public void SetPose(int index, float frame)
    {
        if (index < 0 || index >= File.Sequences.Count)
            return;
        CurrentSequence = index;
        ApplyFrame(File.Sequences[index], frame);
    }

    public void Tick(float dt)
    {
        if (CurrentSequence < 0 || CurrentSequence >= File.Sequences.Count)
            return;
        var seq = File.Sequences[CurrentSequence];
        if (seq.NumFrames <= 1)
            return;
        var fps = seq.Fps > 0.01f ? seq.Fps : 20f;
        Playback += dt * fps;
        var last = seq.NumFrames - 1;
        if ((seq.Flags & 0x0001) != 0)
        {
            if (last > 0)
                Playback -= Mathf.Floor(Playback / last) * last;
        }
        else if (Playback > last)
        {
            Playback = 0f;
        }
        ApplyFrame(seq, Playback);
    }

    void ApplyFrame(StudioSequence seq, float frame)
    {
        File.Evaluate(seq, frame, _pos, _quat);
        for (var i = 0; i < Bones.Length && i < File.Bones.Count; i++)
        {
            Bones[i].localPosition = new Vector3(_pos[i].X, _pos[i].Y, _pos[i].Z);
            Bones[i].localRotation = new UnityEngine.Quaternion(_quat[i].X, _quat[i].Y, _quat[i].Z, _quat[i].W);
        }
    }
}
