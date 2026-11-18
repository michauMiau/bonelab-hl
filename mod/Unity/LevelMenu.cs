using BoneLib.BoneMenu;
using UnityEngine;

namespace HL1MapLoader.Unity;

public static class LevelMenu
{
    const string PageName = "HL1 Maps";
    static bool _built;

    public static void Build(string mapDir, System.Action<string> load, System.Action<string> log, System.Action unload, System.Action rebuild)
    {
        if (_built)
            return;
        try
        {
            if (!System.IO.Directory.Exists(mapDir))
            {
                log("no maps directory at " + mapDir);
                return;
            }
            var maps = System.IO.Directory.GetFiles(mapDir, "*.bsp");
            System.Array.Sort(maps);
            if (maps.Length == 0)
                return;

            var root = BoneLib.BoneMenu.Page.Root;
            if (root is null)
            {
                log("BoneMenu root not ready, level menu skipped");
                return;
            }

            var page = root.CreatePage(PageName, new Color(1f, 0.62f, 0.16f), maps.Length + 1, false);
            foreach (var path in maps)
            {
                var label = System.IO.Path.GetFileNameWithoutExtension(path);
                page.CreateFunction(label, Color.white, () => load(path));
            }
            page.CreateFunction("Unload", new Color(0.9f, 0.3f, 0.2f), () => unload());
            page.CreateBool("Show Triggers", Color.white, false, v =>
            {
                HL1MapLoader.Bsp.MeshBuilder.ShowTriggers = v;
                log("show triggers = " + v);
                rebuild();
            });
            root.Add(root.CreatePageLink(page));
            _built = true;
            log($"BoneMenu: {maps.Length} maps listed under \"{PageName}\"");
        }
        catch (System.Exception e)
        {
            log("BoneMenu level list failed: " + e.Message);
        }
    }
}
