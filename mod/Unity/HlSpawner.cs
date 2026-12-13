using System;
using System.Collections.Generic;
using System.IO;
using BoneLib;
using HL1MapLoader.HlModel;
using UnityEngine;

namespace HL1MapLoader.Unity;

/// <summary>Loads Half-Life studio models from disk and spawns them as HL1-animated avatars.</summary>
public static class HlSpawner
{
    static readonly List<HlAvatar> _live = new();
    static Transform _parent;
    static Shader _shader;
    static string _dir;
    static string _pending;
    static bool _boundsLogged;
    static readonly List<HlNpc> _brains = new();
    static Vector3 _playerPos;
    static bool _menuBuilt;

    /// <summary>Set by Entry: what happens when a monster lands a hit.</summary>
    public static Action<float, Vector3> OnPlayerHurt;

    public static void Init(string modelDir, Action<string> log)
    {
        _dir = modelDir;
        _shader ??= MapBuilder.FindShader();
        if (_shader is null)
        {
            log("HL models: no shader found");
            return;
        }
        _parent = new GameObject("HL1Models").transform;
        log($"HL models ready, dir={(Directory.Exists(modelDir) ? modelDir : "MISSING " + modelDir)}");
    }

    public static string Dir => _dir;
    public static Transform Root => _parent;

    public static string[] ListModels()
    {
        if (_dir is null || !Directory.Exists(_dir))
            return Array.Empty<string>();
        var files = Directory.GetFiles(_dir, "*.mdl");
        var result = new List<string>();
        foreach (var f in files)
        {
            var name = Path.GetFileNameWithoutExtension(f);
            // texture-only companions ("scientistt.mdl") carry the skin, not a body
            if (name.EndsWith("t", StringComparison.OrdinalIgnoreCase))
            {
                var stem = name.Substring(0, name.Length - 1);
                if (File.Exists(Path.Combine(_dir, stem + ".mdl")))
                    continue;
            }
            result.Add(f);
        }
        result.Sort(StringComparer.OrdinalIgnoreCase);
        return result.ToArray();
    }

    public static void SpawnByName(string name, Action<string> log)
    {
        foreach (var path in ListModels())
            if (Path.GetFileNameWithoutExtension(path).Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                Spawn(path, log);
                return;
            }
        log("HL model not found: " + name);
    }

    public static void Spawn(string path, Action<string> log)
    {
        log0 = log;
        if (!TryAnchor(out var at, log))
        {
            _pending = path;
            log("no player rig yet, deferring spawn of " + Path.GetFileName(path));
            return;
        }
        SpawnAt(path, at, log);
    }

