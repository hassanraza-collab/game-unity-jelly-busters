using System;
using System.Collections.Generic;
using UnityEngine;

namespace JellyBusters
{
    // ---- data (JsonUtility-friendly; anims.json is produced by tools/anim2json.py from the original's AnimationClips) ----
    [Serializable] public class AnimTrack { public string path, prop, attr; public float[] t, x, y, z; }
    [Serializable] public class AnimClipData { public string name; public float length; public AnimTrack[] tracks; }
    [Serializable] class AnimFile { public AnimClipData[] clips; }
    [Serializable] public class ScenarioEvent { public float t; public string type; public string arg; public float value; }
    [Serializable] public class ScenarioDef { public string name; public string anim; public float speed = 1f; public ScenarioEvent[] events; }
    [Serializable] class ScenarioFile { public ScenarioDef[] scenarios; }

    /// <summary>A sampled 3D pose offset from the original's clips (euler in degrees, scale multiplicative, blendshapes 0..100).</summary>
    public struct Pose
    {
        public Vector3 pos, euler, scale;
        public float shoot, smile, squash;
        public static Pose Identity { get { return new Pose { scale = Vector3.one }; } }
        public void Add(Pose o)
        {
            pos += o.pos; euler += o.euler;
            scale = Vector3.Scale(scale, o.scale);
            shoot = Mathf.Max(shoot, o.shoot); smile = Mathf.Max(smile, o.smile); squash += o.squash;
        }
    }

    public static class AnimLib
    {
        static Dictionary<string, AnimClipData> clips;
        static Dictionary<string, ScenarioDef> scenarios;

        public static void Load()
        {
            if (clips != null) return;
            clips = new Dictionary<string, AnimClipData>();
            scenarios = new Dictionary<string, ScenarioDef>();
            var a = Resources.Load<TextAsset>("Data/anims");
            if (a != null) foreach (var c in JsonUtility.FromJson<AnimFile>(a.text).clips) clips[c.name] = c;
            var s = Resources.Load<TextAsset>("Data/scenarios");
            if (s != null) foreach (var d in JsonUtility.FromJson<ScenarioFile>(s.text).scenarios) scenarios[d.name] = d;
        }

        public static AnimClipData Clip(string name) { Load(); AnimClipData c; return name != null && clips.TryGetValue(name, out c) ? c : null; }
        public static ScenarioDef Scenario(string name) { Load(); ScenarioDef d; return scenarios.TryGetValue(name, out d) ? d : null; }
        public static int ClipCount { get { Load(); return clips.Count; } }
        public static int ScenarioCount { get { Load(); return scenarios.Count; } }

        static float Interp(float[] t, float[] v, float time)
        {
            int n = t.Length;
            if (n == 0) return 0f;
            if (time <= t[0]) return v[0];
            if (time >= t[n - 1]) return v[n - 1];
            int i = 1;
            while (i < n && t[i] < time) i++;
            float k = (time - t[i - 1]) / Mathf.Max(1e-5f, t[i] - t[i - 1]);
            k = k * k * (3f - 2f * k);                      // smooth between keys (the original uses clamped auto tangents)
            return Mathf.Lerp(v[i - 1], v[i], k);
        }

        // the object paths that move the whole jelly / cell / counter in the original's hierarchy
        static bool BodyPath(string p)
        {
            return p == "" || p.EndsWith("Shooter_Self") || p.EndsWith("Shooter_Skew") || p.EndsWith("Shooter_and_Text")
                || p.EndsWith("Ice_Blocker_Holder") || p.EndsWith("Crate_Blocker_Holder") || p.EndsWith("Hidden_Blocker_Holder")
                || p.EndsWith("Voxel_Holder") || p.EndsWith("Treadmil_Counter_Text");
        }

