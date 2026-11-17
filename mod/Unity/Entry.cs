using System.Diagnostics;
using System.IO;
using HL1MapLoader.Bsp;
using HL1MapLoader.Unity;
using BoneLib;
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

    public override void OnInitializeMelon()
    {
        LoggerInstance.Msg("HL1 Map Loader ready");
    }

    public override void OnSceneWasLoaded(int buildIndex, string sceneName)
    {
        if (_map != null)
            return;
        var dir = Path.Combine(MelonLoader.Utils.MelonEnvironment.GameRootDirectory, "UserData", "HL1MapLoader", "maps");
        if (!Directory.Exists(dir))
            return;
        var bsp = Directory.GetFiles(dir, "*.bsp").OrderBy(x => x).FirstOrDefault();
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

    void LoadMap(string path)
    {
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
            var t = _map.transform.GetChild(i);
            var mf = t.GetComponent<MeshFilter>();
            if (mf?.sharedMesh is null) continue;
            tris += mf.sharedMesh.triangles.Length / 3;
            verts += mf.sharedMesh.vertexCount;
            var b = mf.sharedMesh.bounds;
            if (first) { bounds = b; first = false; }
            else { bounds.Encapsulate(b); }
        }
        LoggerInstance.Msg(
            $"loaded {bsp.Faces.Count} faces, {meshes.Count} meshes, {tris} triangles, {verts} vertices, " +
            $"{atlas.Pages.Count} atlas pages, {atlas.PixelCount} px, bounds {bounds.size}, {sw.ElapsedMilliseconds} ms");
    }

    public override void OnLateUpdate()
    {
        if (_map is null || _placed || _bsp is null)
            return;
        _placed = true;
        EntityPlacer.Apply(_bsp, LoggerInstance.Msg);
    }
}
