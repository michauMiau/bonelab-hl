using System;
using System.Collections.Generic;
using HL1MapLoader.Bsp;
using UnityEngine;

namespace HL1MapLoader.Bsp;

/// <summary>
/// Navigation graph built from the map's info_node entities, with the shortest
/// path from dlls/nodes.cpp (Dijkstra over m_pNodes/m_pLinkPool) ported as
/// FindPath. The baked .nod file is not required: links come from proximity.
/// </summary>
public sealed class NodeGraph
{
    public sealed class Node
    {
        public Vector3 Pos;
        public int Hint;
        public readonly List<int> Links = new();
        public float ClosestSoFar = -1f;
        public int Previous = -1;
    }

    public readonly List<Node> Nodes = new();
    public float LinkDistance = 96f;

    public static NodeGraph Build(BspFile bsp, float linkDistance, Action<string> log)
    {
        var g = new NodeGraph { LinkDistance = linkDistance };
        for (var i = 0; i < bsp.Entities.Count; i++)
        {
            var e = bsp.Entities[i];
            var cn = e.Keys.TryGetValue("classname", out var c) ? c : "";
            if (cn != "info_node")
                continue;
            if (e.Origin is not { } o)
                continue;
            var hint = e.Keys.TryGetValue("hint", out var hv) && int.TryParse(hv, out var h) ? h : 0;
            g.Nodes.Add(new Node { Pos = Unity.MapBuilder.ToUnityPoint(o), Hint = hint });
        }
        if (g.Nodes.Count == 0)
        {
            log?.Invoke("node graph: no info_node entities");
            return g;
        }
        var maxSq = linkDistance * linkDistance
                    * Unity.MapBuilder.UnitScale * Unity.MapBuilder.UnitScale;
        var links = 0;
        // Half-Life's baked graph has a bounded degree; keep the nearest few
        // reachable neighbours instead of every node inside the radius.
        const int maxDegree = 6;
        var candidates = new List<(int other, float sq)>();
        for (var i = 0; i < g.Nodes.Count; i++)
        {
            candidates.Clear();
            for (var j = 0; j < g.Nodes.Count; j++)
            {
                if (j == i)
                    continue;
                var d = g.Nodes[j].Pos - g.Nodes[i].Pos;
                var sq = d.sqrMagnitude;
                if (sq > maxSq)
                    continue;
                // drop links a wall would block
                if (Physics.Raycast(g.Nodes[i].Pos + Vector3.up * 0.5f, d.normalized,
                        d.magnitude, ~0, QueryTriggerInteraction.Ignore))
                    continue;
                candidates.Add((j, sq));
            }
            candidates.Sort((a, b) => a.sq.CompareTo(b.sq));
            for (var k = 0; k < candidates.Count && k < maxDegree; k++)
            {
                var other = candidates[k].other;
                if (g.Nodes[i].Links.Contains(other))
                    continue;
                g.Nodes[i].Links.Add(other);
                g.Nodes[other].Links.Add(i);
                links++;
            }
        }
        log?.Invoke($"node graph: {g.Nodes.Count} nodes, {links} links (max {linkDistance} HL units)");
        return g;
    }

    public bool Empty => Nodes.Count == 0;

    public int FindNearest(Vector3 pos)
    {
        var best = -1;
        var bestSq = float.MaxValue;
        for (var i = 0; i < Nodes.Count; i++)
        {
            var d = (Nodes[i].Pos - pos).sqrMagnitude;
            if (d < bestSq)
            {
                bestSq = d;
                best = i;
            }
        }
        return best;
    }

    /// <summary>
    /// Port of CGraph::FPathTraverse: Dijkstra over the node/link pool, then walk
    /// the m_iPreviousNode chain backwards. The source uses a heap priority queue;
    /// this uses a linear scan for the smallest unvisited node - the same
    /// algorithm, fine at HL1 graph sizes (c1a0 has 32 nodes).
    /// </summary>
    public List<Vector3> FindPath(Vector3 from, Vector3 to)
    {
        var start = FindNearest(from);
        var goal = FindNearest(to);
        if (start < 0 || goal < 0)
            return new List<Vector3>();
        if (start == goal)
            return new List<Vector3> { Nodes[goal].Pos };

        foreach (var n in Nodes)
        {
            n.ClosestSoFar = -1f;
            n.Previous = -1;
        }
        Nodes[start].ClosestSoFar = 0f;
        Nodes[start].Previous = start;

        var current = start;
        while (current >= 0 && current != goal)
        {
            var node = Nodes[current];
            foreach (var next in node.Links)
            {
                var w = (Nodes[next].Pos - node.Pos).magnitude;
                var d = node.ClosestSoFar + w;
                if (Nodes[next].ClosestSoFar < -0.5f || d < Nodes[next].ClosestSoFar - 0.001f)
                {
                    Nodes[next].ClosestSoFar = d;
                    Nodes[next].Previous = current;
                }
            }
            Nodes[current].ClosestSoFar = -1f; // visited
            var best = -1;
            var bestD = float.MaxValue;
            for (var i = 0; i < Nodes.Count; i++)
                if (Nodes[i].ClosestSoFar > -0.5f && Nodes[i].ClosestSoFar < bestD)
                {
                    bestD = Nodes[i].ClosestSoFar;
                    best = i;
                }
            current = best;
        }

        if (Nodes[goal].Previous < 0)
            return new List<Vector3>();
        var path = new List<Vector3>();
        for (var at = goal; at != start; at = Nodes[at].Previous)
            path.Add(Nodes[at].Pos);
        path.Add(Nodes[start].Pos);
        path.Reverse();
        return path;
    }
}
