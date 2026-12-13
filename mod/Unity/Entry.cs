using System.Diagnostics;
using System.IO;
using BoneLib;
using HL1MapLoader.Bsp;
using HL1MapLoader.HlModel;
using HL1MapLoader.Unity;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(HL1MapLoader.Entry), "HL1 Map Loader", "0.0.1", "garfi-kod", null)]
[assembly: MelonGame("Stress Level Zero", "BONELAB")]

namespace HL1MapLoader;

public class Entry : MelonMod
{
    public const string Version = "0.0.3";
    GameObject _map;
    BspFile _bsp;
    bool _placed;
    string _mapDir;
    string _modelDir;
    List<TriggerVolume> _triggers = new();
    readonly System.Collections.Generic.HashSet<GameObject> _hideDone = new();
    Dispatcher _dispatcher;
    IoGraph _graph;
    Dictionary<string, List<MovingEntity>> _moving;
    Bounds _bounds;
    bool _reported;
    bool _debugCamDone;
    string _mapScene;
    Config _config;
    string _wadDir;
    Dictionary<string, HL1MapLoader.Bsp.Miptex> _wadTextures;

    public override void OnInitializeMelon()
    {
        LoggerInstance.Msg("HL1 Map Loader ready (v" + Version + ")");
    }

    public void UnloadMap()
    {
        if (_map != null)
        {
            UnityEngine.Object.Destroy(_map);
            LoggerInstance.Msg("HL1 map unloaded");
        }
        _map = null;
        _placed = false;
        _reported = false;
        _triggers.Clear();
        HlSpawner.Unload();
        HlNpcSpawner.Unload();
        _dispatcher = null;
        _graph = null;
        _moving = null;
        _mapScene = null;
    }

    public override void OnSceneWasUnloaded(int buildIndex, string sceneName)
    {
        if (_map == null || _mapScene != sceneName)
            return;
        _map = null;
        _placed = false;
        _triggers.Clear();
        HlSpawner.Unload();
        HlNpcSpawner.Unload();
        _dispatcher = null;
        _graph = null;
        _moving = null;
        _mapScene = null;
        LoggerInstance.Msg($"HL1 map went down with scene {sceneName}");
    }

