using HL1MapLoader.Bsp;
using UnityEngine;

namespace HL1MapLoader.Unity;

public sealed class Dispatcher
{
    readonly IoGraph _graph;
    readonly BspFile _bsp;
    readonly System.Action<string> _log;
    readonly List<(float at, string name, int depth)> _queue = new();
    readonly HashSet<string> _scheduled = new();
    readonly Dictionary<string, List<MovingEntity>> _moving;
    int _fired;

    public Dispatcher(BspFile bsp, IoGraph graph, Dictionary<string, List<MovingEntity>> moving, System.Action<string> log)
    {
        _bsp = bsp;
        _graph = graph;
        _moving = moving;
        _log = log;
    }

    public void Fire(IoNode source, string via)
    {
        if (source.Targets.Count == 0)
            return;
        _log($"{via} fired {source.Classname}[{source.TargetName}] -> {string.Join(", ", source.Targets)}");
        foreach (var t in source.Targets)
            Schedule(t, 0f, 1);
        Run();
    }

    void Schedule(string name, float delay, int depth)
    {
        if (depth > 16)
        {
            _log($"  depth cap at {name}, chain stopped");
            return;
        }
        if (!_graph.ByName.TryGetValue(name, out var node))
        {
            _log($"  {name} does not exist, edge dropped");
            return;
        }
        if (!_scheduled.Add(name))
            return;
        _queue.Add((Time.time + delay, name, depth));
    }

    public void Run()
    {
        for (var guard = 0; guard < 64; guard++)
        {
            var now = Time.time;
            var due = _queue.Where(q => q.at <= now).OrderBy(q => q.at).ToList();
            if (due.Count == 0)
                break;
            foreach (var item in due)
            {
                _queue.Remove(item);
                Apply(item.name, item.depth);
            }
        }
        if (_queue.Count > 0)
            _log($"  {_queue.Count} actions still waiting on their delay");
    }

    bool Toggle(IoNode node, string what)
    {
        if (_moving is null || node.TargetName.Length == 0 || !_moving.TryGetValue("n:" + node.TargetName, out var list))
            return false;
        foreach (var me in list)
            me.Open = !me.Open;
        _log($"    {what} {node.TargetName} x{list.Count} -> {(list[0].Open ? "open" : "closed")}");
        return true;
    }

    void Apply(string name, int depth)
    {
        var node = _graph.ByName[name];
        _fired++;
        _log($"  [{_fired}] {node.Classname}[{node.TargetName}]");

        switch (node.Classname)
        {
            case "multi_manager":
                foreach (var (k, v) in _bsp.Entities[node.Entity].Keys)
                {
                    if (k == "classname" || k == "targetname" || k == "target"
                        || k == "origin" || k == "angles" || k == "model" || k == "spawnflags")
                        continue;
                    if (v.Length == 0)
                        continue;
                    var delay = float.TryParse(v, out var d) ? d : 0f;
                    Schedule(k, delay, depth + 1);
                }
                break;

            case "trigger_relay":
                if (node.Target.Length > 0)
                    Schedule(node.Target, 0f, depth + 1);
                break;

            case "func_door":
            case "func_door_rotating":
                if (Toggle(node, "door"))
                    break;
                _log($"    door {node.TargetName} has no mesh");
                break;

            case "func_button":
                Toggle(node, "button");
                break;

            case "ambient_generic":
                _log($"    sound {node.TargetName} would play (no audio asset yet)");
                break;

            case "scripted_sequence":
            {
                var e = _bsp.Entities[node.Entity];
                var entry = e.Keys.TryGetValue("m_iszEntry", out var en) ? en : "";
                var idle = e.Keys.TryGetValue("m_iszIdle", out var id) ? id : "";
                var move = e.Keys.TryGetValue("m_iszCustomMove", out var mv) ? mv : "";
                var target = e.Keys.TryGetValue("m_iszTarget", out var tg) ? tg : "";
                var radius = e.Keys.TryGetValue("m_flRadius", out var rv) && float.TryParse(rv, out var r)
                    ? r * 0.0254f : 4f;
                var origin = e.Origin is { } o ? MapBuilder.ToUnityPoint(o) : Vector3.zero;
                var npc = HlNpcSpawner.FindByName(target) ?? HlNpcSpawner.FindNearest(origin, radius);
                if (npc is null)
                {
                    _log($"    sequence {node.TargetName}: no NPC (target '{target}', radius {radius:F2})");
                    break;
                }
                // a marker with no origin means "play here"
                if (e.Origin is null)
                    origin = npc.Transform.position;
                if (npc.Brain is null)
                {
                    _log($"    sequence {node.TargetName}: NPC {npc.Classname} has no brain");
                    break;
                }
                npc.Brain.StartScript(entry, idle, move, origin, _log);
                break;
            }

            default:
                foreach (var t in node.Targets)
                    Schedule(t, 0f, depth + 1);
                break;
        }
    }
}
