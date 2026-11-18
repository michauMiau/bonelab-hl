using System.Collections.Generic;
using Il2CppSLZ.Marrow;
using Il2CppSLZ.Marrow.Warehouse;
using UnityEngine;

namespace HL1MapLoader.Unity;

public static class SurfaceMapper
{
    static Dictionary<string, string> _cards;

    public static void LogAvailable(System.Action<string> log)
    {
        if (!AssetWarehouse.ready)
        {
            log("AssetWarehouse not ready, no surface cards");
            return;
        }
        var all = AssetWarehouse.Instance.GetDataCards();
        log($"warehouse: ready={AssetWarehouse.ready} cards={all.Count} count={AssetWarehouse.Instance.DataCardCount()}");
        var n = 0;
        foreach (var c in all)
        {
            if (c is not SurfaceDataCard)
            {
                log($"  card {c.GetType().Name} '{c.Title}'");
                continue;
            }
            log($"surface card: '{c.Title}' barcode {c.Barcode.ID}");
            n++;
        }
        log($"surface cards: {n}");
    }

    static Dictionary<string, string> Cards()
    {
        if (_cards != null)
            return _cards;
        _cards = new Dictionary<string, string>();
        if (!AssetWarehouse.ready)
            return _cards;
        foreach (var c in AssetWarehouse.Instance.GetDataCards())
        {
            if (c.Title.Length > 0 && !_cards.ContainsKey(c.Title))
                _cards[c.Title] = c.Barcode.ID;
        }
        return _cards;
    }

    public static void Apply(MeshFilter mf, string texture, System.Action<string> log)
    {
        var card = Pick(texture, log);
        if (card == null)
            return;
        var go = mf.gameObject;
        if (go.GetComponent<ImpactProperties>() != null)
            return;
        var ip = go.AddComponent<ImpactProperties>();
        var reference = new DataCardReference<SurfaceDataCard>(card);
        ip.SurfaceDataCard = reference;
        log($"surface '{texture}' -> card barcode {card} valid {reference.TryGetDataCard(out _)}");
    }

    static string Pick(string texture, System.Action<string> log)
    {
        var cards = Cards();
        if (cards.Count == 0)
            return null;
        var t = (texture ?? string.Empty).ToUpperInvariant();
        foreach (var (title, barcode) in cards)
        {
            if (t.Contains(title.ToUpperInvariant()))
                return barcode;
        }
        return null;
    }
}
