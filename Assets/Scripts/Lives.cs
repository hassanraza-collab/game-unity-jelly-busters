using System;
using UnityEngine;

namespace JellyBusters
{
    /// <summary>
    /// Lives: max 5, one life refills every 30 minutes (values from the original DefaultGameConfig.json:
    /// MaxLifeCount = 5, LifeRefillDurationInSeconds = 1800). Real-time, persisted in PlayerPrefs.
    /// The clock is injectable so tests can fast-forward time.
    /// </summary>
    public static class Lives
    {
        public const int Max = 5;
        public const int RefillSeconds = 1800;
        public const int RefillCost = 800;           // "Refill Lives (coin) 800" on BlueStacks (config RefillGoldCost said 100)

        public static Func<DateTime> Clock = () => DateTime.UtcNow;

        static int Raw
        {
            get { return PlayerPrefs.GetInt("lives", Max); }
            set { PlayerPrefs.SetInt("lives", value); }
        }

        static long RegenStart
        {
            get { long v; return long.TryParse(PlayerPrefs.GetString("lifeTs", "0"), out v) ? v : 0L; }
            set { PlayerPrefs.SetString("lifeTs", value.ToString()); }
        }

        public static int Count { get { Update(); return Raw; } }

        static void Update()
        {
            int n = Raw;
            if (n >= Max) { RegenStart = 0; return; }
            long ts = RegenStart;
            if (ts == 0) { RegenStart = Clock().Ticks; return; }
            double elapsed = (Clock() - new DateTime(ts, DateTimeKind.Utc)).TotalSeconds;
            int gain = (int)(elapsed / RefillSeconds);
            if (gain <= 0) return;
            n = Mathf.Min(Max, n + gain);
            Raw = n;
            RegenStart = n >= Max ? 0 : ts + (long)gain * RefillSeconds * TimeSpan.TicksPerSecond;
        }

        public static void Lose()
        {
            Update();
            int n = Raw;
            if (n <= 0) return;
            Raw = n - 1;
            if (n == Max) RegenStart = Clock().Ticks;
        }

        public static void RefillAll()
        {
            Raw = Max;
            RegenStart = 0;
        }

        /// <summary>Seconds until the next life arrives (0 when full).</summary>
        public static int SecondsToNext
        {
            get
            {
                Update();
                if (Raw >= Max || RegenStart == 0) return 0;
                double elapsed = (Clock() - new DateTime(RegenStart, DateTimeKind.Utc)).TotalSeconds;
                return Mathf.Max(0, RefillSeconds - (int)elapsed);
            }
        }

        public static string Format(int seconds)
        {
            return string.Format("{0:00}:{1:00}", seconds / 60, seconds % 60);
        }
    }
}
