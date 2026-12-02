using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

public enum Language
{
    English,
    PortugueseBR
}

// Game languages: English and Brazilian Portuguese. Every text shown to the player goes through T (plain text)
// or F (text with values, string.Format style). They take the text as written anywhere in the project, in
// either language, and return it in the chosen one, so assets, scenes and scripts keep their texts as they are.
// Texts missing from the table come back unchanged (and are logged once in the editor).
// To add a text: one line in LocTable (English, Portuguese)
public static class Loc
{
    const string PrefsKey = "language";

    static Language? current;
    static Dictionary<string, string[]> lookup;

    // Raised after the language changes (texts on screen refresh themselves)
    public static event Action Changed;

    public static Language Current
    {
        get
        {
            if (!current.HasValue)
            {
                int saved = PlayerPrefs.GetInt(PrefsKey, -1);
                // First run: the system language decides
                current = saved >= 0 ? (Language)saved
                    : Application.systemLanguage == SystemLanguage.Portuguese ? Language.PortugueseBR : Language.English;
            }
            return current.Value;
        }
    }

    public static string LanguageName(Language language)
    {
        return language == Language.PortugueseBR ? "Português (Brasil)" : "English";
    }

    public static void Set(Language language)
    {
        if (current.HasValue && current.Value == language)
        {
            return;
        }
        current = language;
        PlayerPrefs.SetInt(PrefsKey, (int)language);
        PlayerPrefs.Save();
        Changed?.Invoke();
    }

    // The text in the current language. report: false for texts that may arrive already translated and
    // filled in (messages built with F), so they aren't logged as missing
    public static string T(string text, bool report = true)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }
        if (TryGet(text, out string[] entry))
        {
            return entry[(int)Current];
        }
        return report ? Missing(text) : text;
    }

    // A text with values: the template is looked up, then filled ("Took {0}." -> "Retirado do baú: Tinta.")
    public static string F(string template, params object[] values)
    {
        return string.Format(T(template), values);
    }

    // Whether the text is in the table (in either language)
    public static bool Has(string text)
    {
        return !string.IsNullOrEmpty(text) && TryGet(text, out _);
    }

    static bool TryGet(string text, out string[] entry)
    {
        if (lookup == null)
        {
            Build();
        }
        return lookup.TryGetValue(Key(text), out entry);
    }

    // Same text whatever its line breaks and spacing (scene files fold long lines)
    static string Key(string text)
    {
        return Regex.Replace(text.Trim(), @"\s+", " ");
    }

    static void Build()
    {
        lookup = new Dictionary<string, string[]>();
        foreach ((string english, string portuguese) in LocTable.Entries)
        {
            var entry = new[] { english, portuguese };
            lookup[Key(english)] = entry;
            // A Portuguese text never overrides an English one that reads the same (e.g. "Mouse")
            lookup.TryAdd(Key(portuguese), entry);
        }
    }

#if UNITY_EDITOR
    static readonly HashSet<string> reported = new HashSet<string>();
#endif

    static string Missing(string text)
    {
#if UNITY_EDITOR
        // Only plain sentences are worth reporting (numbers, names and keys are left as they are)
        if (Regex.IsMatch(text, @"[A-Za-zÀ-ú]{3,}\s+[A-Za-zÀ-ú]{2,}") && reported.Add(text))
        {
            Debug.Log($"[Loc] Not translated yet: \"{text}\"");
        }
#endif
        return text;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        current = null;
        lookup = null;
        Changed = null;
    }
}
