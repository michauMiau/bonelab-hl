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
    int _fired;

    public Dispatcher(BspFile bsp, IoGraph graph, System.Action<string> log)
    {
        _bsp = bsp;
        _graph = graph;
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
                _log($"    door {node.TargetName} would slide (needs its own mesh)");
                break;

            case "func_button":
                _log($"    button {node.TargetName} would press (needs its own mesh)");
                break;

            case "ambient_generic":
                _log($"    sound {node.TargetName} would play (no audio asset yet)");
                break;

            case "scripted_sequence":
                _log($"    sequence {node.TargetName} would run (needs rigged characters)");
                break;

            default:
                foreach (var t in node.Targets)
                    Schedule(t, 0f, depth + 1);
                break;
        }
    }
}