    static void SpawnAt(string path, Vector3 at, Action<string> log)
    {
        try
        {
            var main = File.ReadAllBytes(path);
            var texPath = TextureCompanion(path);
            var tex = File.Exists(texPath) ? File.ReadAllBytes(texPath) : null;
            var file = StudioFile.Load(main, tex, Path.GetFileName(path));
            log($"loaded {Path.GetFileName(path)}: {file.Bones.Count} bones, {file.Sequences.Count} seq, " +
                $"{file.Textures.Count} tex, {file.Bodyparts.Count} bodyparts, {file.Hitboxes.Count} hitboxes");

            var go = new GameObject("HL1NPC:" + Path.GetFileNameWithoutExtension(path));
            go.transform.position = at;
            // face the player: a monster that spawns in front of you should be
            // looking at you, not at the wall behind
            var toPlayer = _playerPos - at;
            if (toPlayer.sqrMagnitude > 0.01f)
                go.transform.rotation = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);

            var avatar = HlAvatar.Create(file, go.transform, _shader, log, HlAvatar.HitboxesEnabled);
            avatar.UnitScale = 0.0254f;
            avatar.Root.transform.localScale = Vector3.one * avatar.UnitScale;
            var seq = file.FindSequence("idle1") >= 0 ? "idle1" : (file.Sequences.Count > 0 ? file.Sequences[0].Label : null);
            if (seq is not null && avatar.Play(seq))
                log("playing " + seq);
            _live.Add(avatar);
            var modelStem = Path.GetFileNameWithoutExtension(path);
            var npc = new HlNpc(file, avatar, go, "monster_" + modelStem, "", 0);
            npc.Brain = new HlMonsterBrain(npc, HlMonsterBrain.KindFor("monster_" + modelStem, modelStem))
            {
                PlayerHurt = OnPlayerHurt,
                Graph = HlNpcSpawner.Graph,
                ViewDistance = HlNpcSpawner.ViewDistance
            };
            _brains.Add(npc);
            log("spawned at " + at);
        }
        catch (Exception e)
        {
            log("HL spawn failed: " + e);
        }
    }

    public static void Update(float dt)
    {
        var headNow = Player.Head;
        if (headNow is not null)
            _playerPos = headNow.position;
        if (_pending is not null && TryAnchor(out var at, log0))
        {
            var path = _pending;
            _pending = null;
            SpawnAt(path, at, log0);
        }
        foreach (var a in _live)
        {
            a.Tick(dt);
            if (!_boundsLogged)
            {
                foreach (var r in a.Renderers)
                {
                    var b = r.bounds;
                    log0?.Invoke($"renderer {r.name}: center=({b.center.x:F2},{b.center.y:F2},{b.center.z:F2}) " +
                                 $"size=({b.size.x:F2},{b.size.y:F2},{b.size.z:F2}) visible={r.isVisible} " +
                                 $"bones={r.bones.Length} meshVerts={r.sharedMesh?.vertexCount}");
                }
                _boundsLogged = true;
            }
        }
        if (_brains.Count > 0)
        {
            var head = Player.Head;
            if (head is not null)
            {
                _playerPos = head.position;
                var root = Player.RigManager is not null ? Player.RigManager.gameObject.transform : null;
                foreach (var n in _brains)
                {
                    if (n.Brain is null)
                        continue;
                    n.Brain.PlayerRoot = root;
                    n.Brain.Tick(dt, head.position, 0.55f, log0);
                }
            }
        }
    }

    static System.Action<string> log0;

    static bool TryAnchor(out Vector3 at, Action<string> log = null)
    {
        var head = Player.Head;
        log?.Invoke($"anchor: head={(head is null ? "null" : head.position.ToString("F2"))} " +
                    $"cam={(Camera.main is null ? "null" : Camera.main.transform.position.ToString("F2"))}");
        var c2 = Camera.main;
        if (c2 is not null)
        {
            at = c2.transform.position + c2.transform.forward * 1.5f + Vector3.down * 0.1f;
            return true;
        }
        if (head is not null)
        {
            at = head.position + head.forward * 2f + Vector3.down * 0.2f;
            return true;
        }
        at = Vector3.zero;
        return false;
    }

    public static void Unload()
    {
        foreach (var avatar in _live)
        {
            if (avatar?.Root != null)
                UnityEngine.Object.Destroy(avatar.Root);
        }
        foreach (var npc in _brains)
        {
            if (npc?.Root != null)
                UnityEngine.Object.Destroy(npc.Root);
        }
        _live.Clear();
        _brains.Clear();
        _pending = null;
        _boundsLogged = false;
        if (_parent != null)
        {
            UnityEngine.Object.Destroy(_parent.gameObject);
            _parent = null;
        }
    }

    static string TextureCompanion(string path)
    {
        var dir = Path.GetDirectoryName(path) ?? "";
        var name = Path.GetFileNameWithoutExtension(path);
        return Path.Combine(dir, name + "t.mdl");
    }

    public static void BuildMenu(Action<string> log)
    {
        if (_menuBuilt)
            return;
        try
        {
            var root = BoneLib.BoneMenu.Page.Root;
            if (root is null)
                return;
            var models = ListModels();
            var page = root.CreatePage("HL1 NPCs", new Color(0.35f, 0.75f, 1f), models.Length + 1, false);
            foreach (var path in models)
            {
                var label = Path.GetFileNameWithoutExtension(path);
                page.CreateFunction(label, Color.white, () => Spawn(path, log));
            }
            page.CreateFunction("Clear NPCs", new Color(0.9f, 0.3f, 0.2f), () => Unload());
            root.Add(root.CreatePageLink(page));
            _menuBuilt = true;
            log($"BoneMenu: {models.Length} HL models listed");
        }
        catch (Exception e)
        {
            log("BoneMenu HL model list failed: " + e.Message);
        }
    }
}
