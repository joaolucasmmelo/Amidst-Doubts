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
    // Returns the clip played (null when there is none)
    public static AudioClip Play(string name, Vector3 position, float volume = 1f, float spatial = 1f, float delay = 0f,
        float pitchSpread = 0.08f)
    {
        SoundBank bank = Instance;
        return PlayClip(bank != null ? bank.Pick(name) : null, name, position, volume, spatial, delay, pitchSpread);
    }

    static readonly Dictionary<string, int> nextVariation = new Dictionary<string, int>();

    // Plays the variations in turn instead of at random (footsteps: left, right, left...)
    public static AudioClip PlayNext(string name, Vector3 position, float volume = 1f, float spatial = 1f, float delay = 0f,
        float pitchSpread = 0.05f)
    {
        SoundBank bank = Instance;
        AudioClip[] clips = bank != null ? bank.Clips(name) : null;
        if (clips == null || clips.Length == 0)
        {
            return null;
        }
        nextVariation.TryGetValue(name, out int index);
        nextVariation[name] = (index + 1) % clips.Length;
        return PlayClip(clips[index % clips.Length], name, position, volume, spatial, delay, pitchSpread);
    }

    AudioClip[] Clips(string name)
    {
        Pick(name);
        return byName.TryGetValue(name, out AudioClip[] clips) ? clips : null;
    }

    static AudioClip PlayClip(AudioClip clip, string name, Vector3 position, float volume, float spatial, float delay, float pitchSpread)
    {
        if (clip == null || volume <= 0f)
        {
            return null;
        }

        var go = new GameObject(name);
        go.transform.position = position;
        AudioSource source = go.AddComponent<AudioSource>();
        source.clip = clip;
        source.volume = Mathf.Clamp01(volume);
        source.pitch = 1f + UnityEngine.Random.Range(-pitchSpread, pitchSpread);
        source.spatialBlend = spatial;
        // Fades naturally with distance (half as loud at twice the distance): far away Hollows are faint,
        // so several moaning or walking in other rooms don't pile up
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = 1.5f;
        source.maxDistance = 20f;
        source.dopplerLevel = 0f;
        source.PlayDelayed(delay);
        UnityEngine.Object.Destroy(go, delay + clip.length / Mathf.Max(0.1f, source.pitch) + 0.1f);
        return clip;
    }

    static readonly Dictionary<AudioClip, float[]> hitTimes = new Dictionary<AudioClip, float[]>();

    // Seconds into the clip where its nth strong hit starts (1 = first), e.g. the third knock of a door being
    // forced. Found from the waveform once per clip; 'fallback' if the clip can't be read or has fewer hits
    public static float HitTime(AudioClip clip, int n, float fallback)
    {
        if (clip == null)
        {
            return fallback;
        }
        if (!hitTimes.TryGetValue(clip, out float[] hits))
        {
            hits = FindHits(clip);
            hitTimes[clip] = hits;
        }
        return n >= 1 && n <= hits.Length ? hits[n - 1] : fallback;
    }

    static float[] FindHits(AudioClip clip)
    {
        var found = new List<float>();
        float[] data = new float[clip.samples * clip.channels];
        if (clip.samples == 0 || !clip.GetData(data, 0))
        {
            return found.ToArray();
        }
        // Loudness every 10 ms
        int window = Mathf.Max(1, clip.frequency / 100) * clip.channels;
        var envelope = new List<float>();
        float max = 0f;
        for (int i = 0; i < data.Length; i += window)
        {
            float peak = 0f;
            for (int j = i; j < Mathf.Min(i + window, data.Length); j++)
            {
                peak = Mathf.Max(peak, Mathf.Abs(data[j]));
            }
            envelope.Add(peak);
            max = Mathf.Max(max, peak);
        }
        // A hit: loudness rising past half the loudest, at least 120 ms after the previous one
        float threshold = max * 0.5f;
        float last = -1f;
        for (int i = 1; i < envelope.Count; i++)
        {
            float time = i * 0.01f;
            if (envelope[i] >= threshold && envelope[i - 1] < threshold && (last < 0f || time - last > 0.12f))
            {
                found.Add(time);
                last = time;
            }
        }
        return found.ToArray();
    }
}

// Names of the sound groups (files SFX_<name>_NN in Audio/SFX)
public static class Sounds
{
    public const string PlayerStep = "SFX_Player_Step_Wood";
    public const string HollowStep = "SFX_Hollow_Step";
    public const string HollowBodyFall = "SFX_Hollow_BodyFall";
    // Forcing a door: the same three knocks as when a Hollow opens one
    public const string DoorBash = "SFX_Door_Crack";
    public const string DoorSlam = "SFX_Door_Slam";
    public const string DoorLocked = "SFX_Door_Locked";
    public const string DoorUnlock = "SFX_Door_Unlock";
    public const string FleshHit = "SFX_Gore_FleshHit";
    public const string GoreSplat = "SFX_Gore_Splat";
    public const string PistolCasing = "SFX_Pistol_Casing";
    public const string PistolShot = "SFX_Pistol_Shot";
    public const string PistolReloadA = "SFX_Pistol_ReloadA";
    public const string PistolReloadB = "SFX_Pistol_ReloadB";
    public const string PlayerHurt = "SFX_Player_Hurt";
    public const string PlayerHeal = "SFX_Player_Heal";
    public const string HollowBite = "SFX_Hollow_Bite";
    public const string HollowAttack = "SFX_Hollow_Attack";
    public const string HollowDeath = "SFX_Hollow_Death";
    public const string HollowIdle = "SFX_Hollow_Idle";
    public const string DoorOpen = "SFX_Door_Open";
    public const string DoorClose = "SFX_Door_Close";
    public const string DoorCrack = "SFX_Door_Crack";
    public const string ChestOpen = "SFX_Chest_Open";
    public const string ChestClose = "SFX_Chest_Close";
    public const string DiaryOpen = "SFX_Diary_Open";
    public const string DiaryClose = "SFX_Diary_Close";
    public const string SerumUse = "SFX_Serum_Use";
    public const string BossRoar = "SFX_Boss_Roar";
    public const string BossGrunt = "SFX_Boss_Grunt";
}