    public override void OnSceneWasLoaded(int buildIndex, string sceneName)
    {
        LoggerInstance.Msg("scene " + sceneName);
        var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        var low = sceneName.ToLowerInvariant();
        if (low.Contains("bootstrap") || low.Contains("loading"))
            return;
        if (sceneName != activeScene)
            LoggerInstance.Msg($"ignoring {sceneName}, the active scene is {activeScene}");
        if (_map != null && _mapScene == activeScene)
            return;
        if (_map != null)
        {
            LoggerInstance.Msg($"active scene changed ({_mapScene} -> {activeScene}), rebuilding the map");
            UnityEngine.Object.Destroy(_map);
            _map = null;
        }
        var root = Path.Combine(MelonLoader.Utils.MelonEnvironment.GameRootDirectory, "UserData", "HL1MapLoader");
        var cfgPath = Path.Combine(MelonLoader.Utils.MelonEnvironment.GameRootDirectory, "UserData", "HL1MapLoader.cfg");
        if (!File.Exists(cfgPath))
            cfgPath = Path.Combine(root, "config.txt");
        _config ??= Config.Load(cfgPath, LoggerInstance.Msg);
        MapBuilder.UnitScale = _config.Scale;
        MapBuilder.DumpAtlas = _config.DumpAtlas;
        MapBuilder.AlphaCutoff = _config.AlphaCutoff;
        MapBuilder.LadderMode = _config.Ladder;
        MapBuilder.AlphaLog = LoggerInstance.Msg;
        Unity.BakedAtlas.DebugTextures = _config.DebugTextures;
        Unity.BakedAtlas.DebugRects = _config.DebugRects;
        Unity.BakedAtlas.Log = LoggerInstance.Msg;
        Unity.BakedAtlas.DebugRectDump = (page, x, y, w, h, name) =>
        {
            var dir = Path.Combine(root, "atlas");
            Directory.CreateDirectory(dir);
            var tex = new Texture2D(page.Size, page.Size, TextureFormat.RGBA32, false);
            tex.SetPixels32(ToColors(page.Pixels));
            tex.Apply();
            var safe = name.Replace('/', '_').Replace('\\', '_');
            File.WriteAllBytes(Path.Combine(dir, "rect_" + safe + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
        };
        MapBuilder.NoCull = _config.NoCull;
        MapBuilder.RenderLayer = _config.Layer;
        EntityPlacer.Enabled = _config.Teleport;
        MapBuilder.ApplySurfaces = _config.Surfaces;
        MapBuilder.FlipV = _config.FlipV;
        MapBuilder.FlipWinding = _config.FlipWinding;
        MapBuilder.FlipU = _config.FlipU;
        Bsp.MeshBuilder.ShowTriggers = _config.ShowTriggers;
        Unity.BakedAtlasBuilder.DebugMarkers = _config.DebugAtlas;
        BakedAtlasBuilder.Gain = _config.Gain;
        BakedAtlasBuilder.Gamma = _config.Gamma;
        MapBuilder.DumpDir = Path.Combine(root, "atlas");
        LoggerInstance.Msg($"cfg: dump_atlas {MapBuilder.DumpAtlas} debug_rects {_config.DebugRects} skybox {_config.Skybox} ladder {_config.Ladder} alpha_cutoff {_config.AlphaCutoff} gain {_config.Gain}");

        var valve = _config.GameDir.Length > 0 ? Combine(_config.GameDir, "valve") : root;
        if (_config.GameDir.Length == 0 || !Directory.Exists(valve))
            valve = root;
        if (_config.GameDir.Length > 0)
            LoggerInstance.Warning(Directory.Exists(valve)
                ? $"game_dir resolved to {valve}"
                : $"game_dir '{_config.GameDir}' has no valve directory, falling back to {_mapDir}");
        _wadDir = valve;
        _modelDir = _config.ModelsDir.Length > 0
            ? _config.ModelsDir
            : Directory.Exists(Path.Combine(valve, "models"))
                ? Path.Combine(valve, "models")
                : valve;
        _mapDir = Directory.Exists(Path.Combine(valve, "maps"))
            ? Path.Combine(valve, "maps")
            : valve;
        LoggerInstance.Msg($"layout: maps in {_mapDir}, wads in {_wadDir}, models in {_modelDir}");
        if (!Directory.Exists(_mapDir))
            LoggerInstance.Warning("maps directory does not exist, set game_dir or create it");
        LoadWads();

        if (!Directory.Exists(_mapDir))
            return;
        LevelMenu.Build(_mapDir, LoadMap, LoggerInstance.Msg, UnloadMap, () => { if (_lastMap != null) LoadMap(_lastMap); });
        HlAvatar.UseSkinning = _config.HlSkin;
        HlAvatar.FlipV = _config.HlFlipV;
        HlAvatar.Body = _config.HlBodyValue;
        HlAvatar.Skin = _config.HlSkinValue;
        HlAvatar.HitboxesEnabled = _config.HlHitboxes;
        HlSpawner.Init(_modelDir, LoggerInstance.Msg);
        HlSpawner.OnPlayerHurt = HurtPlayer;
        HlNpcSpawner.ViewDistance = _config.HlView;
        if (_config.HlNpcs)
        {
            HlNpcSpawner.Init(_modelDir, MapBuilder.FindShader(), LoggerInstance.Msg);
            HlNpcSpawner.OnPlayerHurt = HurtPlayer;
        }
        HlSpawner.BuildMenu(LoggerInstance.Msg);
        if (_config.AutoSpawn.Length > 0)
            HlSpawner.SpawnByName(_config.AutoSpawn, LoggerInstance.Msg);
        if (!_config.AutoLoad)
            return;
        var bsp = _config.LoadMap.Length > 0
            ? Path.Combine(_mapDir, _config.LoadMap + ".bsp")
            : Directory.GetFiles(_mapDir, "*.bsp").OrderBy(x => x).FirstOrDefault();
        if (bsp is null || !File.Exists(bsp))
        {
            LoggerInstance.Warning("no map to load in " + _mapDir);
            return;
        }
        try
        {
            LoadMap(bsp);
        }
        catch (System.Exception e)
        {
            LoggerInstance.Error("HL1 map load failed: " + e);
        }
    }

    int _surfaceProbe;
    int _reportTick;
    int _tickErrors;
    int _housekeep;
    string _lastMap;
    bool _rebuilding;

    void HurtPlayer(float dmg, Vector3 point)
    {
        LoggerInstance.Msg($"HL1 monster hit the player for {dmg} at {point}");
        try
        {
            var rm = Player.RigManager;
            if (rm is null)
            {
                LoggerInstance.Warning("player damage: no RigManager");
                return;
            }
            var t = rm.GetType();
            const System.Reflection.BindingFlags bf =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic;
            object health = null;
            foreach (var name in new[] { "health", "Health", "playerHealth", "player_Health", "_health" })
            {
                var f = t.GetField(name, bf);
                if (f is not null)
                {
                    health = f.GetValue(rm);
                    if (health is not null)
                        break;
                }
                var p = t.GetProperty(name, bf);
                if (p is not null)
                {
                    health = p.GetValue(rm);
                    if (health is not null)
                        break;
                }
            }
            if (health is null)
            {
                var names = new System.Collections.Generic.List<string>();
                foreach (var f in t.GetFields(bf))
                    names.Add(f.Name);
                LoggerInstance.Warning("player damage: no health member on RigManager (fields: "
                    + string.Join(",", names.ToArray()) + ")");

                return;
            }
            var take = health.GetType().GetMethod("TAKEDAMAGE", bf, null, new[] { typeof(float) }, null)
                     ?? health.GetType().GetMethod("TakeDamage", bf, null, new[] { typeof(float) }, null);
            if (take is null)
            {
                LoggerInstance.Warning("player damage: no TAKEDAMAGE on " + health.GetType().Name);
                return;
            }
            take.Invoke(health, new object[] { dmg });
        }
        catch (System.Exception e)
        {
            LoggerInstance.Warning("player damage hook: " + e);
        }
    }

    public override void OnLateUpdate()
    {
        if (_config is null)
            return;
        try
        {
            OnLateUpdateSafe();
        }
        catch (System.Exception e)
        {
            _tickErrors++;
            if (_tickErrors <= 3)
                LoggerInstance.Warning("tick: " + e.ToString());
        }
    }

    void OnLateUpdateSafe()
    {
        if (_map != null && _surfaceProbe < 1200)
        {
            _surfaceProbe += 1;
            if (_surfaceProbe == 900)
                Unity.SurfaceMapper.LogAvailable(LoggerInstance.Msg);
        }
        if (_map == null && _config != null && _config.AutoLoad && _lastMap != null && !_rebuilding)
        {
            _rebuilding = true;
            LoggerInstance.Msg("map is gone, rebuilding");
            try
            {
                LoadMap(_lastMap);
            }
            catch (System.Exception e)
            {
                LoggerInstance.Warning("rebuild failed: " + e);
            }
            _rebuilding = false;
        }
        _housekeep++;
        // the periodic re-assert is off: it kept deleting UI, dev tools and
        // anything that spawned after the first pass
        if (_config.HideHub && _map is not null && _housekeep == 300)
            HideHub();

        if (_map is null || _placed || _bsp is null)
            return;
        _placed = true;
        EntityPlacer.Apply(_bsp, LoggerInstance.Msg);
        _triggers = TriggerBuilder.Build(_bsp, LoggerInstance.Msg);
        _graph = Bsp.IoGraphBuilder.Build(_bsp);
        HlNpcSpawner.Graph = Bsp.NodeGraph.Build(_bsp, 256f, LoggerInstance.Msg);
        _dispatcher = new Dispatcher(_bsp, _graph, _moving, LoggerInstance.Msg);
        if (_config.HlNpcs)
            HlNpcSpawner.SpawnFromBsp(_bsp);

        var debugPath = Path.Combine(_mapDir, "..", "debug_fire");
        if (File.Exists(debugPath))
        {
            var spec = File.ReadAllText(debugPath).Trim();
            var byClass = _graph.Nodes.Find(x => x.Classname == spec);
            if (byClass is not null)
            {
                LoggerInstance.Msg("debug_fire: firing class " + spec);
                _dispatcher.Fire(byClass, "debug");
            }
            else
            {
                var sources = _graph.Nodes.Where(x => x.Targets.Contains(spec)).ToList();
                if (sources.Count == 0)
                    LoggerInstance.Warning("debug_fire: nothing matches " + spec);
                else
                    foreach (var src in sources)
                        _dispatcher.Fire(src, "debug->" + spec);
            }
        }
    }

    public override void OnUpdate()
    {
        _dispatcher?.Run();
        HlSpawner.Update(UnityEngine.Time.deltaTime);
        HlNpcSpawner.Update(UnityEngine.Time.deltaTime);
        if (_map == null)
            return;
        AnimateMoving();
        if (_config.Teleport)
            EntityPlacer.TryApplySpawn(LoggerInstance.Msg);
        if (_config.OffsetY != 0f && _map != null)
            _map.transform.position += Vector3.up * _config.OffsetY;
        if (_config.DebugCamera && !_debugCamDone)
        {
            _debugCamDone = true;
            CreateDebugCamera();
        }
        _reportTick += 1;
        if (_reportTick % 30 == 0)
            ReportRenderState();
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
            if (t.Classname == "trigger_changelevel")
                LoggerInstance.Msg($"trigger_changelevel -> {t.Map} (level change is off, staying in {System.IO.Path.GetFileName(_lastMap)})");
        }
    }

    static string Combine(string a, string b)
    {
        foreach (var cand in Candidates(a))
        {
            var direct = Path.Combine(cand, b);
            if (Directory.Exists(direct))
                return direct;
            if (LooksLikeValve(cand))
                return cand;
        }
        return Path.Combine(a, b);
    }

    static bool LooksLikeValve(string dir)
    {
        if (!Directory.Exists(dir))
            return false;
        return Directory.Exists(Path.Combine(dir, "maps")) || Directory.GetFiles(dir, "*.wad").Length > 0;
    }

    static IEnumerable<string> Candidates(string path)
    {
        yield return path;
        yield return path.Replace('/', '\\');
        if (path.StartsWith("/", System.StringComparison.Ordinal))
        {
            var body = path.Substring(1).Replace('/', '\\');
            foreach (var drive in new[] { "Z:", "F:", "D:", "E:", "G:", "C:" })
                yield return drive + "\\" + body;
        }
    }

    void ReportRenderState()
    {
        if (_reported || _map is null)
            return;
        _reported = true;
        var cam = Camera.main;
        var renderers = _map.GetComponentsInChildren<Renderer>(true);
        var enabled = 0;
        var visible = 0;
        foreach (var r in renderers)
        {
            if (r.enabled) enabled++;
            if (r.isVisible) visible++;
        }
        var c = cam is null ? Vector3.zero : cam.transform.position;
        var camScene = "none";
        var camMask = -1;
        var camCount = UnityEngine.Camera.allCamerasCount;
        foreach (var cam2 in UnityEngine.Camera.allCameras)
        {
            camScene = cam2.scene.name;
            camMask = cam2.cullingMask;
            break;
        }
        for (var i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
        {
            var sc = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
            LoggerInstance.Msg($"scene[{i}] name='{sc.name}' path='{sc.path}' loaded={sc.isLoaded} roots={sc.rootCount}");
        }
        foreach (var cam2 in UnityEngine.Camera.allCameras)
            LoggerInstance.Msg(
                $"camera '{cam2.name}' scene '{cam2.scene.name}' handle {cam2.scene.handle} " +
                $"mask {cam2.cullingMask} pos {cam2.transform.position}");
        var first = renderers.Length > 0 ? renderers[0] : null;
        var mf = first?.GetComponent<MeshFilter>();
        var mb = mf != null ? mf.sharedMesh.bounds : default;
        LoggerInstance.Msg(
            $"render state: {renderers.Length} renderers ({enabled} enabled, {visible} visible), " +
            $"map active {_map.activeInHierarchy} scene '{_map.scene.name}' layer {(_map.layer)}, " +
            $"first mesh bounds {mb.center} size {mb.size}");
        foreach (var r in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
        {
            var rr = r.GetComponentInChildren<Renderer>();
            if (rr == null)
                continue;
            LoggerInstance.Msg($"  hub object '{r.name}' layer {rr.gameObject.layer} visible {rr.isVisible} scene {r.scene.name}");
            break;
        }
    }

    UnityEngine.SceneManagement.Scene PickContentScene(UnityEngine.SceneManagement.Scene current)
    {
        var best = current;
        var bestRoots = -1;
        for (var i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
        {
            var sc = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
            if (!sc.isLoaded || sc.path.Length == 0)
                continue;
            if (sc.name.ToLowerInvariant().Contains("loading"))
                continue;
            if (sc.rootCount > bestRoots) { bestRoots = sc.rootCount; best = sc; }
        }
        return best;
    }

    void AttachToContentScene()
    {
        var best = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var bestRoots = -1;
        for (var i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
        {
            var sc = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
            if (!sc.isLoaded || sc.path.Length == 0)
                continue;
            if (sc.name.ToLowerInvariant().Contains("loading"))
                continue;
            if (sc.rootCount > bestRoots) { bestRoots = sc.rootCount; best = sc; }
        }
        var roots = best.GetRootGameObjects();
        LoggerInstance.Msg($"map scene '{_map.scene.name}', content scene '{best.name}' (roots {roots.Length})");
        if (best.name == _map.scene.name || roots.Length == 0)
            return;
        _map.transform.SetParent(roots[0].transform, false);
        LoggerInstance.Msg($"attached the map under '{roots[0].name}' in scene '{best.name}'");
    }

    void CreateDebugCamera()
    {
        var go = new GameObject("HL1DebugCamera");
        go.transform.SetParent(_map.transform, false);
        var cam = go.AddComponent<Camera>();
        cam.cullingMask = -1;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 1f);
        cam.fieldOfView = 90f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 1000f;
        cam.depth = -1;
        var rb = _map.GetComponentInChildren<Renderer>().bounds;
        var top = rb.center + Vector3.up * 150f;
        go.transform.position = top;
        go.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        cam.orthographic = true;
        cam.orthographicSize = Mathf.Max(rb.size.x, rb.size.z) * 0.62f;
        cam.farClipPlane = 1000f;
        cam.depth = 100;
        LoggerInstance.Msg($"top-down camera at {top}, ortho {cam.orthographicSize}, map {rb.center} size {rb.size}");
    }

    static bool IsUi(Transform t)
    {
        for (var n = t; n != null; n = n.parent)
        {
            var name = n.name.ToLowerInvariant();
            if (name.StartsWith("//-----ui") || name.Contains("quickmenu") || name.Contains("quick_menu") ||
                name.Contains("devtool") || name.Contains("dev_tool") || name.Contains("canvas"))
                return true;
        }
        return false;
    }

    static bool IsEnv(GameObject root) => root.name.StartsWith("//-----ENVIRONMENT", System.StringComparison.Ordinal);

    static void HideHubDecals(System.Action<string> log)
    {
        foreach (var sc in EnumerateScenes())
        {
            if (!sc.isLoaded)
                continue;
            foreach (var root in sc.GetRootGameObjects())
            {
                if (!root.name.Contains("Decal"))
                    continue;
                var rends = root.GetComponentsInChildren<Renderer>(true);
                foreach (var r in rends)
                {
                    log($"decal: {sc.name}/{root.name}/{r.name} enabled={r.enabled}");
                    r.enabled = false;
                }
                foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    log($"decal component: {mb.GetType().FullName}");
                }
            }
        }
    }

    bool IsOurs(Transform t)
    {
        if (t is null)
            return false;
        if (IsUi(t))
            return true;
        if (_map != null && (t == _map.transform || t.IsChildOf(_map.transform)))
            return true;
        var hl = HlSpawner.Root;
        if (hl != null && (t == hl || t.IsChildOf(hl)))
            return true;
        var npcRoot = HlNpcSpawner.Root;
        if (npcRoot != null && (t == npcRoot || t.IsChildOf(npcRoot)))
            return true;
        var rig = Player.RigManager;
        if (rig != null && (t == rig.transform || t.IsChildOf(rig.transform)))
            return true;
        return false;
    }

    static System.Collections.Generic.IEnumerable<UnityEngine.SceneManagement.Scene> EnumerateScenes()
    {
        for (var i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            yield return UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
    }

    void HideHub()
    {
        if (!_config.HideHub)
            return;
        var hidden = 0;
        for (var i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
        {
            var sc = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
            if (!sc.isLoaded)
                continue;
            foreach (var root in sc.GetRootGameObjects())
            {
                if (!_hideDone.Add(root))
                    continue;
                var all = root.GetComponentsInChildren<Renderer>(true);
                var hiddenHere = 0;
                foreach (var r in all)
                {
                    if (IsOurs(r.transform) || !IsEnv(root))
                        continue;
                    if (!r.enabled)
                        continue;
                    r.enabled = false;
                    hidden++;
                    hiddenHere++;
                }
                LoggerInstance.Msg($"root names: {sc.name}/{root.name} renderers={all.Length} hidden={hiddenHere}");
                foreach (var c in root.GetComponentsInChildren<Collider>(true))
                {
                    if (IsOurs(c.transform) || !IsEnv(root))
                        continue;
                    if (!c.enabled)
                        continue;
                    c.enabled = false;
                    hidden++;
                }
            }
        }
        HideHubDecals(LoggerInstance.Msg);
        LoggerInstance.Msg($"hide_hub: {hidden} renderers disabled across {UnityEngine.SceneManagement.SceneManager.sceneCount} scenes");
        foreach (var sc in EnumerateScenes())
        {
            if (!sc.isLoaded)
                continue;
            foreach (var root in sc.GetRootGameObjects())
            {
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    var sz = r.bounds.size;
                    if (sz.x < 8f && sz.z < 8f)
                        continue;
                    if (sz.y > 2f)
                        continue;
                    LoggerInstance.Msg($"floor candidate: {sc.name}/{root.name} {r.name} size {sz} center {r.bounds.center}");
                }
            }
        }
        foreach (var sc in EnumerateScenes())
        {
            if (!sc.isLoaded)
                continue;
            foreach (var root in sc.GetRootGameObjects())
            {
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy)
                        continue;
                    if (IsOurs(r.transform))
                        continue;
                    LoggerInstance.Msg($"hide_hub: still visible {sc.name}/{root.name} {r.name} size {r.bounds.size}");
                }
            }
        }

        LoggerInstance.Msg($"hide_hub: fog was {UnityEngine.RenderSettings.fog}");
        UnityEngine.RenderSettings.fog = false;

        var audio = 0;
        for (var si = 0; si < UnityEngine.SceneManagement.SceneManager.sceneCount; si++)
        {
            var sc = UnityEngine.SceneManagement.SceneManager.GetSceneAt(si);
            if (!sc.isLoaded)
                continue;
            foreach (var root in sc.GetRootGameObjects())
            {
                if (root.name.StartsWith("//-----", System.StringComparison.Ordinal))
                    LoggerInstance.Msg($"hide_hub: group {sc.name}/{root.name}");
                foreach (var a in root.GetComponentsInChildren<AudioSource>(true))
                {
                    if (!a.isPlaying)
                        continue;
                    LoggerInstance.Msg($"hide_hub: audio {sc.name}/{root.name} clip={a.clip?.name ?? "?"} loop={a.loop}");
                    if (a.loop)
                    {
                        a.Stop();
                        a.mute = true;
                        audio++;
                    }
                }
            }
        }
        LoggerInstance.Msg($"hide_hub: {audio} looping sources muted");
    }

    void ApplySkybox(BspFile bsp, System.Action<string> log)
    {
        var mode = _config.Skybox;
        if (string.IsNullOrEmpty(mode) || mode == "off")
            return;
        try
        {
            if (mode == "hl1")
            {
                Miptex sky = null;
                foreach (var m in bsp.Miptexes)
                {
                    var r = bsp.Resolve(m);
                    if (r is not null && r.Name.Equals("sky", System.StringComparison.OrdinalIgnoreCase)) { sky = r; break; }
                }
                if (sky is null) { log("skybox: the map declares no SKY texture"); return; }
                var size = 64;
                var rgb = sky.ToRgb24();
                var cube = new Cubemap(size, TextureFormat.RGBA32, false);
                var px = new Color[size * size];
                for (var f = 0; f < 6; f++)
                {
                    for (var y = 0; y < size; y++)
                        for (var x = 0; x < size; x++)
                        {
                            var i = ((y % sky.Height) * sky.Width + (x % sky.Width)) * 3;
                            px[y * size + x] = new Color(rgb[i] / 255f, rgb[i + 1] / 255f, rgb[i + 2] / 255f, 1f);
                        }
                    cube.SetPixels(px, (CubemapFace)f);
                }
                cube.Apply();
                var sh = FindLoadedShader("SLZ/Skybox/SLZ Cubemap") ?? FindLoadedShader("Skybox/Cubemap");
                if (sh is null) { log("skybox: no cubemap shader"); return; }
                var mat = new Material(sh);
                if (mat.HasProperty("_Cubemap")) mat.SetTexture("_Cubemap", cube);
                mat.SetColor("_Tint", Color.white);
                mat.SetFloat("_Exposure", 1f);
                RenderSettings.skybox = mat;
                log($"skybox: HL1 SKY {sky.Width}x{sky.Height} tiled onto a {size}px cubemap, shader {sh.name}");
            }
            else
            {
                var sh = FindLoadedShader("SLZ/SkyGradient") ?? FindLoadedShader("Skybox/Gradient");
                if (sh is null) { log("skybox: no gradient shader"); return; }
                RenderSettings.skybox = new Material(sh);
                log($"skybox: gradient, shader {sh.name}");
            }
        }
        catch (System.Exception e) { log("skybox failed: " + e.Message); }
    }

    static Shader FindLoadedShader(string name)
    {
        foreach (var s in UnityEngine.Resources.FindObjectsOfTypeAll<Shader>())
            if (s.name == name) return s;
        return null;
    }

    static Color32[] ToColors(byte[] px)
    {
        var c = new Color32[px.Length / 4];
        for (var i = 0; i < c.Length; i++)
            c[i] = new Color32(px[i * 4], px[i * 4 + 1], px[i * 4 + 2], px[i * 4 + 3]);
        return c;
    }

    void LoadWads()
    {
        var merged = new Dictionary<string, HL1MapLoader.Bsp.Miptex>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(_wadDir))
        {
            LoggerInstance.Msg("no wad directory, embedded textures only");
            _wadTextures = merged;
            return;
        }
        foreach (var path in Directory.GetFiles(_wadDir, "*.wad"))
        {
            try
            {
                var wad = HL1MapLoader.Bsp.Wad3.LoadPath(path);
                foreach (var kv in wad.Textures)
                    merged[kv.Key] = kv.Value;
                LoggerInstance.Msg($"wad {Path.GetFileName(path)}: {wad.Textures.Count} textures");
            }
            catch (System.Exception e)
            {
                LoggerInstance.Warning("wad " + Path.GetFileName(path) + " skipped: " + e.Message);
            }
        }
        _wadTextures = merged;
        LoggerInstance.Msg($"wads: {merged.Count} textures available by name");
    }

    void AnimateMoving()
    {
        if (_moving is null)
            return;
        var seen = new HashSet<MovingEntity>();
        foreach (var list in _moving.Values)
        {
            foreach (var me in list)
            {
                if (!seen.Add(me) || me.Speed <= 0f)
                    continue;
                var target = me.Open ? 1f : 0f;
                if (Mathf.Abs(me.T - target) < 1e-4f)
                    continue;
                me.T = Mathf.MoveTowards(me.T, target, me.Speed * Time.deltaTime / Mathf.Max(me.Travel, 1e-3f));
                if (me.Rotates)
                    me.Go.transform.localRotation = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(0f, me.Rotation, 0f), me.T);
                else
                    me.Go.transform.localPosition = me.MoveDir * (me.Travel * me.T);
            }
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
        foreach (var leftover in UnityEngine.Object.FindObjectsOfType<GameObject>())
        {
            if (leftover.name != "HL1Map" && leftover.name != "HL1Map(Clone)")
                continue;
            LoggerInstance.Msg("removing leftover map object " + leftover.name + " in " + leftover.scene.name);
            UnityEngine.Object.Destroy(leftover);
        }
        if (_map is not null)
        {
            UnityEngine.Object.Destroy(_map);
            _map = null;
        }
        _placed = false;
        _triggers.Clear();
        HlSpawner.Unload();
        HlNpcSpawner.Unload();
        _dispatcher = null;
        _graph = null;
        _moving = null;
        Unity.BakedAtlasBuilder.UnresolvedTexture = 0;

        var sw = Stopwatch.StartNew();
        _lastMap = path;
        LoggerInstance.Msg("loading HL1 map " + path);
        var bsp = BspFile.Load(path);
        bsp.WadTextures = _wadTextures ?? new Dictionary<string, HL1MapLoader.Bsp.Miptex>(StringComparer.OrdinalIgnoreCase);
        bsp.Parse();
        _bsp = bsp;
        LoggerInstance.Msg($"miptex lump: {bsp.Miptexes.Count} declared {bsp.DeclaredMiptexCount}, external {bsp.ExternalMiptexCount}, placeholders {bsp.PlaceholderMiptexCount}");
        var meshes = Bsp.MeshBuilder.BuildAll(bsp);
        var moving = MovingEntityBuilder.Collect(bsp);
        var statics = meshes.Where(m => !moving.Contains(m.ModelIndex)).ToList();
        var atlas = Unity.BakedAtlasBuilder.Build(bsp, statics, _config.PageSize);
        _map = Unity.MapBuilder.Build(bsp, statics, atlas, null, LoggerInstance.Msg);
        ApplySkybox(bsp, LoggerInstance.Msg);
        _mapScene = _map.scene.name;
        AttachToContentScene();
        _moving = MovingEntityBuilder.Build(bsp, meshes, moving, _map.transform, LoggerInstance.Msg);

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
        LoggerInstance.Msg("mesh stats: " + Bsp.MeshBuilder.Stats());
        LoggerInstance.Msg(Bsp.MeshBuilder.Skipped());
        LoggerInstance.Msg($"bake: {Unity.BakedAtlasBuilder.UnresolvedTexture} faces had no texture, " +
            $"{_config.PageSize}px pages, {atlas.PixelCount * 4L / (1024 * 1024)} MB of texture memory");
        LoggerInstance.Msg(
            $"scale {_config.Scale:0.0000} m/unit, HL1 player 72 units = {72 * _config.Scale:0.00} m, " +
            $"map bounds {bounds.size}");
        HideHub();
        _bounds = bounds;
        LoggerInstance.Msg(
            $"loaded {bsp.Faces.Count} faces, {statics.Count} static + {meshes.Count - statics.Count} moving, {meshes.Count} meshes, {tris} triangles, {verts} vertices, " +
            $"{atlas.Pages.Count} atlas pages, {atlas.PixelCount} px, bounds {bounds.size}, {sw.ElapsedMilliseconds} ms");
    }
}
