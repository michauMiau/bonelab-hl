using System.Text;

namespace HL1MapLoader.Bsp;

public sealed class IoNode
{
    public int Entity;
    public string Classname = "";
    public string TargetName = "";
    public string Target = "";
    public List<string> Targets { get; } = new();
    public List<string> Keys { get; } = new();
}

public sealed class IoGraph
{
    public List<IoNode> Nodes { get; } = new();
    public Dictionary<string, IoNode> ByName { get; } = new();
    public List<(IoNode from, string to)> Edges { get; } = new();
    public List<string> Dangling { get; } = new();
    public int NamedCount;

    public string Report()
    {
        var sb = new StringBuilder();
        sb.Append("io graph: ").Append(NamedCount).Append(" named, ")
          .Append(Edges.Count).Append(" edges, ").Append(Dangling.Count).Append(" dangling");
        return sb.ToString();
    }
}

public static class IoGraphBuilder
{
    static readonly HashSet<string> MetaKeys = new()
    {
        "classname", "targetname", "target", "origin", "angles", "model", "spawnflags",
    };

    public static IoGraph Build(BspFile bsp)
    {
        var g = new IoGraph();
        for (var i = 0; i < bsp.Entities.Count; i++)
        {
            var e = bsp.Entities[i];
            var cn = e.Keys.TryGetValue("classname", out var c) ? c : "";
            var name = e.Keys.TryGetValue("targetname", out var n) ? n : "";
            var node = new IoNode { Entity = i, Classname = cn, TargetName = name };
            if (name.Length > 0)
            {
                g.ByName[name] = node;
                g.NamedCount++;
            }
            if (e.Keys.TryGetValue("target", out var t) && t.Length > 0)
            {
                node.Target = t;
                node.Targets.Add(t);
            }
            if (cn == "multi_manager")
            {
                foreach (var (k, v) in e.Keys)
                {
                    if (MetaKeys.Contains(k) || v.Length == 0)
                        continue;
                    node.Targets.Add(k);
                    node.Keys.Add(k);
                }
            }
            else
            {
                foreach (var (k, v) in e.Keys)
                {
                    if (k.StartsWith("target", StringComparison.Ordinal) && k.Length > 6 && k != "targetname" && v.Length > 0)
                    {
                        node.Targets.Add(v);
                        node.Keys.Add(k);
                    }
                }
            }
            g.Nodes.Add(node);
        }
        foreach (var node in g.Nodes)
            foreach (var t in node.Targets)
            {
                g.Edges.Add((node, t));
                if (!g.ByName.ContainsKey(t))
                    g.Dangling.Add(t);
            }
        return g;
    }
}
