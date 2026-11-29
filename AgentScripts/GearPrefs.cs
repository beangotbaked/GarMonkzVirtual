using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GarMonkz.Mining;
using UnityEngine;

/// Backs up / clears / restores the player's saved gear + economy PlayerPrefs (for testing the new-player flow).
public static class GearPrefs
{
    static IEnumerable<string> Keys()
    {
        foreach (var k in new[] { "Money", "BackpackLevel", "BackpackOwned", "PickaxeTier", "DroneOwned", "HeadlampLevel", "HeadlampOwned" }) yield return "GarMonkz." + k;
        foreach (ChunkType t in Enum.GetValues(typeof(ChunkType)))
            yield return t == ChunkType.Ore ? "GarMonkz.Bag.Ore" : t == ChunkType.GlowingCrystal ? "GarMonkz.Bag.Crystals" : "GarMonkz.Bag." + t;
    }

    public static string Backup(string file)
    {
        var lines = Keys().Select(k => k + "=" + (PlayerPrefs.HasKey(k) ? PlayerPrefs.GetInt(k).ToString() : "-"));
        File.WriteAllLines(file, lines);
        return string.Join(", ", lines);
    }

    public static string Clear()
    {
        foreach (var k in Keys()) PlayerPrefs.DeleteKey(k);
        PlayerPrefs.Save();
        return "cleared";
    }

    public static string Restore(string file)
    {
        foreach (var line in File.ReadAllLines(file))
        {
            var i = line.IndexOf('='); var k = line.Substring(0, i); var v = line.Substring(i + 1);
            if (v == "-") PlayerPrefs.DeleteKey(k); else PlayerPrefs.SetInt(k, int.Parse(v));
        }
        PlayerPrefs.Save();
        return "restored: " + string.Join(", ", Keys().Select(k => k + "=" + (PlayerPrefs.HasKey(k) ? PlayerPrefs.GetInt(k).ToString() : "-")));
    }
}
