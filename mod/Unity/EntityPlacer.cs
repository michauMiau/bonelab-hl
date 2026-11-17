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
            var go = new GameObject("HL1PlayerStart");
            go.transform.position = MapBuilder.ToUnityPoint(o);
            go.transform.rotation = Quaternion.Euler(0f, 180f - yaw, 0f);
            log($"info_player_start at unity {go.transform.position} yaw {yaw}");
            try
            {
                var rig = Player.RigManager;
                if (rig is null)
                    log("RigManager not ready, spawn point recorded only");
                else
                {
                    rig.TeleportEvent(go.transform);
                    log("player teleported to the spawn point");
                }
            }
            catch (System.Exception ex)
            {
                log("teleport failed: " + ex.Message);
            }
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
}
