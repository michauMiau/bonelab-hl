using System.Diagnostics;
using System.IO;
using BoneLib;
using HL1MapLoader.Bsp;
using HL1MapLoader.Unity;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(HL1MapLoader.Entry), "HL1 Map Loader", "0.0.1", "garfi-kod", null)]
[assembly: MelonGame("Stress Level Zero", "BONELAB")]

namespace HL1MapLoader;

public class Entry : MelonMod
{
    GameObject _map;
    BspFile _bsp;
    bool _placed;
    string _mapDir;
    List<TriggerVolume> _triggers = new();
    Dispatcher _dispatcher;
    IoGraph _graph;

    public override void OnInitializeMelon()
    {
        LoggerInstance.Msg("HL1 Map Loader ready");
    }

    public override void OnSceneWasLoaded(int buildIndex, string sceneName)
    {
        if (_map != null)
            return;
        _mapDir = Path.Combine(MelonLoader.Utils.MelonEnvironment.GameRootDirectory, "UserData", "HL1MapLoader", "maps");
        if (!Directory.Exists(_mapDir))
            return;
        var bsp = Directory.GetFiles(_mapDir, "*.bsp").OrderBy(x => x).FirstOrDefault();
        if (bsp is null)
            return;
        try
        {
            LoadMap(bsp);
        }
        catch (System.Exception e)
        {
            LoggerInstance.Error("HL1 map load failed: " + e);
        }
    }

    public override void OnLateUpdate()
    {
        if (_map is null || _placed || _bsp is null)
            return;
        _placed = true;
        EntityPlacer.Apply(_bsp, LoggerInstance.Msg);
        _triggers = TriggerBuilder.Build(_bsp, LoggerInstance.Msg);
        _graph = Bsp.IoGraphBuilder.Build(_bsp);
        _dispatcher = new Dispatcher(_bsp, _graph, LoggerInstance.Msg);

        var debugPath = Path.Combine(_mapDir, "..", "debug_fire");
        if (File.Exists(debugPath))
        {
            var cn = File.ReadAllText(debugPath).Trim();
            var node = _graph.Nodes.Find(x => x.Classname == cn);
            if (node is null)
                LoggerInstance.Warning("debug_fire: no entity of class " + cn);
            else
            {
                LoggerInstance.Msg("debug_fire: firing " + cn + "[" + node.TargetName + "]");
                _dispatcher.Fire(node, "debug");
            }
        }
    }

    public override void OnUpdate()
    {
        _dispatcher?.Run();
        if (_triggers.Count == 0)
            return;
        var head = Player.Head;
        if (head is null)
            return;
        var p = head.position;
        foreach (var t in _triggers)
        {
            if (t.Fired || !t.Bounds.Contains(p))
                continue;
            t.Fired = true;
            if (_graph is not null && t.EntityIndex >= 0 && t.EntityIndex < _graph.Nodes.Count)
                _dispatcher.Fire(_graph.Nodes[t.EntityIndex], $"trigger {t.Classname}[{t.Landmark}]");
            if (t.Classname == "trigger_changelevel" && t.Map.Length > 0)
                LoadNamedMap(t.Map);
        }
    }

    void LoadNamedMap(string name)
    {
        var path = Path.Combine(_mapDir, name + ".bsp");
        if (!File.Exists(path))
        {
            LoggerInstance.Warning("changelevel target " + name + " is not in " + _mapDir);
            return;
        }
        LoggerInstance.Msg("changelevel -> " + path);
        try
        {
            LoadMap(path);
        }
        catch (System.Exception e)
        {
            LoggerInstance.Error("changelevel failed: " + e);
        }
    }

    void LoadMap(string path)
    {
        if (_map is not null)
        {
            UnityEngine.Object.Destroy(_map);
            _map = null;
        }
        _placed = false;
        _triggers.Clear();
        _dispatcher = null;
        _graph = null;

        var sw = Stopwatch.StartNew();
        LoggerInstance.Msg("loading HL1 map " + path);
        var bsp = BspFile.Load(path);
        bsp.Parse();
        _bsp = bsp;
        var meshes = Bsp.MeshBuilder.BuildAll(bsp);
        var atlas = Unity.BakedAtlasBuilder.Build(bsp, meshes);
        _map = Unity.MapBuilder.Build(bsp, meshes, atlas, null);

        long tris = 0;
        long verts = 0;
        var bounds = new Bounds();
        var first = true;
        for (var i = 0; i < _map.transform.childCount; i++)
        {
            var mf = _map.transform.GetChild(i).GetComponent<MeshFilter>();
            if (mf?.sharedMesh is null) continue;
            tris += mf.sharedMesh.triangles.Length / 3;
            verts += mf.sharedMesh.vertexCount;
            if (first) { bounds = mf.sharedMesh.bounds; first = false; }
            else { bounds.Encapsulate(mf.sharedMesh.bounds); }
        }
        LoggerInstance.Msg(
            $"loaded {bsp.Faces.Count} faces, {meshes.Count} meshes, {tris} triangles, {verts} vertices, " +
            $"{atlas.Pages.Count} atlas pages, {atlas.PixelCount} px, bounds {bounds.size}, {sw.ElapsedMilliseconds} ms");
    }
}
