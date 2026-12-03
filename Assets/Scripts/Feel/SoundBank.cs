using System.Collections.Generic;
using UnityEngine;

namespace JellyBusters
{
    /// <summary>
    /// Sound events with the original's clips and volumes. Rate limits rapid events, varies pitch where the original layers
    /// many hits, picks a random variant for multi-clip events, and switches lobby / in-level music. Every play is logged.
    /// </summary>
    public static class SoundBank
    {
        class Entry { public string[] clips; public float vol, gap, pitchMin = 1f, pitchMax = 1f; public bool voice; }

        static readonly Dictionary<string, Entry> table = new Dictionary<string, Entry>
        {
            { "Shoot", new Entry { clips = new[] { "Shoot" }, vol = GameConfig.VolShoot, gap = 0.06f } },
            { "Pop", new Entry { clips = new[] { "Pop" }, vol = 0.35f, gap = 0.04f, pitchMin = 0.9f, pitchMax = 1.15f } },
            { "Tap", new Entry { clips = new[] { "Tap" }, vol = 0.5f, gap = 0.05f } },
            { "Voice", new Entry { clips = new[] { "Voice" }, vol = GameConfig.VolVoice, gap = 0.08f, voice = true } },
            { "VoiceSpecial", new Entry { clips = new[] { "VoiceR1", "VoiceR2", "VoiceR5" }, vol = GameConfig.VolVoiceSpecial, gap = 0.3f, voice = true } },
            { "Wiggle", new Entry { clips = new[] { "Wiggle" }, vol = GameConfig.VolWiggle, gap = 0.1f } },
            { "FrozenDestroy", new Entry { clips = new[] { "FrozenDestroy" }, vol = GameConfig.VolIceHidden } },
            { "HiddenDestroy", new Entry { clips = new[] { "HiddenDestroy" }, vol = GameConfig.VolIceHidden } },
            { "ClawIn", new Entry { clips = new[] { "ClawIn" }, vol = GameConfig.VolClaw } },
            { "ClawOut", new Entry { clips = new[] { "ClawOut" }, vol = GameConfig.VolClaw } },
            { "Cutter", new Entry { clips = new[] { "Cutter" }, vol = 0.4f } },
            { "Merger", new Entry { clips = new[] { "Merger" }, vol = GameConfig.VolBooster } },
            { "ExtraSlot", new Entry { clips = new[] { "ExtraSlot" }, vol = GameConfig.VolBooster } },
            { "FireballHit", new Entry { clips = new[] { "FireballHit" }, vol = GameConfig.VolFireball } },
            { "FireballStart", new Entry { clips = new[] { "FireballStart" }, vol = 0.3f } },
            { "Win", new Entry { clips = new[] { "Win" }, vol = 0.8f } },
            { "CongratzLetters", new Entry { clips = new[] { "CongratzLetters" }, vol = 0.8f } },
            { "Fail", new Entry { clips = new[] { "Fail" }, vol = 0.7f, gap = 0.3f } },
            { "Coin", new Entry { clips = new[] { "Coin" }, vol = 0.7f } },
            { "CoinArrive", new Entry { clips = new[] { "CoinArrive" }, vol = 0.7f } },
            { "CoinCount", new Entry { clips = new[] { "CoinCount" }, vol = 0.6f } },
            { "BarAppear", new Entry { clips = new[] { "BarAppear" }, vol = 0.6f } },
            { "BarTransition", new Entry { clips = new[] { "BarTransition" }, vol = 0.6f } },
            { "SlideOpen", new Entry { clips = new[] { "SlideOpen" }, vol = 0.5f, gap = 0.1f } },
            { "SlideClose", new Entry { clips = new[] { "SlideClose" }, vol = 0.5f, gap = 0.1f } },
            { "TilesLoading", new Entry { clips = new[] { "TilesLoading" }, vol = 0.5f } },
            { "Chest", new Entry { clips = new[] { "Chest" }, vol = 0.7f } },
            { "StreakBurst", new Entry { clips = new[] { "StreakBurst" }, vol = 0.6f } },
            { "StreakReset", new Entry { clips = new[] { "StreakReset" }, vol = 0.6f } },
            { "StreakBubbleAppear", new Entry { clips = new[] { "StreakBubbleAppear" }, vol = 0.6f } },
            { "StreakBubbleExplode", new Entry { clips = new[] { "StreakBubbleExplode" }, vol = 0.6f } },
            { "RewardDisappear", new Entry { clips = new[] { "RewardDisappear" }, vol = 0.6f } },
            { "JourneyItem", new Entry { clips = new[] { "JourneyItem" }, vol = 0.6f } },
        };

        public static readonly List<string> Log = new List<string>();
        public static bool Enabled = true;
        static AudioSource sfx, layered, voice, music;
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        static readonly Dictionary<string, float> lastAt = new Dictionary<string, float>();
        static string musicName;

        public static void Init(GameObject host)
        {
            // the Editor keeps statics between Play sessions (domain reload is off): times from the last session are ahead of
            // this session's clock and would block every rate-limited sound
            lastAt.Clear();
            musicName = null;
            sfx = host.AddComponent<AudioSource>();
            layered = host.AddComponent<AudioSource>();
            voice = host.AddComponent<AudioSource>();
            music = host.AddComponent<AudioSource>();
            music.loop = true;
            music.volume = GameConfig.MusicVolume;
        }

        static AudioClip Clip(string name)
        {
            AudioClip c;
            if (clips.TryGetValue(name, out c)) return c;
            c = Resources.Load<AudioClip>("Audio/" + name);
            clips[name] = c;
            return c;
        }

        public static bool Has(string evt) { return table.ContainsKey(evt); }

        /// <summary>Plays a sound event. Unknown names fall back to a clip of the same name at volume 0.8.</summary>
        public static void Play(string evt, float now)
        {
            Entry e;
            if (!table.TryGetValue(evt, out e)) e = new Entry { clips = new[] { evt }, vol = 0.8f };
            float last;
            if (e.gap > 0f && lastAt.TryGetValue(evt, out last) && now - last < e.gap && now >= last) return;
            lastAt[evt] = now;
            Log.Add(evt);
            if (Log.Count > 2000) Log.RemoveAt(0);
            if (!Enabled || !Application.isPlaying || sfx == null) return;
            var c = Clip(e.clips[e.clips.Length == 1 ? 0 : Random.Range(0, e.clips.Length)]);
            if (c == null) return;
            AudioSource src = e.voice ? voice : (e.pitchMax > e.pitchMin ? layered : sfx);
            if (e.pitchMax > e.pitchMin) src.pitch = Random.Range(e.pitchMin, e.pitchMax);
            src.PlayOneShot(c, e.vol);
        }

        public static void SetMusic(string name)
        {
            if (music == null || musicName == name) return;
            musicName = name;
            var c = Clip(name);
            if (c == null || !Application.isPlaying) return;
            music.clip = c;
            music.mute = !Enabled || !MusicOn;
            music.Play();
        }

        public static bool MusicOn = true;
        public static void SetEnabled(bool on)
        {
            Enabled = on;
            if (music != null) music.mute = !on || !MusicOn;
        }
        public static void SetMusicOn(bool on)
        {
            MusicOn = on;
            if (music != null) music.mute = !Enabled || !on;
        }
    }
}
