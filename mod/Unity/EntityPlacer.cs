using HL1MapLoader.Bsp;
using BoneLib;
using UnityEngine;

namespace HL1MapLoader.Unity;

public static class EntityPlacer
{
    public static string ChangelevelMap = "";

    public static void Apply(BspFile bsp, System.Action<string> log)
    {
        var counts = new SortedDictionary<string, int>();
        foreach (var e in bsp.Entities)
        {
            var cn = e.Keys.TryGetValue("classname", out var c) ? c : "(none)";
            counts[cn] = counts.GetValueOrDefault(cn) + 1;
        }
        log("entities: " + bsp.Entities.Count + " total, " + counts.Count + " classnames");
        foreach (var (cn, n) in counts)
            log($"  {n,4} {cn}");

        PlacePlayerStart(bsp, log);
        ReadChangelevel(bsp, log);
        LogGraph(bsp, log);
    }

    public static (Vector3 pos, Quaternion rot)? PendingSpawn { get; private set; }
    public static bool Enabled = true;
    static bool _waited;
    static int _failCount;

    public static void ClearPendingSpawn()
    {
        PendingSpawn = null;
        _waited = false;
    }

    public static void TryApplySpawn(System.Action<string> log)
    {
        if (!Enabled)
            return;
        var pending = PendingSpawn;
        if (pending is null)
            return;
        try
        {
            var rig = Player.RigManager;
            if (rig is null)
            {
                if (!_waited)
                {
                    _waited = true;
                    log($"waiting for the player rig (head {Player.Head != null}, avatar {Player.Avatar != null}, physics {Player.PhysicsRig != null})");
                }
                return;
            }
            var go = new GameObject("HL1PlayerStart");
            go.transform.position = pending.Value.pos;
            go.transform.rotation = pending.Value.rot;
            rig.TeleportEvent(go.transform);
            // the game respawns at RigManager.checkpointPosition, so writing it here
            // is what keeps the player on info_player_start after a death
            rig.checkpointPosition = pending.Value.pos;
            rig.checkpointFwd = pending.Value.rot * Vector3.forward;
            log($"player teleported to the spawn point (head was {(Player.Head != null ? "present" : "null")})");
            PendingSpawn = null;
        }
        catch (System.Exception ex)
        {
            _waited = false;
            _failCount++;
            if (_failCount == 1 || _failCount % 600 == 0)
                log($"teleport failed ({_failCount}x), will retry: {ex.Message}");
        }
    }

    static void PlacePlayerStart(BspFile bsp, System.Action<string> log)
    {
        foreach (var e in bsp.Entities)
        {
            if (!e.Keys.TryGetValue("classname", out var cn) || cn != "info_player_start")
                continue;
            if (e.Origin is not { } o)
            {
                log("info_player_start has no origin, skipped");
                return;
            }
            var yaw = e.Keys.TryGetValue("angle", out var a) && float.TryParse(a, out var y) ? y : 0f;
            var pos = MapBuilder.ToUnityPoint(o);
            var rot = Quaternion.Euler(0f, 90f - yaw, 0f);
            log($"info_player_start at unity {pos} yaw {yaw} -> unity yaw {90f - yaw}");
            PendingSpawn = (pos, rot);
            TryApplySpawn(log);
            return;
        }
        log("no info_player_start in this map");
    }

    static void ReadChangelevel(BspFile bsp, System.Action<string> log)
    {
        ChangelevelMap = "";
        foreach (var e in bsp.Entities)
        {
            if (!e.Keys.TryGetValue("classname", out var cn) || cn != "trigger_changelevel")
                continue;
            var map = e.Keys.TryGetValue("map", out var m) ? m : "";
            var target = e.Keys.TryGetValue("target", out var t) ? t : "";
            log($"trigger_changelevel map={map} target={target}");
            if (map.Length > 0)
                ChangelevelMap = map;
        }
    }

    static void LogGraph(BspFile bsp, System.Action<string> log)
    {
        var g = Bsp.IoGraphBuilder.Build(bsp);
        log(g.Report());
        foreach (var name in g.Dangling)
            log("  dangling target: " + name);
        var shown = 0;
        foreach (var (from, to) in g.Edges)
        {
            if (from.Classname.StartsWith("func_", System.StringComparison.Ordinal)
                || from.Classname.StartsWith("trigger_", System.StringComparison.Ordinal)
                || from.Classname.StartsWith("multi_", System.StringComparison.Ordinal))
            {
                log($"  {from.Classname}[{from.TargetName}] -> {to}");
                if (++shown >= 25)
                    break;
            }
        }
    }
}

public static class TriggerBuilder
{
    public static List<TriggerVolume> Build(BspFile bsp, System.Action<string> log)
    {
        var list = new List<TriggerVolume>();
        for (var i = 0; i < bsp.Entities.Count; i++)
        {
            var e = bsp.Entities[i];
            var cn = e.Keys.TryGetValue("classname", out var c) ? c : "";
            if (!cn.StartsWith("trigger_", System.StringComparison.Ordinal))
                continue;
            if (!e.Keys.TryGetValue("model", out var mv) || mv.Length < 2 || mv[0] != '*')
                continue;
            if (!int.TryParse(mv.Substring(1), out var model) || model < 0 || model >= bsp.Models.Count)
                continue;

            var mesh = BuildModelMesh(bsp, model);
            if (mesh is null)
                continue;
            var vol = new TriggerVolume
            {
                EntityIndex = i,
                Classname = cn,
                Target = e.Keys.TryGetValue("target", out var t) ? t : "",
                Landmark = e.Keys.TryGetValue("landmark", out var l) ? l : "",
                Map = e.Keys.TryGetValue("map", out var m) ? m : "",
                Bounds = mesh.bounds,
            };
            list.Add(vol);
            log($"  {cn} model={mv} bounds={vol.Bounds.size}");
        }
        log("trigger volumes: " + list.Count);
        return list;
    }

    static Mesh BuildModelMesh(BspFile bsp, int modelIndex)
    {
        Bsp.MeshBuilder.IncludeInvisible = true;
        var meshes = Bsp.MeshBuilder.BuildModel(bsp, modelIndex);
        Bsp.MeshBuilder.IncludeInvisible = false;
        var verts = new Il2CppSystem.Collections.Generic.List<UnityEngine.Vector3>();
        var tris = new Il2CppSystem.Collections.Generic.List<int>();
        foreach (var m in meshes)
        {
            if (m.Positions.Length < 3) continue;
            var b = verts.Count;
            for (var i = 0; i < m.Positions.Length; i++)
                verts.Add(MapBuilder.ToUnityPoint(m.Positions[i]));
            for (var i = 1; i + 1 < m.Positions.Length; i++)
            {
                tris.Add(b); tris.Add(b + i); tris.Add(b + i + 1);
            }
        }
        if (tris.Count == 0) return null;
        var mesh = new Mesh { name = "HL1TriggerModel" + modelIndex };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }
}
