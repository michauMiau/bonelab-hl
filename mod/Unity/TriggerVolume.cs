using UnityEngine;

namespace HL1MapLoader.Unity;

public sealed class TriggerVolume
{
    public string Classname = "";
    public string Target = "";
    public string Map = "";
    public string Landmark = "";
    public int EntityIndex = -1;
    public Bounds Bounds;
    public bool Fired;
}
