using HL1MapLoader.Bsp;

var path = args.Length > 0 ? args[0] : "/home/truenas_admin/hl1-maploader/data/c1a0.bsp";
var bsp = BspFile.Load(path);
bsp.Parse();

var pass = true;

void Check(string name, bool ok, string detail)
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}: {detail}");
    if (!ok) pass = false;
}

Check("version", bsp.Version == 30, bsp.Version.ToString());
Check("faces", bsp.Faces.Count == 3695, bsp.Faces.Count.ToString());
Check("vertexes", bsp.Vertexes.Count == 5203, bsp.Vertexes.Count.ToString());
Check("miptexes", bsp.Miptexes.Count == 164, bsp.Miptexes.Count.ToString());
Check("entities", bsp.Entities.Count > 200, bsp.Entities.Count.ToString());

var lightingLen = bsp.Lumps[BspFile.LumpLighting].Len;
var meshes = MeshBuilder.BuildAll(bsp);
var lit = meshes.Where(m => m.LmSamples.Length > 0).OrderBy(m => m.Lightofs).ToList();

long total = 0;
foreach (var m in meshes)
    total += (long)m.Numstyles * m.LightmapBytes;
Check("lightmap bytes", total == lightingLen, $"{total} vs lump {lightingLen}");

var badBlocks = 0;
for (var i = 0; i < lit.Count; i++)
{
    var end = i + 1 < lit.Count ? lit[i + 1].Lightofs : lightingLen;
    var expected = lit[i].Numstyles * lit[i].LmWidth * lit[i].LmHeight * 3;
    if (end - lit[i].Lightofs != expected)
        badBlocks++;
}
Check("per-face blocks", badBlocks == 0, $"{badBlocks} mismatches / {lit.Count}");

var names = new HashSet<string>(bsp.Miptexes.Select(t => t.Name.ToLowerInvariant()));
var missing = meshes.Count(m => !names.Contains(m.Texture.ToLowerInvariant()));
Check("textures resolve", missing == 0, $"{missing} faces without a texture");

var uvBad = 0;
foreach (var m in meshes)
{
    if (m.LmSamples.Length == 0) continue;
    foreach (var uv in m.LmUv)
        if (uv.X < 0f || uv.X > 1f || uv.Y < 0f || uv.Y > 1f)
            uvBad++;
}
Check("lightmap uv range", uvBad == 0, $"{uvBad} out-of-range uvs");

var sizes = lit.Select(m => (m.LmWidth, m.LmHeight)).ToList();
var atlas = LightmapAtlas.FittingSize(sizes);
var rects = LightmapAtlas.Pack(sizes, atlas);
Check("atlas pack", rects.Count == sizes.Count, $"{atlas}x{atlas} for {sizes.Count} rects");

var ladders = MeshBuilder.LadderFaces;
var byTex = ladders.GroupBy(m => m.Texture).Select(g => $"{g.Count()}x {g.Key}");
Check("ladder faces", ladders.Count > 0, string.Join(", ", byTex));

var wads = bsp.WadPaths();
Check("wad list", wads.Count > 0 && wads.Any(w => w.EndsWith("halflife.wad")), string.Join(", ", wads));

Console.WriteLine(pass ? "ALL PASS" : "FAILURES");
return pass ? 0 : 1;
