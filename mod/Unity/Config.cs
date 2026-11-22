using System.IO;

namespace HL1MapLoader.Unity;

public sealed class Config
{
    public bool AutoLoad = true;
    public string LoadMap = "";
    public float Scale = 0.0254f;
    public bool Teleport = true;
    public bool VerboseRig = false;
    public string GameDir = "";
    public string ModelsDir = "";
    public string AutoSpawn = "";
    public bool HlSkin = true;
    public bool HlFlipV = false;
    public bool HlNpcs = true;
    public float HlView = 55f;
    public int HlBodyValue;
    public int HlSkinValue;
    public bool HlHitboxes = true;
    public bool HideHub = false;
    public float OffsetY = 0f;
    public int PageSize = 1024;
    public bool NoCull = false;
    public int Layer = -1;
    public bool DebugCamera;
    public bool Surfaces;
    public bool FlipV;
    public bool FlipWinding;
    public bool FlipU = true;
    public bool DebugAtlas;
    public bool ShowTriggers;
    public bool DumpAtlas = false;
    public string DebugTextures = "";
    public bool DebugRects = false;
    public float AlphaCutoff = 0.5f;
    public string Skybox = "off";
    public string Ladder = "controller";
    public float Gain = 1f;
    public float Gamma = 1f;

    public static Config Load(string path, System.Action<string> log)
    {
        var cfg = new Config();
        if (!File.Exists(path))
        {
            log("config: none at " + path + ", defaults in use");
            return cfg;
        }
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#' || line[0] == ';')
                continue;
            var eq = line.IndexOf('=');
            if (eq < 0)
                continue;
            var key = line.Substring(0, eq).Trim().ToLowerInvariant();
            var val = line.Substring(eq + 1).Trim();
            switch (key)
            {
                case "auto_load": cfg.AutoLoad = val != "0" && val.ToLowerInvariant() != "false"; break;
                case "load_map": cfg.LoadMap = val; break;
                case "scale": if (float.TryParse(val, out var s) && s > 0f) cfg.Scale = s; break;
                case "teleport": cfg.Teleport = val != "0" && val.ToLowerInvariant() != "false"; break;
                case "gamma": if (float.TryParse(val, out var gm) && gm >= 1f && gm <= 3f) cfg.Gamma = gm; break;
                case "gain": if (float.TryParse(val, out var g) && g > 0f && g <= 8f) cfg.Gain = g;
                    break;
                case "alpha_cutoff": cfg.AlphaCutoff = float.Parse(val, System.Globalization.CultureInfo.InvariantCulture); break;
                case "skybox": cfg.Skybox = val.Trim().ToLowerInvariant(); break;
                case "ladder": cfg.Ladder = val.Trim().ToLowerInvariant(); break;
                case "debug_rects": cfg.DebugRects = val == "1" || val.ToLowerInvariant() == "true"; break;
                case "debug_textures": cfg.DebugTextures = val; break;
                case "dump_atlas": cfg.DumpAtlas = val == "1" || val.ToLowerInvariant() == "true"; break;
                case "show_triggers": cfg.ShowTriggers = val == "1" || val.ToLowerInvariant() == "true"; break;
                case "debug_atlas": cfg.DebugAtlas = val == "1" || val.ToLowerInvariant() == "true"; break;
                case "flip_u": cfg.FlipU = val == "1" || val.ToLowerInvariant() == "true"; break;
                case "flip_winding": cfg.FlipWinding = val == "1" || val.ToLowerInvariant() == "true"; break;
                case "flip_v": cfg.FlipV = val == "1" || val.ToLowerInvariant() == "true"; break;
                case "surfaces": cfg.Surfaces = val == "1" || val.ToLowerInvariant() == "true"; break;
                case "debug_camera": cfg.DebugCamera = val == "1" || val.ToLowerInvariant() == "true"; break;
                case "layer": if (int.TryParse(val, out var ly) && ly >= 0 && ly <= 31) cfg.Layer = ly; break;
                case "no_cull": cfg.NoCull = val == "1" || val.ToLowerInvariant() == "true"; break;
                case "page_size": if (int.TryParse(val, out var ps) && ps >= 128 && ps <= 4096) cfg.PageSize = ps; break;
                case "offset_y": cfg.OffsetY = float.TryParse(val, out var oy) ? oy : 0f; break;
                case "hide_hub": cfg.HideHub = val == "1" || val.ToLowerInvariant() == "true"; break;
                case "game_dir": cfg.GameDir = val.Trim(); break;
                case "models": cfg.ModelsDir = val.Trim(); break;
                case "auto_spawn": cfg.AutoSpawn = val.Trim(); break;
                case "hl_skin": cfg.HlSkin = val == "1" || val.ToLowerInvariant() == "true"; break;
                case "hl_flip_v": cfg.HlFlipV = val == "1" || val.ToLowerInvariant() == "true"; break;
                case "hl_npcs": cfg.HlNpcs = val == "1" || val.ToLowerInvariant() == "true"; break;
                case "hl_view": if (float.TryParse(val, out var vv)) cfg.HlView = vv; break;
                case "hl_body": if (int.TryParse(val, out var bv)) cfg.HlBodyValue = bv; break;
                case "hl_skin_index": if (int.TryParse(val, out var sv)) cfg.HlSkinValue = sv; break;
                case "hl_hitboxes": cfg.HlHitboxes = val == "1" || val.ToLowerInvariant() == "true"; break;
                case "verbose_rig": cfg.VerboseRig = val == "1" || val.ToLowerInvariant() == "true"; break;
                default: log("config: unknown key " + key); break;
            }
        }
        log($"config: auto_load={cfg.AutoLoad} load_map='{cfg.LoadMap}' scale={cfg.Scale} teleport={cfg.Teleport}");
        return cfg;
    }
}
