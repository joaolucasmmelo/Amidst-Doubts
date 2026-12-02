using System;
using System.Collections.Generic;
using UnityEngine;

// Every sound effect of the game by name: a name is a group of variations (SFX_Door_Bash_01, _02... -> SFX_Door_Bash).
// Lives in Resources (loaded on first use, no scene setup) and is filled by Tools > Amidst Doubts > Setup Sound Bank
// from the clips in Audio/SFX: new files just need that menu run again. A name with no clips plays nothing.
public class SoundBank : ScriptableObject
{
    public const string ResourcePath = "SoundBank";

    [Serializable]
    public class Entry
    {
        public string name;
        public AudioClip[] clips;
    }

    [SerializeField] List<Entry> entries = new();

    static SoundBank instance;
    Dictionary<string, AudioClip[]> byName;

    public static SoundBank Instance
    {
        get
        {
            if (instance == null)
            {
                instance = Resources.Load<SoundBank>(ResourcePath);
            }
            return instance;
        }
    }

    public IReadOnlyList<Entry> Entries => entries;

    public void SetEntries(List<Entry> newEntries)
    {
        entries = newEntries;
        byName = null;
    }

    // A random variation of the sound, or null
    public AudioClip Pick(string name)
    {
        if (byName == null)
        {
            byName = new Dictionary<string, AudioClip[]>();
            foreach (Entry entry in entries)
            {
                byName[entry.name] = entry.clips;
            }
        }
        return byName.TryGetValue(name, out AudioClip[] clips) && clips != null && clips.Length > 0
            ? clips[UnityEngine.Random.Range(0, clips.Length)]
            : null;
    }

    // Plays a variation of the sound at a point. spatial 1 = 3D (fades with distance), 0 = flat (the player's own
    // sounds). Pitch varies a little each time so repeats don't sound the same
    public static void Play(string name, Vector3 position, float volume = 1f, float spatial = 1f, float delay = 0f,
        float pitchSpread = 0.08f)
    {
        SoundBank bank = Instance;
        AudioClip clip = bank != null ? bank.Pick(name) : null;
        if (clip == null || volume <= 0f)
        {
            return;
        }

        var go = new GameObject(name);
        go.transform.position = position;
        AudioSource source = go.AddComponent<AudioSource>();
        source.clip = clip;
        source.volume = Mathf.Clamp01(volume);
        source.pitch = 1f + UnityEngine.Random.Range(-pitchSpread, pitchSpread);
        source.spatialBlend = spatial;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 1.5f;
        source.maxDistance = 25f;
        source.dopplerLevel = 0f;
        source.PlayDelayed(delay);
        UnityEngine.Object.Destroy(go, delay + clip.length / Mathf.Max(0.1f, source.pitch) + 0.1f);
    }
}

// Names of the sound groups (files SFX_<name>_NN in Audio/SFX)
public static class Sounds
{
    public const string PlayerStep = "SFX_Player_Step_Wood";
    public const string HollowStep = "SFX_Hollow_Step";
    public const string HollowBodyFall = "SFX_Hollow_BodyFall";
    public const string DoorBash = "SFX_Door_Bash";
    public const string DoorSlam = "SFX_Door_Slam";
    public const string DoorLocked = "SFX_Door_Locked";
    public const string DoorUnlock = "SFX_Door_Unlock";
    public const string FleshHit = "SFX_Gore_FleshHit";
    public const string GoreSplat = "SFX_Gore_Splat";
    public const string PistolCasing = "SFX_Pistol_Casing";
}
