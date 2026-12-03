using System.Collections.Generic;
using UnityEngine;

namespace JellyBusters
{
    /// <summary>The original's HapticFeedbackType (Light, Soft, Intermediate, Hard, Rigid) plus Selection.</summary>
    public enum HapticType { Light, Soft, Intermediate, Hard, Rigid, Selection }

    /// <summary>
    /// Haptics service. Android: VibrationEffect one-shots with amplitude (API 26+), plain vibrate below that.
    /// Every request is logged so batch tests can check which haptics fired. iOS is not implemented yet.
    /// </summary>
    public static class Haptics
    {
        public static readonly List<string> Log = new List<string>();
        static bool loaded;
        static bool enabled = true;
        static float lastAt = -10f;

        public static bool Enabled
        {
            get { if (!loaded) { enabled = PlayerPrefs.GetInt("vibration", 1) == 1; loaded = true; } return enabled; }
            set { enabled = value; loaded = true; PlayerPrefs.SetInt("vibration", value ? 1 : 0); }
        }

        // duration ms, amplitude 1..255
        static void Spec(HapticType t, out long ms, out int amp)
        {
            switch (t)
            {
                case HapticType.Light: ms = 10; amp = 50; break;
                case HapticType.Soft: ms = 14; amp = 80; break;
                case HapticType.Intermediate: ms = 18; amp = 130; break;
                case HapticType.Hard: ms = 28; amp = 200; break;
                case HapticType.Rigid: ms = 10; amp = 255; break;
                default: ms = 6; amp = 60; break;
            }
        }

        public static void Play(HapticType t, float now)
        {
            if (!Enabled) return;
            // very light pulses are rate limited so rapid events (shots) do not blur into one buzz
            if ((t == HapticType.Light || t == HapticType.Selection) && now - lastAt < 0.05f && now >= lastAt) return;   // now < lastAt: a new Editor Play session (statics kept)
            lastAt = now;
            Log.Add(t.ToString());
            if (Log.Count > 1000) Log.RemoveAt(0);
            long ms; int amp;
            Spec(t, out ms, out amp);
#if UNITY_ANDROID && !UNITY_EDITOR
            AndroidVibrate(ms, amp);
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject vibrator;
        static int sdk = -1;
        static void AndroidVibrate(long ms, int amp)
        {
            try
            {
                if (vibrator == null)
                {
                    using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    {
                        var act = up.GetStatic<AndroidJavaObject>("currentActivity");
                        vibrator = act.Call<AndroidJavaObject>("getSystemService", "vibrator");
                    }
                    using (var v = new AndroidJavaClass("android.os.Build$VERSION")) sdk = v.GetStatic<int>("SDK_INT");
                }
                if (vibrator == null) return;
                if (sdk >= 26)
                {
                    using (var ve = new AndroidJavaClass("android.os.VibrationEffect"))
                    {
                        var eff = ve.CallStatic<AndroidJavaObject>("createOneShot", ms, amp);
                        vibrator.Call("vibrate", eff);
                    }
                }
                else vibrator.Call("vibrate", ms);
            }
            catch (System.Exception e) { Debug.LogWarning("Haptics failed: " + e.Message); vibrator = null; }
        }
#endif

        /// <summary>Never called; referencing Handheld.Vibrate makes Unity add the VIBRATE permission to the Android manifest.</summary>
        static void RequireVibratePermission() { Handheld.Vibrate(); }
    }
}
