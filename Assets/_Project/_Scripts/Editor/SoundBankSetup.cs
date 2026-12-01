using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

// Adds "Tools > Amidst Doubts > Setup Sound Bank": fills Resources/SoundBank with every clip in Audio/SFX, grouped by
// name without the variation number (SFX_Door_Bash_01, _02... -> SFX_Door_Bash). Run again after adding or removing
// sounds. Safe to run again
public static class SoundBankSetup
{
    const string AudioFolder = "Assets/_Project/Audio/SFX";
    const string ResourcesFolder = "Assets/_Project/Resources";
    static readonly Regex Variation = new Regex(@"_\d+$");

    [MenuItem("Tools/Amidst Doubts/Setup Sound Bank")]
    static void Setup()
    {
        if (!AssetDatabase.IsValidFolder(ResourcesFolder))
        {
            AssetDatabase.CreateFolder("Assets/_Project", "Resources");
        }
        string path = $"{ResourcesFolder}/{SoundBank.ResourcePath}.asset";
        SoundBank bank = AssetDatabase.LoadAssetAtPath<SoundBank>(path);
        if (bank == null)
        {
            bank = ScriptableObject.CreateInstance<SoundBank>();
            AssetDatabase.CreateAsset(bank, path);
        }

        var groups = new SortedDictionary<string, List<AudioClip>>();
        foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { AudioFolder }))
        {
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guid));
            if (clip == null)
            {
                continue;
            }
            string name = Variation.Replace(clip.name, "");
            if (!groups.TryGetValue(name, out List<AudioClip> list))
            {
                groups[name] = list = new List<AudioClip>();
            }
            list.Add(clip);
        }

        bank.SetEntries(groups.Select(g => new SoundBank.Entry
        {
            name = g.Key,
            clips = g.Value.OrderBy(c => c.name).ToArray(),
        }).ToList());
        EditorUtility.SetDirty(bank);
        AssetDatabase.SaveAssets();
        Debug.Log($"Setup Sound Bank: {groups.Count} sounds ({string.Join(", ", groups.Select(g => $"{g.Key} x{g.Value.Count}"))})");
    }
}
