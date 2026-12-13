using System;
using System.Collections.Generic;
using System.IO;
using BoneLib;
using HL1MapLoader.Bsp;
using HL1MapLoader.HlModel;
using UnityEngine;

namespace HL1MapLoader.Unity;

/// <summary>
/// Spawns one HlNpc per monster_* entity in the loaded BSP, using the entity's
/// origin/angle/body/skin keyvalues, so the level's own population comes from
/// the map instead of a menu.
/// </summary>
public static class HlNpcSpawner
{
    static readonly List<HlNpc> _live = new();
    static Transform _parent;
    static Shader _shader;
    static string _dir;
    static Action<string> _log;

    public static int Count => _live.Count;

    public static HlNpc FindNearest(Vector3 pos, float radius)
    {
        HlNpc best = null;
        var bestSq = radius * radius;
        foreach (var n in _live)
        {
            var d = (n.Transform.position - pos).sqrMagnitude;
            if (d < bestSq)
            {
                bestSq = d;
                best = n;
            }
        }
        return best;
    }

    public static HlNpc FindByName(string targetName)
    {
        if (string.IsNullOrEmpty(targetName))
            return null;
        foreach (var n in _live)
            if (n.TargetName == targetName)
                return n;
        return null;
    }

    public static Transform Root => _parent;

    public static void Init(string modelDir, Shader shader, Action<string> log)
    {
        _dir = modelDir;
        _shader = shader;
        _log = log;
        if (_parent == null)
            _parent = new GameObject("HL1NPCs").transform;
        log($"HL NPC spawner ready, models in {modelDir}");
    }

    public static void Unload()
    {
        foreach (var npc in _live)
            UnityEngine.Object.Destroy(npc.Root);
        _live.Clear();
        if (_parent is not null)
            UnityEngine.Object.Destroy(_parent.gameObject);
        _parent = null;
    }

    /// <summary>Set by Entry: the info_node graph used for pathing.</summary>
    public static HL1MapLoader.Bsp.NodeGraph Graph;

    /// <summary>Set by Entry: what happens when a monster lands a hit.</summary>
    public static Action<float, Vector3> OnPlayerHurt;

    /// <summary>Set by Entry: sight range in metres (HL1 m_flDistLook 2048 units).</summary>
    public static float ViewDistance = 55f;

    public static void Update(float dt)
    {
        if (_live.Count == 0)
            return;
        var head = Player.Head;
        if (head is null)
            return; // the rig does not exist yet (hub, or before the teleport)
        var player = head.position;
        const float eye = 0.55f;
        var root = Player.RigManager is not null ? Player.RigManager.gameObject.transform : null;
        foreach (var npc in _live)
        {
            npc.Tick(dt, _log);
            if (npc.Brain is not null)
            {
                npc.Brain.PlayerRoot = root;
                npc.Brain.Tick(dt, player, eye, _log);
            }
        }
    }

    /// <summary>Monster classnames mapped onto valve model stems.</summary>
    public static string ModelFor(string classname)
    {
        var stem = classname.StartsWith("monster_", StringComparison.Ordinal)
            ? classname.Substring("monster_".Length)
            : classname;
        return stem switch
        {
            "human_grunt" or "grunt" => "hgrunt",
            "male_assassin" or "female_assassin" => "barney",
            "alien_grunt" => "controller",
            "alien_controller" => "controller",
            "alien_slave" => "controller",
            "big_momma" => "houndeye",
            "turret" => "turret",
            _ => stem
        };
    }

    public static int SpawnFromBsp(BspFile bsp)
    {
        if (_parent is null && _shader is not null)
            _parent = new GameObject("HL1NPCs").transform;
        if (_parent is null || _shader is null)
        {
            _log?.Invoke("HL NPC spawner not initialised");
            return 0;
        }
        var spawned = 0;
        foreach (var e in bsp.Entities)
        {
            var cn = e.Keys.TryGetValue("classname", out var c) ? c : "";
            if (!cn.StartsWith("monster_", StringComparison.Ordinal))
                continue;
            if (e.Origin is not { } origin)
            {
                _log?.Invoke($"{cn}: no origin, skipped");
                continue;
            }
            var model = ModelFor(cn);
            var path = Path.Combine(_dir, model + ".mdl");
            if (!File.Exists(path))
            {
                _log?.Invoke($"{cn}: no model file {model}.mdl");
                continue;
            }
            if (Spawn(e, cn, model, path, origin))
                spawned++;
        }
        _log?.Invoke($"HL NPCs spawned from map: {spawned} of {_live.Count} total");
        return spawned;
    }

    static bool Spawn(Entity e, string classname, string model, string path, BspVector3 origin)
    {
        try
        {
            var texPath = path.Substring(0, path.Length - 4) + "t.mdl";
            var tex = File.Exists(texPath) ? File.ReadAllBytes(texPath) : null;
            var file = StudioFile.Load(File.ReadAllBytes(path), tex, Path.GetFileName(path));

            var body = e.Keys.TryGetValue("body", out var bv) && int.TryParse(bv, out var b) ? b : 0;
            var skin = e.Keys.TryGetValue("skin", out var sv) && int.TryParse(sv, out var s) ? s : 0;
            HlAvatar.Body = body;
            HlAvatar.Skin = skin;

            var pos = MapBuilder.ToUnityPoint(origin);
            var yaw = e.Keys.TryGetValue("angle", out var av) && float.TryParse(av, out var y) ? y
                : e.Keys.TryGetValue("angles", out var ag) && ag.Split(' ').Length > 1
                  && float.TryParse(ag.Split(' ')[1], out var y2) ? y2 : 0f;

            var root = new GameObject("HL1NPC:" + classname);
            root.transform.SetParent(_parent, false);
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0f, 90f - yaw, 0f);

            var avatar = HlAvatar.Create(file, root.transform, _shader, _log, HlAvatar.HitboxesEnabled);
            avatar.UnitScale = 0.0254f;
            avatar.Root.transform.localScale = Vector3.one * avatar.UnitScale;

            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            var targetName = e.Keys.TryGetValue("targetname", out var tn) ? tn : "";
            var health = e.Keys.TryGetValue("health", out var hv) && float.TryParse(hv, out var h) ? h : 100f;
            var npc = new HlNpc(file, avatar, root, classname, targetName, 0) { Health = health };

            var idle = file.FindSequence("idle1") >= 0 ? "idle1"
                : file.FindSequence("idle") >= 0 ? "idle"
                : file.Sequences.Count > 0 ? file.Sequences[0].Label : null;
            if (idle is not null && !avatar.Play(idle))
                _log?.Invoke($"{classname}: no idle sequence");
            _log?.Invoke($"{classname}[{targetName}] at {pos} body={body} skin={skin} hp={health} seq={idle}");

            npc.Brain = new HlMonsterBrain(npc, HlMonsterBrain.KindFor(classname, model))
            {
                PlayerHurt = OnPlayerHurt,
                Graph = Graph,
                ViewDistance = ViewDistance
            };
            _live.Add(npc);
            return true;
        }
        catch (Exception ex)
        {
            _log?.Invoke($"{classname}: spawn failed: {ex.Message}");
            return false;
        }
    }
}
