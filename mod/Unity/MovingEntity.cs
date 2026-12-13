using HL1MapLoader.Bsp;
using UnityEngine;

namespace HL1MapLoader.Unity;

public sealed class MovingEntity
{
    public GameObject Go;
    public string TargetName = "";
    public string Classname = "";
    public Vector3 MoveDir;
    public float Travel;
    public float Speed;
    public bool Open;
    public float T;
    public bool Rotates;
    public float Rotation;
}

public static class MovingEntityBuilder
{
    static readonly HashSet<string> MovingClasses = new()
    {
        "func_door", "func_door_rotating", "func_plat", "func_rotating", "func_pushable", "func_button",
    };

    public static HashSet<int> Collect(BspFile bsp)
    {
        var set = new HashSet<int>();
        foreach (var e in bsp.Entities)
        {
            var cn = e.Keys.TryGetValue("classname", out var c) ? c : "";
            if (!MovingClasses.Contains(cn))
                continue;
            if (!e.Keys.TryGetValue("model", out var mv) || mv.Length < 2 || mv[0] != '*')
                continue;
            if (int.TryParse(mv.Substring(1), out var model) && model >= 0 && model < bsp.Models.Count)
                set.Add(model);
        }
        return set;
    }

    public static Dictionary<string, List<MovingEntity>> Build(
        BspFile bsp, List<FaceMesh> meshes, HashSet<int> moving, Transform parent, System.Action<string> log)
    {
        var built = new Dictionary<string, List<MovingEntity>>();
        var shader = MapBuilder.FindShader();
        if (shader == null)
        {
            log("moving entities: no shader found");
            return built;
        }
        foreach (var e in bsp.Entities)
        {
            var cn = e.Keys.TryGetValue("classname", out var c) ? c : "";
            if (!MovingClasses.Contains(cn))
                continue;
            if (!e.Keys.TryGetValue("model", out var mv) || mv.Length < 2 || mv[0] != '*')
                continue;
            if (!int.TryParse(mv.Substring(1), out var model) || !moving.Contains(model))
                continue;

            var faces = meshes.Where(m => m.ModelIndex == model).ToList();
            if (faces.Count == 0)
                continue;
            var atlas = BakedAtlasBuilder.Build(bsp, faces, pageSize: 256);
            if (atlas.Pages.Count == 0)
                continue;

            var go = new GameObject("HL1Move_" + cn);
            go.transform.SetParent(parent, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = MapBuilder.BuildMesh(atlas.Pages[0], faces, false);
            var mr = go.AddComponent<MeshRenderer>();
            var mat = new Material(shader) { name = "HL1MoveMat" };
            var tex = PageTexture(atlas.Pages[0]);
            foreach (var prop in new[] { "_MainTex", "_BaseMap", "_Texture" })
                mat.SetTexture(prop, tex);
            mr.sharedMaterial = mat;
            var col = go.AddComponent<MeshCollider>();
            col.sharedMesh = mf.sharedMesh;

            var size = mf.sharedMesh.bounds.size;
            var dir = ParseVector(e.Keys, "movedir") ?? Vector3.up;
            var distance = e.Keys.TryGetValue("distance", out var d) && float.TryParse(d, out var dg) ? dg : 90f;
            var me = new MovingEntity
            {
                Go = go,
                TargetName = e.Keys.TryGetValue("targetname", out var n) ? n : "",
                Classname = cn,
                MoveDir = dir.normalized,
                Travel = Vector3.Dot(size, dir.normalized),
                Speed = e.Keys.TryGetValue("speed", out var s) && float.TryParse(s, out var sp) ? sp : 100f,
                Rotates = cn == "func_door_rotating",
                Rotation = 180f - distance,
            };
            if (me.Travel < 1e-3f)
                me.Travel = 1f;
            if (!built.TryGetValue(mv, out var byModel))
                built[mv] = byModel = new List<MovingEntity>();
            byModel.Add(me);
            if (me.TargetName.Length > 0)
            {
                var key = "n:" + me.TargetName;
                if (!built.TryGetValue(key, out var byName))
                    built[key] = byName = new List<MovingEntity>();
                byName.Add(me);
            }
            log($"  {cn}[{me.TargetName}] model={mv} travel={me.Travel:0.00} speed={me.Speed:0.#} dir={me.MoveDir}");
        }
        log("moving entities: " + built.Count / 2);
        return built;
    }

    public static Vector3? ParseVector(Dictionary<string, string> keys, string key)
    {
        if (!keys.TryGetValue(key, out var v))
            return null;
        var p = v.Split(' ');
        if (p.Length != 3
            || !float.TryParse(p[0], out var x)
            || !float.TryParse(p[1], out var y)
            || !float.TryParse(p[2], out var z))
            return null;
        return MapBuilder.ToUnityDir(new Bsp.BspVector3(x, y, z));
    }

    static Texture2D PageTexture(Page page)
    {
        var tex = new Texture2D(page.Size, page.Size, TextureFormat.RGBA32, true)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };
        var pixels = new Color32[page.Size * page.Size];
        for (var i = 0; i < pixels.Length; i++)
        {
            var o = i * 4;
            pixels[i] = new Color32(page.Pixels[o], page.Pixels[o + 1], page.Pixels[o + 2], page.Pixels[o + 3]);
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        return tex;
    }
}