        public static Pose Sample(AnimClipData c, float time)
        {
            var pose = Pose.Identity;
            if (c == null || c.tracks == null) return pose;
            foreach (var tr in c.tracks)
            {
                if (tr.t == null || tr.t.Length == 0) continue;
                if (tr.prop == "float")
                {
                    float f = Interp(tr.t, tr.x, time);
                    if (tr.attr.EndsWith("Shoot")) pose.shoot = f;
                    else if (tr.attr.EndsWith("Smile")) pose.smile = f;
                    else if (tr.attr.EndsWith("SquashStretch")) pose.squash += f - 50f;   // the original's rest value is 50 (Shooter_Default_Values)
                    continue;
                }
                if (!BodyPath(tr.path)) continue;
                var v = new Vector3(Interp(tr.t, tr.x, time), Interp(tr.t, tr.y, time), Interp(tr.t, tr.z, time));
                if (tr.prop == "euler") pose.euler += v;
                else if (tr.prop == "pos") pose.pos += v - new Vector3(tr.x[0], tr.y[0], tr.z[0]);   // offset from the rest pose
                else if (tr.prop == "scale")
                {
                    var rest = new Vector3(tr.x[0], tr.y[0], tr.z[0]);
                    pose.scale = Vector3.Scale(pose.scale, new Vector3(Div(v.x, rest.x), Div(v.y, rest.y), Div(v.z, rest.z)));
                }
            }
            return pose;
        }

        /// <summary>Samples one axis (0=x,1=y,2=z) of the first track whose path ends with <paramref name="pathEnd"/>.</summary>
        public static float SampleTrack(AnimClipData c, string pathEnd, string prop, int axis, float time, float fallback = 0f)
        {
            if (c == null || c.tracks == null) return fallback;
            foreach (var tr in c.tracks)
                if (tr.prop == prop && tr.path.EndsWith(pathEnd) && tr.t != null && tr.t.Length > 0)
                    return Interp(tr.t, axis == 0 ? tr.x : axis == 1 ? tr.y : tr.z, time);
            return fallback;
        }

        static float Div(float a, float b) { return Mathf.Abs(b) < 1e-5f ? 1f : a / b; }
    }

    /// <summary>
    /// Plays scenarios (an animation clip plus timed sound / haptic / call events) on any owner object, driven by the
    /// game's own clock, so everything also runs in batch mode. The game samples the combined pose per owner each frame.
    /// </summary>
    public class ScenarioPlayer
    {
        class Inst { public ScenarioDef def; public AnimClipData clip; public object owner; public float start, len; public int next; }
        readonly List<Inst> running = new List<Inst>();
        public Action<ScenarioEvent, object> OnEvent;
        public static readonly List<string> Log = new List<string>();

        public void Play(string name, object owner, float now)
        {
            var def = AnimLib.Scenario(name);
            if (def == null) { Debug.LogWarning("Unknown scenario " + name); return; }
            Stop(owner, name);
            var clip = AnimLib.Clip(def.anim);
            float len = clip != null ? clip.length / Mathf.Max(0.01f, def.speed) : 0f;
            if (def.events != null) foreach (var e in def.events) len = Mathf.Max(len, e.t);
            running.Add(new Inst { def = def, clip = clip, owner = owner, start = now, len = len });
            Log.Add(name);
            if (Log.Count > 2000) Log.RemoveAt(0);
            Tick(now);
        }

        public void Stop(object owner, string name = null)
        {
            running.RemoveAll(r => r.owner == owner && (name == null || r.def.name == name));
        }

        public bool IsPlaying(object owner, string name)
        {
            foreach (var r in running) if (r.owner == owner && r.def.name == name) return true;
            return false;
        }

        public void Tick(float now)
        {
            for (int i = running.Count - 1; i >= 0; i--)
            {
                var r = running[i];
                float t = now - r.start;
                var evs = r.def.events;
                while (evs != null && r.next < evs.Length && evs[r.next].t <= t)
                {
                    if (OnEvent != null) OnEvent(evs[r.next], r.owner);
                    r.next++;
                }
                if (t > r.len && (evs == null || r.next >= evs.Length)) running.RemoveAt(i);
            }
        }

        public Pose Sample(object owner, float now)
        {
            var pose = Pose.Identity;
            foreach (var r in running)
                if (r.owner == owner && r.clip != null)
                    pose.Add(AnimLib.Sample(r.clip, (now - r.start) * r.def.speed));
            return pose;
        }

        public void Clear() { running.Clear(); }
        public int Count { get { return running.Count; } }
    }
}
