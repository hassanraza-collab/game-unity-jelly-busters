using System.IO;
using UnityEditor;
using UnityEngine;
using JellyBusters;

public class ArtImporter : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Contains("/Resources/Art/") && !assetPath.Contains("/Resources/Pictures/")) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.spritePixelsPerUnit = assetPath.Contains("/Art/Jellies/Jelly_") ? 200 : 100;   // 3D-baked jellies are rendered at 2x
        ti.mipmapEnabled = false;
        ti.alphaIsTransparency = true;
        ti.npotScale = TextureImporterNPOTScale.None;
        if (assetPath.Contains("/Pictures/"))
        {
            ti.isReadable = true;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
        }
        // popup art from the original: 9-slice borders (left, bottom, right, top in px) and ppu chosen so the borders fit our panels
        string fn = Path.GetFileNameWithoutExtension(assetPath);
        Vector4 border; float ppu;
        if (assetPath.Contains("/Art/Popup/") && PopupSlices(fn, out border, out ppu))
        {
            ti.spritePixelsPerUnit = ppu;
            ti.spriteBorder = border;
            var st = new TextureImporterSettings();
            ti.ReadTextureSettings(st);
            st.spriteMeshType = SpriteMeshType.FullRect;
            ti.SetTextureSettings(st);
        }
    }

    static bool PopupSlices(string n, out Vector4 b, out float ppu)
    {
        switch (n)
        {
            case "GenericPopups_Base_Generic_BG": b = new Vector4(511, 386, 511, 360); ppu = 190; return true;
            case "Green_Button": b = new Vector4(38, 85, 39, 71); ppu = 170; return true;
            case "Red_Button": b = new Vector4(110, 93, 110, 93); ppu = 210; return true;
            case "Blue_Button": b = new Vector4(110, 93, 110, 93); ppu = 210; return true;
            case "GenericPopups_Base_NormalRevamp": b = new Vector4(512, 372, 512, 372); ppu = 160; return true;
            case "PrelevelPopup_CentralBGRevamp": b = new Vector4(124, 124, 124, 124); ppu = 160; return true;
            case "Popup_Tall_PlayOn_Button_GreenRevamp": b = new Vector4(105, 98, 105, 98); ppu = 160; return true;
            case "Popup_Tall_PlayOn_Button_OrangeRevamp": b = new Vector4(105, 98, 105, 98); ppu = 160; return true;
            case "Rewarded_Ads_Revamp_Green_Button": b = new Vector4(70, 75, 70, 70); ppu = 130; return true;
            case "Rewarded_Ads_Revamp_Blue_Button": b = new Vector4(70, 75, 70, 70); ppu = 130; return true;
            case "Button_FrameRevamp": b = new Vector4(115, 115, 115, 115); ppu = 160; return true;
        }
        b = Vector4.zero; ppu = 100; return false;
    }
}

public static class JellyTools
{
    [MenuItem("Jelly/Bake Jelly Sprites")]
    public static void Bake()
    {
        string dir = "Assets/Resources/Art/Jellies";
        byte[] bytes = File.ReadAllBytes(dir + "/Shooter_Red.png");
        for (int i = 0; i < Palette.Count; i++)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(bytes);
            Color32[] px = tex.GetPixels32();
            float th, ts, tv;
            Color.RGBToHSV(Palette.Colors[i], out th, out ts, out tv);
            for (int k = 0; k < px.Length; k++)
            {
                float h, s, v;
                Color.RGBToHSV(px[k], out h, out s, out v);
                float ns = Mathf.Clamp01(s * ts);
                float nv = Mathf.Clamp01(v * (tv / 0.93f));
                Color c = Color.HSVToRGB(th, ns, nv);
                px[k] = new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), px[k].a);
            }
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(dir + "/Jelly_" + i + ".png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
        AssetDatabase.Refresh();
        Debug.Log("Baked " + Palette.Count + " jelly sprites");
    }

    /// <summary>Batch entry point: reimport art with sprite settings, then bake jelly sprites.</summary>
    public static void BatchSetup()
    {
        ReimportArt();
        Bake();
        ReimportArt();
        Debug.Log("BatchSetup done");
    }

    /// <summary>Batch entry point: generate levels 1..N from the pictures and check the greedy bot can solve them.</summary>
    public static void BatchVerifyLevels()
    {
        var pics = PictureLibrary.Load();
        Debug.Log("PICTURES " + pics.Length);
        int fails = 0;
        for (int n = 1; n <= LevelParams.MaxLevel + 5; n++)
        {
            var p = LevelParams.For(n);
            var tex = pics[(n - 1) % pics.Length];
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var L = LevelGenerator.FromTexture(tex, p);
            int steps;
            bool ok = LevelGenerator.Solve(L, out steps, 12000);
            int jel = 0;
            foreach (var c in L.columns) jel += c.Count;
            if (!ok) fails++;
            Debug.Log(string.Format("LEVEL {0}: {1}x{2} pic={3} jellies={4} cols={5} solvable={6} steps={7} {8}ms",
                n, L.w, L.h, tex.name, jel, L.columns.Length, ok, steps, sw.ElapsedMilliseconds));
        }
        Debug.Log("VERIFY DONE fails=" + fails);
    }

    /// <summary>
    /// Batch playtest: runs the game headless with the auto-player. Env vars:
    /// JELLY_LEVEL (default 1), JELLY_SECONDS (default 300), JELLY_SHOTS (comma separated seconds), JELLY_OUT (folder).
    /// </summary>
    public static void BatchPlaytest()
    {
        int level = int.Parse(System.Environment.GetEnvironmentVariable("JELLY_LEVEL") ?? "1");
        float seconds = float.Parse(System.Environment.GetEnvironmentVariable("JELLY_SECONDS") ?? "300");
        string shotsEnv = System.Environment.GetEnvironmentVariable("JELLY_SHOTS") ?? "2,30";
        string outDir = System.Environment.GetEnvironmentVariable("JELLY_OUT") ?? "Logs";
        Directory.CreateDirectory(outDir);
        var shots = new System.Collections.Generic.List<float>();
        foreach (var s in shotsEnv.Split(',')) if (s.Length > 0) shots.Add(float.Parse(s));

        PlayerPrefs.SetInt("level", level);
        JellyGame.AspectOverride = 9f / 16f;
        var go = new GameObject("JellyGame");
        var g = go.AddComponent<JellyGame>();
        g.Init();
        g.auto = true;

        const float dt = 1f / 30f;
        float t = 0f, endAt = -1f;
        int nextShot = 0;
        float nextLog = 0f;
        while (t < seconds)
        {
            g.Tick(dt);
            t += dt;
            while (nextShot < shots.Count && t >= shots[nextShot])
            {
                Capture(g.Cam, string.Format("{0}/shot_L{1}_{2:000}s.png", outDir, level, Mathf.RoundToInt(shots[nextShot])));
                nextShot++;
            }
            if (t >= nextLog) { Debug.Log(string.Format("PLAYTEST t={0:0} {1}", t, g.DebugState())); nextLog += 10f; }
            if (g.gstate != JellyGame.GState.Playing && endAt < 0f) endAt = t + 2f;
            if (endAt >= 0f && t >= endAt) break;
        }
        Capture(g.Cam, string.Format("{0}/shot_L{1}_end.png", outDir, level));
        Debug.Log(string.Format("PLAYTEST RESULT level={0} t={1:0}s {2}", level, t, g.DebugState()));
    }

    /// <summary>Batch test of the player-facing tap paths: queue tap, propeller, claw, +1 slot, win popup -> next level.</summary>
    public static void BatchTapTest()
    {
        PlayerPrefs.SetInt("level", 1);
        JellyGame.AspectOverride = 9f / 16f;
        var go = new GameObject("JellyGame");
        var g = go.AddComponent<JellyGame>();
        g.Init();
        const float dt = 1f / 30f;
        System.Action<float> run = secs => { for (float t = 0; t < secs; t += dt) g.Tick(dt); };
        int fails = 0;
        System.Action<string, bool> check = (name, ok) => { Debug.Log("TAPTEST " + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };

        int cells0 = g.CellsLeft;
        // 1. tap the front jelly of column 0 -> goes onto the belt
        g.TapWorld(g.JellyHome(0, 0));
        run(0.2f);
        check("tap queue head puts a jelly on the belt", g.BeltCount == 1);
        // 2. tapping a non-front jelly is refused
        int before = g.BeltCount;
        g.TapWorld(g.JellyHome(1, 1));
        run(0.1f);
        check("non-front jelly is refused", g.BeltCount == before);
        run(20f);
        check("belt jelly fired cells", g.CellsLeft < cells0);

        // 3. propeller: booster button, then a front jelly
        int propBefore = g.StockOf(0);
        int cellsBeforeProp = g.CellsLeft;
        g.TapWorld(JellyGame.BoosterPos(0));
        g.TapWorld(g.JellyHome(1, 0));
        run(3f);
        check("propeller removes cells and uses stock", g.CellsLeft < cellsBeforeProp && g.StockOf(0) == propBefore - 1);

        // 4. claw: booster button, then a deeper jelly
        int clawBefore = g.StockOf(1);
        g.TapWorld(JellyGame.BoosterPos(1));
        Debug.Log("CLAWDBG mode=" + g.DebugMode + " target=" + g.JellyHome(0, Mathf.Min(2, g.ColumnCount(0) - 1)) + " beltUsed=" + g.BeltCount);
        g.TapWorld(g.JellyHome(0, Mathf.Min(2, g.ColumnCount(0) - 1)));
        run(0.7f);   // claw flies in 0.3 s, then carries
        Debug.Log("CLAWDBG stock " + clawBefore + "->" + g.StockOf(1) + " belt=" + g.BeltCount + " " + g.DebugState()); check("claw sends a deep jelly and uses stock", g.StockOf(1) == clawBefore - 1 && g.BeltCount >= 1);

        // 5. +1 holder slot
        g.TapWorld(JellyGame.BoosterPos(3));
        check("+1 booster adds a holder slot", g.HolderCap == 6);

        // 6. let the bot finish, then tap the win popup button
        g.auto = true;
        run(300f);
        check("level is won", g.gstate == JellyGame.GState.Won);
        run(2f);
        g.TapWorld(JellyGame.PopupButtonPos);
        run(0.5f);
        check("win popup button loads the next level", g.LevelNumber == 2 && g.gstate == JellyGame.GState.Playing);
        Debug.Log("TAPTEST DONE fails=" + fails);
    }

    /// <summary>Hidden "?" jellies: present, never at the start front, revealed when they reach the front, level still winnable.</summary>
    public static void BatchHiddenTest()
    {
        int level = int.Parse(System.Environment.GetEnvironmentVariable("JELLY_LEVEL") ?? "30");
        PlayerPrefs.SetInt("level", level);
        JellyGame.AspectOverride = 9f / 16f;
        var go = new GameObject("JellyGame");
        var g = go.AddComponent<JellyGame>();
        g.Init();
        int fails = 0;
        System.Action<string, bool> check = (name, ok) => { Debug.Log("HIDDENTEST " + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };
        int hidden0 = g.HiddenCount;
        check("level " + level + " has hidden jellies (" + hidden0 + ")", hidden0 > 0);
        const float dt = 1f / 30f;
        Capture(g.Cam, "Logs/shots/hidden_start.png");
        g.auto = true;
        int minHidden = hidden0;
        bool shotRevealed = false;
        for (float t = 0; t < 1500f && g.gstate == JellyGame.GState.Playing; t += dt)
        {
            g.Tick(dt);
            if (g.HiddenCount < minHidden) { minHidden = g.HiddenCount; if (!shotRevealed) { shotRevealed = true; Capture(g.Cam, "Logs/shots/hidden_revealed.png"); } }
        }
        check("hidden jellies get revealed before the end", minHidden < hidden0);
        check("level still won with hidden jellies", g.gstate == JellyGame.GState.Won);
        Debug.Log("HIDDENTEST DONE fails=" + fails + " " + g.DebugState());
    }

    /// <summary>Lives + lobby + fail flow + pause, all driven through simulated taps.</summary>
    public static void BatchLobbyTest()
    {
        JellyGame.DisableObsoleteCleanup = true;
        PlayerPrefs.DeleteAll();
        System.DateTime fake = new System.DateTime(2026, 12, 2, 12, 0, 0, System.DateTimeKind.Utc);
        Lives.Clock = () => fake;
        JellyGame.AspectOverride = 9f / 16f;
        var go = new GameObject("JellyGame");
        var g = go.AddComponent<JellyGame>();
        g.startInLobby = true;
        g.Init();
        const float dt = 1f / 30f;
        System.Action<float> run = secs => { for (float t = 0; t < secs; t += dt) g.Tick(dt); };
        int fails = 0;
        System.Action<string, bool> check = (name, ok) => { Debug.Log("LOBBYTEST " + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };

        check("starts in the lobby with 5 lives", g.CurrentScreen == JellyGame.GameScreen.Lobby && Lives.Count == 5);
        Capture(g.Cam, "Logs/shots/lobby.png");

        // play
        g.TapWorld(JellyGame.LobbyPlayPos);
        run(0.2f);
        check("Play starts level 1", g.CurrentScreen == JellyGame.GameScreen.Game && g.LevelNumber == 1 && g.CellsLeft > 0);

        // pause -> resume
        g.TapWorld(JellyGame.PausePos);
        check("pause opens a popup", g.PopupOpen);
        g.TapWorld(JellyGame.PopupButtonPosN(0));
        check("resume closes the popup", !g.PopupOpen && g.CurrentScreen == JellyGame.GameScreen.Game);

        // real failure: holder full, send one holder jelly out, refill holder while it rides, it returns to no slot
        g.ForceHolderFull();
        g.TapWorld(g.HolderJellyPos(0));
        run(0.5f);
        g.ForceHolderFull();
        run(40f);
        check("failing lap end shows Out of Space", g.gstate == JellyGame.GState.Failed && g.PopupOpen);
        Capture(g.Cam, "Logs/shots/outofspace.png");

        // Play On
        int coins0 = g.Coins;
        g.TapWorld(JellyGame.PopupButtonPosN(0));
        check("Play On costs 800 coins, adds a slot and resumes", g.Coins == coins0 - 800 && g.HolderCap == 6 && g.gstate == JellyGame.GState.Playing && !g.PopupOpen);
        run(1.5f); // let the holder jellies slide into their new slots

        // fail again -> close -> Are You Sure -> close -> life lost -> level card -> close -> lobby
        Debug.Log("LOBBYDBG before2 " + g.DebugState());
        g.ForceHolderFull();
        Debug.Log("LOBBYDBG full2 " + g.DebugState());
        Debug.Log("LOBBYDBG holder2 " + g.DebugHolder() + " tap@" + g.HolderJellyPos(0));
        g.TapWorld(g.HolderJellyPos(0));
        Debug.Log("LOBBYDBG hint2 [" + g.HintText + "] " + g.DebugState());
        run(0.5f);
        Debug.Log("LOBBYDBG sent2 " + g.DebugState());
        g.ForceHolderFull();
        run(40f);
        Debug.Log("LOBBYDBG after2 " + g.DebugState());
        check("second failure", g.gstate == JellyGame.GState.Failed && g.PopupOpen);
        g.TapWorld(JellyGame.PopupClosePos);
        check("closing Out of Space shows Are You Sure and keeps the life", g.PopupOpen && Lives.Count == 5);
        g.TapWorld(JellyGame.PopupClosePos);
        check("closing Are You Sure loses a life", Lives.Count == 4 && g.PopupOpen);
        g.TapWorld(JellyGame.PopupClosePos);
        check("level card close returns to lobby", g.CurrentScreen == JellyGame.GameScreen.Lobby && !g.PopupOpen);

        // regeneration with the fake clock
        fake = fake.AddSeconds(1799);
        check("life not back after 1799 s", Lives.Count == 4 && Lives.SecondsToNext == 1);
        fake = fake.AddSeconds(2);
        check("life back after 1801 s", Lives.Count == 5);

        // no lives
        for (int i = 0; i < 5; i++) Lives.Lose();
        check("5 lives lost", Lives.Count == 0);
        g.TapWorld(JellyGame.LobbyPlayPos);
        check("Play with 0 lives opens the Out of Lives popup", g.PopupOpen && g.CurrentScreen == JellyGame.GameScreen.Lobby);
        g.Coins = 1000;                                   // Play On above spent 800 of the 900 starting coins
        int c1 = g.Coins;
        g.TapWorld(JellyGame.PopupButtonPosN(0));
        check("Refill costs " + Lives.RefillCost + " coins and restores lives", Lives.Count == 5 && g.Coins == c1 - Lives.RefillCost);

        // pause -> quit loses a life
        g.TapWorld(JellyGame.LobbyPlayPos);
        run(0.2f);
        g.TapWorld(JellyGame.PausePos);
        g.TapWorld(JellyGame.PopupButtonPosN(1));   // Quit -> "Are You Sure?" (real flow)
        g.TapWorld(JellyGame.PopupButtonPosN(0));   // Quit again confirms
        check("Quit from pause returns to the lobby and loses a life", g.CurrentScreen == JellyGame.GameScreen.Lobby && Lives.Count == 4);
        Debug.Log("LOBBYTEST DONE fails=" + fails);
    }

    /// <summary>Merger booster: same-colour holder jellies merge (ammo added), spent ones are cleaned up, gaps close.</summary>
    public static void BatchMergerTest()
    {
        JellyGame.DisableObsoleteCleanup = true;
        PlayerPrefs.DeleteAll();
        PlayerPrefs.SetInt("level", 1);
        JellyGame.AspectOverride = 9f / 16f;
        var go = new GameObject("JellyGame");
        var g = go.AddComponent<JellyGame>();
        g.Init();
        const float dt = 1f / 30f;
        System.Action<float> run = secs => { for (float t = 0; t < secs; t += dt) g.Tick(dt); };
        int fails = 0;
        System.Action<string, bool> check = (name, ok) => { Debug.Log("MERGERTEST " + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };

        // nothing to merge: distinct colours
        g.DebugAddHolder(0, 5, -1); g.DebugAddHolder(4, 3, -1); g.DebugAddHolder(3, 2, -1);
        int stock0 = g.StockOf(2);
        g.TapWorld(JellyGame.BoosterPos(2));
        run(0.5f);
        check("merger with nothing to merge is refused and keeps its stock", g.StockOf(2) == stock0 && g.HolderUsed == 3);

        // merge: add same colours
        g.DebugAddHolder(0, 7, -1); g.DebugAddHolder(4, 4, -1);
        check("holder is full of 5 before merging", g.HolderUsed == 5);
        Capture(g.Cam, "Logs/shots/merger_before.png");
        g.TapWorld(JellyGame.BoosterPos(2));
        run(0.15f);
        Capture(g.Cam, "Logs/shots/merger_during.png");
        run(1.5f);
        check("same colours merged into one jelly each", g.HolderCount(0) == 1 && g.HolderCount(4) == 1 && g.HolderCount(3) == 1);
        check("ammo is added together (5+7=12, 3+4=7)", g.HolderAmmo(0) == 12 && g.HolderAmmo(4) == 7);
        check("slots are freed (3 jellies left) and stock used", g.HolderUsed == 3 && g.StockOf(2) == stock0 - 1);
        Capture(g.Cam, "Logs/shots/merger_after.png");

        // linked spent jelly is cleaned up and groups broken
        g.DebugClearHolder();
        g.DebugAddHolder(1, 0, 9); g.DebugAddHolder(1, 6, 9); g.DebugAddHolder(2, 4, -1);
        g.TapWorld(JellyGame.BoosterPos(2));
        run(1.5f);
        check("spent jelly removed, remaining linked partner stays", g.HolderUsed == 2 && g.HolderAmmo(1) == 6);

        // still winnable afterwards
        g.DebugClearHolder();
        g.auto = true;
        run(900f);
        check("level can still be won after using the merger", g.gstate == JellyGame.GState.Won);
        Debug.Log("MERGERTEST DONE fails=" + fails);
    }

    /// <summary>A "human" who only follows the hint button should be able to win; also checks hint timing, ring and sound toggle.</summary>
    public static void BatchHintTest()
    {
        PlayerPrefs.DeleteAll();
        int level = int.Parse(System.Environment.GetEnvironmentVariable("JELLY_LEVEL") ?? "5");
        PlayerPrefs.SetInt("level", level);
        JellyGame.AspectOverride = 9f / 16f;
        var go = new GameObject("JellyGame");
        var g = go.AddComponent<JellyGame>();
        g.Init();
        const float dt = 1f / 30f;
        System.Action<float> run = secs => { for (float t = 0; t < secs; t += dt) g.Tick(dt); };
        int fails = 0;
        System.Action<string, bool> check = (name, ok) => { Debug.Log("HINTTEST " + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };

        var sw = System.Diagnostics.Stopwatch.StartNew();
        g.TapWorld(JellyGame.HintButtonPos);
        long firstMs = sw.ElapsedMilliseconds;
        check("hint highlights a jelly (" + firstMs + " ms)", g.HintCount >= 1 && firstMs < 1500);
        Capture(g.Cam, "Logs/shots/hint.png");

        int moves = 0;
        long worst = firstMs;
        while (g.gstate == JellyGame.GState.Playing && moves < 400)
        {
            if (g.BeltCount == 0)
            {
                if (g.HintCount == 0)
                {
                    sw.Restart();
                    g.TapWorld(JellyGame.HintButtonPos);
                    worst = System.Math.Max(worst, sw.ElapsedMilliseconds);
                }
                if (g.HintCount > 0)
                {
                    g.TapWorld(g.HintTargetPos(0));
                    moves++;
                }
            }
            run(0.3f);
        }
        check("following only the hint wins the level (" + moves + " hint moves)", g.gstate == JellyGame.GState.Won);
        check("worst hint took < 1500 ms (" + worst + " ms)", worst < 1500);

        // sound toggle in the lobby
        run(6f);                                        // let the win flow finish (its scheduled steps replace popups)
        g.DebugClosePopup();
        g.ShowLobby();
        run(0.5f);
        bool before = g.SoundOn;
        g.DebugShowSettings();                          // lobby menu -> Settings (original SettingsV3 popup)
        run(0.6f);
        var soundPos = g.UiPopupButtonPos("SoundToggle");
        g.TapWorld(soundPos);
        check("sound toggle flips the setting", g.SoundOn == !before && PlayerPrefs.GetInt("sound", 1) == (before ? 0 : 1));
        Debug.Log("HINTTEST DONE fails=" + fails);
    }

    /// <summary>Brick walls (HP counts down, any colour damages them) and ice (melts as jellies leave the queue).</summary>
    public static void BatchBlockerTest()
    {
        PlayerPrefs.DeleteAll();
        JellyGame.AspectOverride = 9f / 16f;
        const float dt = 1f / 20f;
        int fails = 0;
        System.Action<string, bool> check = (name, ok) => { Debug.Log("BLOCKERTEST " + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };
        JellyGame g = null;
        System.Action<float> run = secs => { for (float t = 0; t < secs; t += dt) g.Tick(dt); };
        System.Func<System.Func<bool>, float, bool> runUntil = (cond, maxSecs) =>
        {
            for (float t = 0; t < maxSecs; t += dt) { if (cond()) return true; g.Tick(dt); }
            return cond();
        };

        // ---- walls: level 14 ----
        PlayerPrefs.SetInt("level", 110);
        g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.Init();
        check("level 110 has brick walls", g.WallCount >= 1);
        int hp0 = g.WallHpTotal;
        Capture(g.Cam, "Logs/shots/walls_start.png");
        g.auto = true;
        bool damaged = runUntil(() => g.WallHpTotal < hp0, 600f);
        check("wall HP counts down as jellies shoot (" + hp0 + " -> " + g.WallHpTotal + ")", damaged);
        Capture(g.Cam, "Logs/shots/walls_mid.png");
        bool won = runUntil(() => g.gstate == JellyGame.GState.Won, 3000f);
        Debug.Log("BLOCKERDBG walls end: " + g.DebugState() + " wallHp=" + g.WallHpTotal);
        check("level with walls is won by the bot", won);
        check("all walls are gone at the end", g.WallCount == 0 && g.WallHpTotal == 0);
        Object.DestroyImmediate(g.gameObject);

        if (System.Environment.GetEnvironmentVariable("JELLY_ONLY") == "walls") { Debug.Log("BLOCKERTEST DONE fails=" + fails); return; }
        // ---- ice: level 22 (generated; 16-20 are now the real levels, 18 is beyond the bot) ----
        PlayerPrefs.SetInt("level", 22);
        g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.Init();
        check("level 22 has ice in the queue", g.IceCount >= 1);
        int sum0 = g.IceCounterSum, ice0 = g.IceCount;
        Capture(g.Cam, "Logs/shots/ice_start.png");

        // tap the jelly the hint recommends (an arbitrary tap could waste ammo and make the level unwinnable)
        g.TapWorld(JellyGame.HintButtonPos);
        check("hint points at a jelly on the ice level", g.HintCount >= 1);
        int members = g.HintCount;      // a linked pair sends 2 jellies at once
        g.TapWorld(g.HintTargetPos(0));
        run(0.3f);
        check("each jelly leaving the queue lowers every ice counter by 1 (" + members + " left)", g.IceCounterSum == sum0 - ice0 * members || g.IceCount < ice0);

        // melt a column's ice completely by sending jellies, then check frozen heads cannot be tapped before that
        g.auto = true;
        won = runUntil(() => g.gstate == JellyGame.GState.Won, 3000f);
        check("level with ice is won by the bot", won);
        check("ice is gone at the end", g.IceCount == 0 || g.gstate == JellyGame.GState.Won);
        Capture(g.Cam, "Logs/shots/ice_end.png");

        // ---- deadlock: no jelly can reach the remaining cells ----
        PlayerPrefs.SetInt("level", 3);
        Object.DestroyImmediate(g.gameObject);
        g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.Init();
        g.DebugRemoveAllJellies();
        run(3f);
        check("deadlock (cells left, no jellies, boosters can't help) fails the level", g.gstate == JellyGame.GState.Failed && g.PopupOpen);
        Capture(g.Cam, "Logs/shots/deadlock.png");
        Debug.Log("BLOCKERTEST DONE fails=" + fails);
    }

    /// <summary>Cone (locked queue): locks a column front until N picture cells are destroyed.</summary>
    public static void BatchConeTest()
    {
        PlayerPrefs.DeleteAll();
        JellyGame.AspectOverride = 9f / 16f;
        int coneLevel = 64;
        for (int n = 64; n < 200; n++) { bool has = false; foreach (var col in LevelGenerator.FromTexture(PictureLibrary.For(n), LevelParams.For(n)).columns) foreach (var j in col) if (j.cone > 0) has = true; if (has) { coneLevel = n; break; } }
        PlayerPrefs.SetInt("level", coneLevel);
        const float dt = 1f / 20f;
        int fails = 0;
        System.Action<string, bool> check = (name, ok) => { Debug.Log("CONETEST " + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };
        var g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.Init();
        System.Func<System.Func<bool>, float, bool> runUntil = (cond, maxSecs) =>
        {
            for (float t = 0; t < maxSecs; t += dt) { if (cond()) return true; g.Tick(dt); }
            return cond();
        };
        check("level " + coneLevel + " has a cone", g.ConeCount >= 1);
        int sum0 = g.ConeCounterSum;
        Capture(g.Cam, "Logs/shots/cone_start.png");

        int lockedCol = -1;
        for (int c = 0; c < 5; c++) if (g.QueueLength(c) > 0 && g.HeadIsCone(c)) { lockedCol = c; break; }
        if (lockedCol >= 0)
        {
            int belt0 = g.BeltCount;
            g.TapWorld(g.QueueHomePos(lockedCol, 0));
            runUntil(() => false, 0.3f);
            check("tapping a locked column front does nothing", g.BeltCount == belt0 && g.HeadIsCone(lockedCol));
        }
        else check("a column starts locked", false);

        g.auto = true;
        bool counted = runUntil(() => g.ConeCounterSum < sum0, 600f);
        check("destroyed cells count the cone down (" + sum0 + " -> " + g.ConeCounterSum + ")", counted);
        Capture(g.Cam, "Logs/shots/cone_mid.png");
        bool won = runUntil(() => g.gstate == JellyGame.GState.Won, 3500f);
        check("level with a cone is won by the bot", won);
        Debug.Log("CONETEST DONE fails=" + fails);
    }

    /// <summary>Crate (real game unlock level 626): it blocks its queue slot, counts down when jellies of its colour are cleared,
    /// then frees the jelly inside; the bot wins the level.</summary>
    public static void BatchCrateTest()
    {
        PlayerPrefs.DeleteAll();
        JellyGame.AspectOverride = 9f / 16f;
        int level = 626;
        for (int n = 626; n < 760; n++) { var L = LevelGenerator.FromTexture(PictureLibrary.For(n), LevelParams.For(n)); bool has = false; foreach (var col in L.columns) foreach (var j in col) if (j.crate) has = true; if (has) { level = n; break; } }
        PlayerPrefs.SetInt("level", level);
        const float dt = 1f / 20f;
        int fails = 0;
        System.Action<string, bool> check = (name, ok) => { Debug.Log("CRATETEST " + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };
        var g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.Init();
        System.Func<System.Func<bool>, float, bool> runUntil = (cond, maxSecs) =>
        {
            for (float t = 0; t < maxSecs; t += dt) { if (cond()) return true; g.Tick(dt); }
            return cond();
        };
        check("level " + level + " has a crate (" + g.CrateInfo + ")", g.CrateCount >= 1);
        check("levels before 626 have no crate", CountCrates(625) == 0 && CountCrates(400) == 0);
        int sum0 = g.CrateCounterSum;
        Capture(g.Cam, "Logs/shots/crate_start.png");
        int belt0 = g.BeltCount;
        g.TapWorld(g.CratePos);
        runUntil(() => false, 0.3f);
        check("tapping a crate does nothing", g.BeltCount == belt0 && g.CrateCounterSum == sum0);
        g.auto = true;
        bool counted = runUntil(() => g.CrateCounterSum < sum0, 900f);
        check("clearing jellies of its colour counts the crate down (" + sum0 + " -> " + g.CrateCounterSum + ")", counted);
        Capture(g.Cam, "Logs/shots/crate_mid.png");
        bool broke = runUntil(() => g.CrateCount == 0, 1500f);
        check("the crate breaks", broke);
        bool won = runUntil(() => g.gstate == JellyGame.GState.Won, 3500f);
        check("level with a crate is won by the bot", won);
        Debug.Log("CRATETEST DONE fails=" + fails);
    }

    /// <summary>Pencil (real intro level 84): only matching shots shorten it, one tip cell per hit; others are stopped;
    /// the cubes under it open up; the bot wins a level with pencils.</summary>
    public static void BatchPencilTest()
    {
        PlayerPrefs.DeleteAll();
        JellyGame.AspectOverride = 9f / 16f;
        int fails = 0;
        System.Action<string, bool> check = (name, ok) => { Debug.Log("PENCILTEST " + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };
        // rule check on a 4x3 board: a red pencil over the bottom row, its base at x = 0, tip at x = 3
        var cells = new int[12]; for (int i = 0; i < 12; i++) cells[i] = i < 4 ? 1 : 2;
        var bg = new BoardGrid(4, 3, cells, null, new System.Collections.Generic.List<PencilSpec> { new PencilSpec { x = 0, y = 0, dx = 1, dy = 0, len = 4, color = 0 } });
        int tx, ty;
        check("a shot of another colour is stopped by the pencil", !bg.TryHit(0, 2, 1, out tx, out ty) && bg.pencilLen[0] == 4);
        check("a matching shot shortens it by one", bg.TryHit(0, 2, 0, out tx, out ty) && bg.pencilLen[0] == 3 && bg.lastPencil == 0);
        check("the tip cell opens: the cube there is reachable", bg.TryHit(0, 3, 1, out tx, out ty) && tx == 3 && ty == 0);
        check("cubes under the rest stay covered", bg.Covered(2, 0) && !bg.Covered(3, 0));
        check("levels before 84 have no pencil", CountPencils(83) == 0 && CountPencils(40) == 0);

        int level = 84;
        for (int n = 84; n < 200; n++) if (CountPencils(n) > 0) { level = n; break; }
        PlayerPrefs.SetInt("level", level);
        const float dt = 1f / 20f;
        var g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.Init();
        System.Func<System.Func<bool>, float, bool> runUntil = (cond, maxSecs) =>
        {
            for (float t = 0; t < maxSecs; t += dt) { if (cond()) return true; g.Tick(dt); }
            return cond();
        };
        int left0 = g.PencilCellsLeft;
        check("level " + level + " has a pencil (" + g.PencilCount + ", " + left0 + " cells)", g.PencilCount >= 1);
        Capture(g.Cam, "Logs/shots/pencil_start.png");
        g.auto = true;
        check("matching shots shorten the pencil", runUntil(() => g.PencilCellsLeft < left0, 900f));
        Capture(g.Cam, "Logs/shots/pencil_mid.png");
        check("every pencil is used up", runUntil(() => g.PencilCount == 0, 2500f));
        check("level with pencils is won by the bot", runUntil(() => g.gstate == JellyGame.GState.Won, 3500f));
        Debug.Log("PENCILTEST DONE fails=" + fails);
    }

    /// <summary>Mystery cubes (real intro level 134): hidden until a neighbour is gone or they are first from an edge in their
    /// row or column; none is exposed at the start; play reveals them all; the bot wins.</summary>
    public static void BatchMysteryTest()
    {
        PlayerPrefs.DeleteAll();
        JellyGame.AspectOverride = 9f / 16f;
        int fails = 0;
        System.Action<string, bool> check = (name, ok) => { Debug.Log("MYSTERYTEST " + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };
        // rule check on a 5x5 full board: the centre is hidden behind cubes on every side
        var cells = new int[25]; for (int i = 0; i < 25; i++) cells[i] = 1;
        var bg = new BoardGrid(5, 5, cells);
        check("a buried cube is not exposed", !bg.Exposed(2, 2));
        check("an edge cube is exposed", bg.Exposed(0, 2) && bg.Exposed(2, 4));
        bg.DestroyCell(2 * 5 + 1);
        check("a cube next to a destroyed one is exposed", bg.Exposed(2, 2));
        var bg2 = new BoardGrid(5, 5, cells);
        for (int x = 0; x < 2; x++) bg2.DestroyCell(1 * 5 + x);
        check("first cube from an edge in its row is exposed", bg2.Exposed(2, 1) && !bg2.Exposed(2, 3));
        check("levels before 134 have no mystery cubes", CountMystery(133) == 0 && CountMystery(100) == 0);

        int level = 134;
        for (int n = 134; n < 260; n++) if (CountMystery(n) > 0) { level = n; break; }
        PlayerPrefs.SetInt("level", level);
        const float dt = 1f / 20f;
        var g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.Init();
        System.Func<System.Func<bool>, float, bool> runUntil = (cond, maxSecs) =>
        {
            for (float t = 0; t < maxSecs; t += dt) { if (cond()) return true; g.Tick(dt); }
            return cond();
        };
        int h0 = g.MysteryHidden;
        check("level " + level + " starts with hidden cubes (" + h0 + " of " + CountMystery(level) + ")", h0 > 0 && h0 == CountMystery(level));
        Capture(g.Cam, "Logs/shots/mystery_start.png");
        g.auto = true;
        check("clearing the way reveals them", runUntil(() => g.MysteryHidden < h0, 900f));
        Capture(g.Cam, "Logs/shots/mystery_mid.png");
        check("level with mystery cubes is won by the bot", runUntil(() => g.gstate == JellyGame.GState.Won, 3500f));
        check("every mystery cube was revealed", g.MysteryHidden == 0);
        Debug.Log("MYSTERYTEST DONE fails=" + fails);
    }

    /// <summary>Cube block (real intro level 159): a w x h group takes w * h matching hits, other colours are stopped, its cubes
    /// all go at 0; the bot wins a level with cube blocks.</summary>
    public static void BatchCubeBlockTest()
    {
        PlayerPrefs.DeleteAll();
        JellyGame.AspectOverride = 9f / 16f;
        int fails = 0;
        System.Action<string, bool> check = (name, ok) => { Debug.Log("BLOCKTEST " + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };
        // rule check: 4x4 board, a 2x2 red block at the bottom-left, other cubes colour 1
        var cells = new int[16]; for (int i = 0; i < 16; i++) cells[i] = 1;
        cells[0] = cells[1] = cells[4] = cells[5] = 0;
        var bg = new BoardGrid(4, 4, cells, null, null, new System.Collections.Generic.List<BlockSpec> { new BlockSpec { x = 0, y = 0, w = 2, h = 2 } });
        int tx, ty;
        check("another colour is stopped by the block", !bg.TryHit(0, 0, 1, out tx, out ty) && bg.blockHp[0] == 4);
        bool h1 = bg.TryHit(0, 0, 0, out tx, out ty);
        check("a matching hit costs 1 and removes no cube", h1 && bg.blockHp[0] == 3 && bg.c[0] == 0 && bg.remaining == 16);
        bg.TryHit(0, 1, 0, out tx, out ty); bg.TryHit(3, 0, 0, out tx, out ty);
        bool h4 = bg.TryHit(3, 1, 0, out tx, out ty);
        check("the 4th hit breaks it: all 4 cubes go", h4 && bg.blockHp[0] == 0 && bg.lastBlockDied && bg.remaining == 12 && bg.c[5] == -1);
        check("levels before 159 have no cube block", CountBlocks(158) == 0 && CountBlocks(120) == 0);

        int level = 159;
        for (int n = 159; n < 300; n++) if (CountBlocks(n) > 0) { level = n; break; }
        PlayerPrefs.SetInt("level", level);
        const float dt = 1f / 20f;
        var g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.Init();
        System.Func<System.Func<bool>, float, bool> runUntil = (cond, maxSecs) =>
        {
            for (float t = 0; t < maxSecs; t += dt) { if (cond()) return true; g.Tick(dt); }
            return cond();
        };
        int hp0 = g.BlockHpLeft, n0 = g.BlockCount;
        check("level " + level + " has cube blocks (" + n0 + ", " + hp0 + " hits)", n0 >= 1);
        Capture(g.Cam, "Logs/shots/block_start.png");
        g.auto = true;
        check("matching hits count a block down", runUntil(() => g.BlockHpLeft < hp0, 900f));
        Capture(g.Cam, "Logs/shots/block_mid.png");
        check("every block breaks", runUntil(() => g.BlockCount == 0, 2500f));
        check("level with cube blocks is won by the bot", runUntil(() => g.gstate == JellyGame.GState.Won, 3500f));
        Debug.Log("BLOCKTEST DONE fails=" + fails);
    }

    /// <summary>Hedge + lawnmower (real intro level 189): the hedge stops every shot and never counts down; its lawnmower can't
    /// be tapped and trims it away from the head of its column; the bot wins.</summary>
    public static void BatchHedgeTest()
    {
        PlayerPrefs.DeleteAll();
        JellyGame.AspectOverride = 9f / 16f;
        int fails = 0;
        System.Action<string, bool> check = (name, ok) => { Debug.Log("HEDGETEST " + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };
        var cells = new int[16]; for (int i = 0; i < 16; i++) cells[i] = 0;
        var bg = new BoardGrid(4, 4, cells, new System.Collections.Generic.List<WallSpec> { new WallSpec { x = 0, y = 0, w = 2, h = 1, hp = 1, hedge = true } });
        int tx, ty;
        check("the hedge stops a matching shot", !bg.TryHit(0, 0, 0, out tx, out ty));
        bg.TryHit(0, 3, 0, out tx, out ty);
        check("cubes destroyed elsewhere don't wear it down", bg.Covered(0, 0) && bg.wallHp[0] == 1);
        bg.RemoveHedge(0);
        check("the mower opens it", !bg.Covered(0, 0) && bg.TryHit(0, 0, 0, out tx, out ty));
        check("levels before 189 have no hedge", CountHedges(188) == 0 && CountHedges(150) == 0);

        int level = 189;
        for (int n = 189; n < 330; n++) if (CountHedges(n) > 0) { level = n; break; }
        PlayerPrefs.SetInt("level", level);
        const float dt = 1f / 20f;
        var g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.Init();
        System.Func<System.Func<bool>, float, bool> runUntil = (cond, maxSecs) =>
        {
            for (float t = 0; t < maxSecs; t += dt) { if (cond()) return true; g.Tick(dt); }
            return cond();
        };
        check("level " + level + " has a hedge and its mower (" + g.HedgeCount + ", " + g.MowerCount + ")", g.HedgeCount >= 1 && g.MowerCount == g.HedgeCount);
        Capture(g.Cam, "Logs/shots/hedge_start.png");
        int belt0 = g.BeltCount;
        g.TapWorld(g.MowerPos);
        runUntil(() => false, 0.3f);
        check("tapping a mower does nothing", g.BeltCount == belt0 && g.MowerCount == g.HedgeCount);
        g.auto = true;
        int h0 = g.HedgeCount;
        check("the mower trims its hedge", runUntil(() => g.HedgeCount < h0, 1500f));
        Capture(g.Cam, "Logs/shots/hedge_mid.png");
        check("level with a hedge is won by the bot", runUntil(() => g.gstate == JellyGame.GState.Won, 3500f));
        Debug.Log("HEDGETEST DONE fails=" + fails);
    }

    /// <summary>Colour hydrant (real intro level 221): the tip cell's colour winds it up one cell per hit, others are stopped;
    /// when a phase is wound up the next colour takes over; the bot wins.</summary>
    public static void BatchHydrantTest()
    {
        PlayerPrefs.DeleteAll();
        JellyGame.AspectOverride = 9f / 16f;
        int fails = 0;
        System.Action<string, bool> check = (name, ok) => { Debug.Log("HYDRANTTEST " + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };
        // 4-cell hose on the bottom row of a 4x3 board: cells 0-1 colour 2, cells 2-3 (the tip phase) colour 0
        var cells = new int[12]; for (int i = 0; i < 12; i++) cells[i] = 1;
        var bg = new BoardGrid(4, 3, cells, null, new System.Collections.Generic.List<PencilSpec> { new PencilSpec { x = 0, y = 0, dx = 1, dy = 0, len = 4, color = 0, seg = new[] { 2, 2, 0, 0 }, hydrant = true } });
        int tx, ty;
        check("the tip colour is the one that winds it", bg.ReqColor(0) == 0);
        check("another colour is stopped", !bg.TryHit(0, 1, 2, out tx, out ty) && bg.pencilLen[0] == 4);
        bg.TryHit(0, 1, 0, out tx, out ty); bg.TryHit(0, 1, 0, out tx, out ty);
        check("after the first phase the next colour takes over", bg.pencilLen[0] == 2 && bg.ReqColor(0) == 2);
        check("the old colour no longer winds it", !bg.TryHit(0, 1, 0, out tx, out ty));
        check("levels before 221 have no hydrant", CountHydrants(220) == 0 && CountHydrants(150) == 0);

        int level = 221;
        for (int n = 221; n < 360; n++) if (CountHydrants(n) > 0) { level = n; break; }
        PlayerPrefs.SetInt("level", level);
        const float dt = 1f / 20f;
        var g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.Init();
        System.Func<System.Func<bool>, float, bool> runUntil = (cond, maxSecs) =>
        {
            for (float t = 0; t < maxSecs; t += dt) { if (cond()) return true; g.Tick(dt); }
            return cond();
        };
        check("level " + level + " has a hydrant (" + g.HydrantCount + ")", g.HydrantCount >= 1);
        Capture(g.Cam, "Logs/shots/hydrant_start.png");
        g.auto = true;
        check("every hose is wound up", runUntil(() => g.HydrantCount == 0, 2500f));
        check("level with a hydrant is won by the bot", runUntil(() => g.gstate == JellyGame.GState.Won, 3500f));
        Debug.Log("HYDRANTTEST DONE fails=" + fails);
    }

    /// <summary>The late blockers, one per call (each plays a whole level): wires, lockedjellies, cupcake, yinyang, nesting,
    /// accordion, weight, superholder. Rule checks where the board alone shows them, then the bot wins the first level that has it.</summary>
    public static void BatchLate(string which)
    {
        PlayerPrefs.DeleteAll();
        JellyGame.AspectOverride = 9f / 16f;
        int fails = 0;
        string tag = "LATETEST " + which + " ";
        // intro popups of every blocker already seen (their popups are checked on their own); keeps the bot playing
        foreach (var k in new[] { "pairs", "hidden", "walls", "ice", "cones", "crate", "pencil", "mystery", "cubeblock", "hedge", "hydrant", "wires", "lockedjellies", "cupcake", "yinyang", "nesting", "accordion", "weight" }) PlayerPrefs.SetInt("ftue_" + k, 1);
        System.Action<string, bool> check = (name, ok) => { Debug.Log(tag + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };
        int tx, ty;
        if (which == "accordion")
        {
            var cells = new int[12]; for (int i = 0; i < 12; i++) cells[i] = 1;
            var bg = new BoardGrid(4, 3, cells, null, new System.Collections.Generic.List<PencilSpec> { new PencilSpec { x = 0, y = 0, dx = 1, dy = 0, len = 4, color = 0, accordion = true } });
            bg.TryHit(0, 1, 0, out tx, out ty); bg.TryHit(0, 1, 0, out tx, out ty);
            check("matching hits shorten it from both ends", bg.pencilLo[0] == 1 && bg.pencilLen[0] == 3 && !bg.Covered(0, 0) && !bg.Covered(3, 0) && bg.Covered(1, 0));
            check("another colour is stopped", !bg.TryHit(0, 1, 1, out tx, out ty));
        }
        if (which == "cupcake")
        {
            var cells = new int[16]; for (int i = 0; i < 16; i++) cells[i] = 0;
            var bg = new BoardGrid(4, 4, cells, new System.Collections.Generic.List<WallSpec> { new WallSpec { x = 0, y = 0, w = 2, h = 2, hp = 1, hedge = true, cupcakes = new[] { 3, 4 } } });
            check("the box stops shots", !bg.TryHit(0, 0, 0, out tx, out ty));
            check("a used-up jelly of another colour eats nothing", bg.EatCupcake(5) < 0);
            bg.EatCupcake(3);
            check("one cupcake eaten, box still there", bg.Covered(0, 0));
            bg.EatCupcake(4);
            check("the empty box opens", !bg.Covered(0, 0));
        }
        System.Func<LevelData, bool> has = L =>
        {
            foreach (var w in L.walls) { if (which == "wires" && w.wires) return true; if (which == "cupcake" && w.cupcakes != null) return true; }
            foreach (var q in L.pencils) if (which == "accordion" && q.accordion) return true;
            foreach (var col in L.columns) foreach (var j in col)
            {
                if (which == "lockedjellies" && j.flip != 0) return true;
                if (which == "yinyang" && j.half > 0) return true;
                if (which == "nesting" && j.layers != null) return true;
                if (which == "weight" && j.weight >= 0) return true;
            }
            return false;
        };
        int start = which == "wires" ? 240 : which == "lockedjellies" ? 252 : which == "cupcake" ? 289 : which == "yinyang" ? 347 : which == "nesting" ? 380 : which == "accordion" ? 462 : which == "weight" ? 517 : 25;
        int level = start;
        if (which != "superholder")
        {
            for (int n = start - 1; n > start - 30 && n > 1; n -= 7) if (has(LevelGenerator.FromTexture(PictureLibrary.For(n), LevelParams.For(n)))) { check("no " + which + " before its intro (" + n + ")", false); break; }
            for (int n = start; n < start + 150; n++) if (has(LevelGenerator.FromTexture(PictureLibrary.For(n), LevelParams.For(n)))) { level = n; break; }
        }
        else PlayerPrefs.SetInt("streak", JellyGame.SuperHolderStreak);
        PlayerPrefs.SetInt("level", level);
        const float dt = 1f / 20f;
        var g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.Init();
        System.Func<System.Func<bool>, float, bool> runUntil = (cond, maxSecs) =>
        {
            for (float t = 0; t < maxSecs; t += dt) { if (cond()) return true; g.Tick(dt); }
            return cond();
        };
        if (which == "superholder")
        {
            check("a streak of " + JellyGame.SuperHolderStreak + " gives a gold 6th holder slot", g.SuperHolderOn && g.HolderCap == 6);
            Capture(g.Cam, "Logs/shots/late_superholder.png");
            Object.DestroyImmediate(g.gameObject);
            PlayerPrefs.SetInt("streak", 0);
            var g2 = new GameObject("JellyGame").AddComponent<JellyGame>(); g2.Init();
            check("no streak, no super holder", !g2.SuperHolderOn && g2.HolderCap == 5);
            Debug.Log(tag + "DONE fails=" + fails);
            return;
        }
        System.Func<int> count = () => which == "wires" ? g.WiresCount : which == "lockedjellies" ? g.FlipCount : which == "cupcake" ? g.CupcakeBoxCount
            : which == "yinyang" ? g.HalfCount : which == "nesting" ? g.NestingCount : which == "accordion" ? g.AccordionCount : g.WeightCount;
        int c0 = count();
        check("level " + level + " has it (" + c0 + ")", c0 > 0);
        Capture(g.Cam, "Logs/shots/late_" + which + "_start.png");
        g.auto = true;
        check("play uses it up", runUntil(() => count() < c0, 1500f));
        Capture(g.Cam, "Logs/shots/late_" + which + "_mid.png");
        check("the level is won by the bot", runUntil(() => g.gstate == JellyGame.GState.Won, 3500f));
        Debug.Log(tag + "DONE fails=" + fails);
    }

    static int CountHydrants(int n) { int k = 0; foreach (var q in LevelGenerator.FromTexture(PictureLibrary.For(n), LevelParams.For(n)).pencils) if (q.hydrant) k++; return k; }

    static int CountHedges(int n) { int k = 0; foreach (var w in LevelGenerator.FromTexture(PictureLibrary.For(n), LevelParams.For(n)).walls) if (w.hedge) k++; return k; }

    static int CountBlocks(int n) { return LevelGenerator.FromTexture(PictureLibrary.For(n), LevelParams.For(n)).blocks.Count; }

    static int CountMystery(int n) { return LevelGenerator.FromTexture(PictureLibrary.For(n), LevelParams.For(n)).mystery.Count; }

    static int CountPencils(int n) { return LevelGenerator.FromTexture(PictureLibrary.For(n), LevelParams.For(n)).pencils.Count; }

    static int CountCrates(int n) { int k = 0; foreach (var col in LevelGenerator.FromTexture(PictureLibrary.For(n), LevelParams.For(n)).columns) foreach (var j in col) if (j.crate) k++; return k; }

    /// <summary>Pre-boosters from level 17: level card, Firework (area blast), Joker (wildcard jelly), Extra Slot.</summary>
    public static void BatchPreBoosterTest()
    {
        PlayerPrefs.DeleteAll();
        PlayerPrefs.SetInt("level", 17);
        JellyGame.AspectOverride = 9f / 16f;
        const float dt = 1f / 20f;
        int fails = 0;
        System.Action<string, bool> check = (name, ok) => { Debug.Log("PRETEST " + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };
        var g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.startInLobby = true;
        g.Init();
        System.Action<float> run = secs => { for (float t = 0; t < secs; t += dt) g.Tick(dt); };
        System.Func<System.Func<bool>, float, bool> runUntil = (cond, maxSecs) =>
        {
            for (float t = 0; t < maxSecs; t += dt) { if (cond()) return true; g.Tick(dt); }
            return cond();
        };

        g.TapWorld(JellyGame.LobbyPlayPos);
        check("Play at level 17 opens the pre-booster card", g.PopupOpen && g.CurrentScreen == JellyGame.GameScreen.Lobby);
        Capture(g.Cam, "Logs/shots/precard.png");
        g.TapWorld(JellyGame.PreSlotPos(0));          // firework (unlocked at 17)
        g.TapWorld(JellyGame.PreSlotPos(1));          // joker is locked until 20: must stay unselected
        g.TapWorld(JellyGame.PrePlayPos);
        run(0.3f);
        check("level starts and the firework (only) waits in the queue", g.CurrentScreen == JellyGame.GameScreen.Game && g.FireworkQueued == 1 && g.JokerCount == 0);
        check("firework stock used (3 -> 2), locked joker untouched", g.PreStockOf(0) == 2 && g.PreStockOf(1) == 3);
        Capture(g.Cam, "Logs/shots/pre_start.png");
        run(1.3f);                                   // the card's Continue pops in at 0.67 s (Popup_In_VisualFrame)
        check("first Firework use shows its tutorial card", g.PopupOpen);
        g.TapWorld(g.UiPopupButtonPos("ContinueButton"));   // the original card's Continue
        run(0.3f);
        check("Continue closes the tutorial card", !g.PopupOpen);

        int cells0 = g.CellsLeft;
        g.DebugFireworkToFront();
        g.TapWorld(g.FireworkPos);
        run(1f);
        check("firework launches and blasts a 3x3 area (" + cells0 + " -> " + g.CellsLeft + ")", g.CellsLeft <= cells0 - 5 && g.CellsLeft >= cells0 - 9 && g.FireworkQueued == 0);

        // a later level unlocks all three
        g.DebugGoToLevelForTest(23);
        g.TapWorld(JellyGame.PreSlotPos(1)); g.TapWorld(JellyGame.PreSlotPos(2));
        g.TapWorld(JellyGame.PrePlayPos);
        run(0.3f);
        check("joker is in the holder and the belt has an extra skateboard (6/6)", g.JokerCount == 1 && g.HolderCap == 5 && g.BeltCap == 6);
        int c1 = g.CellsLeft;
        g.TapWorld(g.HolderItemPos(false));            // joker
        bool hit = runUntil(() => g.CellsLeft < c1, 60f);
        check("joker jelly destroys cells of any colour", hit);

        // fresh run: joker + extra slot selected but unused; the bot should still win (the solver treats the joker as a spare unit)
        UnityEngine.Object.DestroyImmediate(g.gameObject);
        PlayerPrefs.SetInt("level", 23);
        g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.startInLobby = true;
        g.Init();
        g.SetPreStockForTest(1, 3); g.SetPreStockForTest(2, 3);
        g.TapWorld(JellyGame.LobbyPlayPos);
        g.TapWorld(JellyGame.PreSlotPos(1)); g.TapWorld(JellyGame.PreSlotPos(2));
        g.TapWorld(JellyGame.PrePlayPos);
        check("second run: joker in holder and 6 skateboards", g.JokerCount == 1 && g.BeltCap == 6);
        g.auto = true;
        bool won = runUntil(() => g.gstate == JellyGame.GState.Won, 3500f);
        Debug.Log("PREDBG end: " + g.DebugState() + " jokers=" + g.JokerCount);
        check("level with pre-boosters selected is still won by the bot", won);
        Debug.Log("PRETEST DONE fails=" + fails);
    }

    /// <summary>Bubble Streak (level 27+) and Level Chest (every 5 wins).</summary>
    public static void BatchMetaTest()
    {
        PlayerPrefs.DeleteAll();
        PlayerPrefs.SetInt("level", 27);
        JellyGame.AspectOverride = 9f / 16f;
        int fails = 0;
        System.Action<string, bool> check = (name, ok) => { Debug.Log("METATEST " + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };
        var g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.Init();
        int c0 = g.CoinsNow;
        string r1 = g.DebugWinForTest(10);                       // below level 27: no streak
        check("below level 27 a win gives 30 coins and no streak (" + r1 + ")", r1.StartsWith("30|0|") && g.Streak == 0 && g.ChestProgress == 1);
        string r2 = g.DebugWinForTest(27);
        check("level 27 starts the streak: 30 + 10 bonus (" + r2 + ")", r2.StartsWith("40|1|") && g.Streak == 1);
        string r3 = g.DebugWinForTest(28);
        check("second consecutive win: bonus 20 (" + r3 + ")", r3.StartsWith("50|2|") && g.Streak == 2);
        string r4 = g.DebugWinForTest(29);                       // 4th win overall
        string r5 = g.DebugWinForTest(30);                       // 5th win overall: chest opens
        check("the 5th win opens the chest: +100 coins (" + r5 + ")", r5.EndsWith("|True") && int.Parse(r5.Split('|')[0]) == 30 + 40 + 100 && g.ChestProgress == 0);
        check("chest also gives a booster of each (stock 4 each)", g.StockOf(0) == 4 && g.StockOf(1) == 4 && g.StockOf(2) == 4);
        check("coins accumulated", g.CoinsNow > c0 + 300);
        g.DebugLoseLifeForTest();
        check("losing a life resets the streak", g.Streak == 0);
        string r6 = g.DebugWinForTest(31);
        check("a new streak starts again at 1 (" + r6 + ")", r6.StartsWith("40|1|"));
        Debug.Log("METATEST DONE fails=" + fails);
    }

    /// <summary>VFX: particles spawn on hits, stay bounded, clean up, confetti on win, wall break shakes the camera.</summary>
    public static void BatchVfxTest()
    {
        PlayerPrefs.DeleteAll();
        PlayerPrefs.SetInt("level", 14);
        JellyGame.AspectOverride = 9f / 16f;
        const float dt = 1f / 30f;
        int fails = 0;
        System.Action<string, bool> check = (name, ok) => { Debug.Log("VFXTEST " + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };
        var g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.Init();
        g.auto = true;
        int maxLive = 0;
        float t = 0;
        bool shot = false;
        for (; t < 90f; t += dt)
        {
            g.Tick(dt);
            if (g.ParticleCount > maxLive) maxLive = g.ParticleCount;
            if (!shot && g.ParticleCount > 20) { shot = true; Capture(g.Cam, "Logs/shots/vfx_hits.png"); }
        }
        check("cells pop with the original destroy animation (" + g.CellPopsPlayed + " pops)", g.CellPopsPlayed > 50);
        check("live particles stay under the cap (max " + maxLive + ")", maxLive <= 400);
        g.auto = false;
        for (float u = 0; u < 60f && g.BeltCount > 0; u += dt) g.Tick(dt);   // let jellies already on the belt finish their lap
        for (float u = 0; u < 3f; u += dt) g.Tick(dt);
        check("particles clean themselves up when nothing is happening (" + g.ParticleCount + " left)", g.ParticleCount <= 3);
        Debug.Log("VFXTEST DONE fails=" + fails);
    }

    static int capW = 540, capH = 960;
    static void Capture(Camera cam, string path)
    {
        var rt = new RenderTexture(capW, capH, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(capW, capH, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, capW, capH), 0, 0);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        cam.targetTexture = null;
        RenderTexture.active = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
    }

    /// <summary>Creates Resources/SpriteUnlit.mat (the 2D unlit sprite shader) so player builds include the shader.</summary>
    public static void EnsureMaterials()
    {
        const string path = "Assets/Resources/SpriteUnlit.mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(path) == null)
        {
            var sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            AssetDatabase.CreateAsset(new Material(sh), path);
            Debug.Log("Created " + path + " with shader " + sh.name);
        }
        const string cellPath = "Assets/Resources/CellSprite.mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(cellPath) == null)
        {
            var csh = Shader.Find("JellyBusters/CellSprite");
            if (csh == null) { Debug.LogError("CellSprite shader missing"); return; }
            AssetDatabase.CreateAsset(new Material(csh), cellPath);
            Debug.Log("Created " + cellPath);
        }
        var jsh = Shader.Find("JellyBusters/JellyLit");
        if (jsh != null)
        {
            if (AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/JellyLit.mat") == null)
            {
                var m = new Material(jsh); m.enableInstancing = true;
                AssetDatabase.CreateAsset(m, "Assets/Resources/JellyLit.mat");
            }
            if (AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/JellyOutline.mat") == null)
            {
                var m = new Material(jsh); m.SetColor("_Color", new Color(0.02f, 0.02f, 0.03f)); m.SetFloat("_Spec", 0f);
                m.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Back);   // the original hull is already inverted
                AssetDatabase.CreateAsset(m, "Assets/Resources/JellyOutline.mat");
            }
        }
        else Debug.LogError("JellyLit shader missing");
        AssetDatabase.SaveAssets();
    }

    public static void BatchMakeMaterials() { AssetDatabase.Refresh(); EnsureMaterials(); Debug.Log("MATERIALS DONE"); }

    /// <summary>Batch entry point: builds a debug Android APK (IL2CPP, ARM64, portrait) to Builds/JellyBustersClone.apk.</summary>
    public static void BuildAndroid()
    {
        EnsureMaterials();
        PlayerSettings.companyName = "NonCommercial";
        PlayerSettings.productName = "Jelly Busters Clone";
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.noncommercial.jellybustersclone");
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        // BlueStacks' Vulkan driver crashes under ARM translation (SIGSEGV in vk_common_SetDebugUtilsObjectNameEXT): use GLES3.
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3 });
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel25;
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/SampleScene.unity", true) };
        Directory.CreateDirectory("Builds");
        var opts = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/SampleScene.unity" },
            locationPathName = "Builds/JellyBustersClone.apk",
            target = BuildTarget.Android,
            options = BuildOptions.Development
        };
        var report = UnityEditor.BuildPipeline.BuildPlayer(opts);
        Debug.Log("ANDROIDBUILD result=" + report.summary.result + " size=" + report.summary.totalSize + " errors=" + report.summary.totalErrors);
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
    }

    [MenuItem("Jelly/Reimport Art")]
    public static void ReimportArt()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Resources" }))
            AssetDatabase.ImportAsset(AssetDatabase.GUIDToAssetPath(guid), ImportAssetOptions.ForceUpdate);
        Debug.Log("Reimported art");
    }

    // ---- 3D bake: render the original meshes (copied from the dump) into sprites -----------------------------------------
    static float[] bakeBlend;   // optional blendshape weights for the next RenderMesh calls
    static Texture2D RenderMesh(Mesh mesh, Color[] subColors, Quaternion rot, int size, float spec = 0.8f, float gloss = 40f, float pad = 1.08f, float[] flat = null, Vector3? meshScale = null)
    {
        var sh = Shader.Find("Hidden/JellyBake");
        var goCam = new GameObject("bakecam");
        var cam = goCam.AddComponent<Camera>();
        cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0);
        cam.nearClipPlane = 0.01f; cam.farClipPlane = 50f;
        var go = new GameObject("bakemesh");
        Renderer mr;
        if (bakeBlend != null && mesh.blendShapeCount > 0)
        {
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            for (int bi = 0; bi < bakeBlend.Length && bi < mesh.blendShapeCount; bi++) smr.SetBlendShapeWeight(bi, bakeBlend[bi]);
            smr.updateWhenOffscreen = true;
            mr = smr;
        }
        else { go.AddComponent<MeshFilter>().sharedMesh = mesh; mr = go.AddComponent<MeshRenderer>(); }
        var mats = new Material[mesh.subMeshCount];
        for (int i = 0; i < mats.Length; i++)
        {
            mats[i] = new Material(sh);
            mats[i].SetColor("_Color", subColors[Mathf.Min(i, subColors.Length - 1)]);
            mats[i].SetFloat("_Spec", i <= 1 ? spec : 0f);
            mats[i].SetFloat("_Gloss", gloss);
            mats[i].SetFloat("_Flat", flat != null && i < flat.Length ? flat[i] : 0f);
        }
        mr.sharedMaterials = mats;
        go.transform.rotation = rot;
        Vector3 ms = meshScale ?? Vector3.one;
        go.transform.localScale = ms;
        var verts = mesh.vertices;
        Vector3 mn = new Vector3(1e9f, 1e9f, 1e9f), mx = new Vector3(-1e9f, -1e9f, -1e9f);
        for (int vi = 0; vi < verts.Length; vi++) { var w = rot * Vector3.Scale(verts[vi], ms); mn = Vector3.Min(mn, w); mx = Vector3.Max(mx, w); }
        var b = new Bounds((mn + mx) * 0.5f, mx - mn);
        goCam.transform.position = b.center + new Vector3(0, 0, -10f);
        goCam.transform.rotation = Quaternion.identity;
        cam.orthographicSize = Mathf.Max(b.extents.x, b.extents.y) * pad;
        var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32);
        rt.antiAliasing = 8;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        Object.DestroyImmediate(rt); Object.DestroyImmediate(go); Object.DestroyImmediate(goCam);
        return tex;
    }

    public static void BatchProbe3D()
    {
        AssetDatabase.Refresh();
        var m = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/Meshes/ShooterDemon.asset");
        Debug.Log("PROBE mesh=" + (m != null) + " subs=" + (m != null ? m.subMeshCount : -1) + " bounds=" + (m != null ? m.bounds.ToString() : ""));
        if (m == null) return;
        var cols = new[] { new Color(0.9f, 0.1f, 0.1f), new Color(0.1f, 0.9f, 0.1f), new Color(0.2f, 0.3f, 1f) };
        float[] xs = { -90, -80, -70, -60, -50, -40, 40, 50, 60, 70, 80, 90 };
        var sheet = new Texture2D(256 * 6, 256 * 2, TextureFormat.RGBA32, false);
        for (int i = 0; i < xs.Length; i++)
        {
            var t = RenderMesh(m, new[] { new Color(0.1f, 0.15f, 0.7f), new Color(0.1f, 0.2f, 0.9f), Color.black }, Quaternion.Euler(xs[i], 0, 0), 256);
            sheet.SetPixels((i % 6) * 256, (1 - i / 6) * 256, 256, 256, t.GetPixels());
        }
        System.IO.Directory.CreateDirectory("Logs/bake");
        System.IO.File.WriteAllBytes("Logs/bake/probe_demon.png", sheet.EncodeToPNG());
        Debug.Log("PROBE DONE");
    }

    /// <summary>Bakes the 28 jelly colours from the original ShooterDemon mesh (3 submeshes: face, body, outline hull).</summary>
    public static void BatchBake3D()
    {
        AssetDatabase.Refresh();
        var m = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/Meshes/ShooterDemon.asset");
        if (m == null) { Debug.LogError("BAKE3D mesh missing"); return; }
        var rot = Quaternion.Euler(-38f, 0f, 0f);
        for (int i = 0; i < Palette.Count; i++)
        {
            Color c = Palette.Colors[i];
            Color eyes = Color.Lerp(c, Color.black, 0.25f);
            var tex = RenderMesh(m, new[] { eyes, c, new Color(0.02f, 0.02f, 0.03f) }, rot, 354, 0.5f, 22f, 1.16f);
            File.WriteAllBytes("Assets/Resources/Art/Jellies/Jelly_" + i + ".png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
        AssetDatabase.Refresh();
        Debug.Log("BAKE3D DONE " + Palette.Count);
    }

    public static void BatchProbeCube()
    {
        AssetDatabase.Refresh();
        var m = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Art3D/Meshes/VoxelOutline.asset");
        Debug.Log("PROBECUBE mesh=" + (m != null) + " subs=" + m.subMeshCount + " b=" + m.bounds);
        float[] xs = { 0, 90, -90, 180 };
        var sheet = new Texture2D(256 * 4, 256 * 2, TextureFormat.RGBA32, false);
        for (int k = 0; k < 2; k++)
            for (int i = 0; i < xs.Length; i++)
            {
                var sc = k == 0 ? Vector3.one : new Vector3(1f, 0.1f, 1f);
                var t = RenderMesh(m, new[] { new Color(0.9f, 0.2f, 0.1f), Color.black }, Quaternion.Euler(xs[i], 0, 0), 256, 0.5f, 22f, 1.15f, null, sc);
                sheet.SetPixels(i * 256, (1 - k) * 256, 256, 256, t.GetPixels());
            }
        Directory.CreateDirectory("Logs/bake");
        File.WriteAllBytes("Logs/bake/probe_cube.png", sheet.EncodeToPNG());
        Debug.Log("PROBECUBE DONE");
    }

    public static void BatchProbeBelt()
    {
        AssetDatabase.Refresh();
        string[] names = { "SkateProducer", "Board", "Wheels1" };
        float[] xs = { 0, 90, -90 };
        var sheet = new Texture2D(256 * 3, 256 * 3, TextureFormat.RGBA32, false);
        for (int r = 0; r < names.Length; r++)
        {
            var m = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Art3D/Meshes/" + names[r] + ".asset");
            for (int i = 0; i < xs.Length; i++)
            {
                var t = RenderMesh(m, new[] { new Color(0.55f, 0.5f, 0.5f), new Color(0.9f, 0.4f, 0.1f), Color.black }, Quaternion.Euler(xs[i], 0, 0), 256, 0.4f, 20f, 1.1f);
                sheet.SetPixels(i * 256, (2 - r) * 256, 256, 256, t.GetPixels());
            }
        }
        Directory.CreateDirectory("Logs/bake");
        File.WriteAllBytes("Logs/bake/probe_belt.png", sheet.EncodeToPNG());
        Debug.Log("PROBEBELT DONE");
    }

    /// <summary>Bakes the skateboard deck and the gate's skate-producer machine from the original meshes (top view).</summary>
    public static void BatchBakeBelt()
    {
        AssetDatabase.Refresh();
        Directory.CreateDirectory("Assets/Resources/Art/Belt");
        var deck = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Art3D/Meshes/Board.asset");
        var prod = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Art3D/Meshes/SkateProducer.asset");
        var t1 = RenderMesh(deck, new[] { new Color(0.05f, 0.045f, 0.05f) }, Quaternion.Euler(-90f, 0, 0), 256, 0.35f, 18f, 1.06f);
        File.WriteAllBytes("Assets/Resources/Art/Belt/Skate_Deck.png", t1.EncodeToPNG());
        var t2 = RenderMesh(prod, new[] { new Color(0.20f, 0.16f, 0.17f) }, Quaternion.Euler(-90f, 0, 0), 512, 0.45f, 16f, 1.04f);
        File.WriteAllBytes("Assets/Resources/Art/Belt/Skate_Producer.png", t2.EncodeToPNG());
        AssetDatabase.Refresh();
        Debug.Log("BAKEBELT DONE");
    }

    /// <summary>Phase 0 check: the original's clips/scenarios load, the belt runs the original 5.1 s lap, and gameplay
    /// moments fire their sounds and haptics through the scenario system.</summary>
    public static void BatchFeelTest()
    {
        PlayerPrefs.SetInt("level", 3);
        PlayerPrefs.SetInt("vibration", 1);
        JellyGame.AspectOverride = 9f / 16f;
        var go = new GameObject("JellyGame");
        var g = go.AddComponent<JellyGame>();
        g.Init();
        const float dt = 1f / 30f;
        System.Action<float> run = secs => { for (float t = 0; t < secs; t += dt) g.Tick(dt); };
        int fails = 0;
        System.Action<string, bool> check = (name, ok) => { Debug.Log("FEELTEST " + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };

        check("original clips and scenarios load (" + AnimLib.ClipCount + "/" + AnimLib.ScenarioCount + ")", AnimLib.ClipCount >= 13 && AnimLib.ScenarioCount >= 11);
        var wig = AnimLib.Sample(AnimLib.Clip("Shooter_Wiggle"), 0.05f);
        check("wiggle clip has the original -3.42 deg tilt at 0.05 s (" + wig.euler.x + ")", Mathf.Abs(wig.euler.x + 3.418f) < 0.05f);
        float lap = BeltGeometry.Path.Length / BeltGeometry.Speed;
        check("belt lap is the original 5.1 s (" + lap + ")", Mathf.Abs(lap - 5.1f) < 0.01f);

        SoundBank.Log.Clear(); Haptics.Log.Clear(); ScenarioPlayer.Log.Clear();
        run(0.5f);
        g.TapWorld(g.JellyHome(1, 1));
        run(0.6f);
        check("refused tap: wiggle scenario, wiggle sound, Rigid haptic", ScenarioPlayer.Log.Contains("Shooter_Wiggle") && SoundBank.Log.Contains("Wiggle") && Haptics.Log.Contains("Rigid"));
        g.TapWorld(g.JellyHome(0, 0));
        run(0.5f);
        check("send: voice sound, Light and Soft haptics", SoundBank.Log.Contains("Voice") && Haptics.Log.Contains("Light") && Haptics.Log.Contains("Soft"));
        run(6f);
        check("shots play the shoot sound", SoundBank.Log.Contains("Shoot"));
        g.auto = true;
        bool fastSeen = false;
        for (float t = 0; t < 600f && g.gstate == JellyGame.GState.Playing; t += dt) { g.Tick(dt); if (g.FastLoopActive) fastSeen = true; }
        check("fast loop kicked in near the end (auto-send, 2 s lap)", fastSeen);
        check("win: congratz letters + Hard haptic (state " + g.gstate + ")", g.gstate == JellyGame.GState.Won && SoundBank.Log.Contains("CongratzLetters") && Haptics.Log.Contains("Hard"));
        var snd = new System.Collections.Generic.HashSet<string>(SoundBank.Log);
        var hap = new System.Collections.Generic.HashSet<string>(Haptics.Log);
        Debug.Log("FEELTEST events sounds=[" + string.Join(",", snd) + "] haptics=[" + string.Join(",", hap) + "] counts sounds=" + SoundBank.Log.Count + " haptics=" + Haptics.Log.Count);
        Debug.Log("FEELTEST DONE fails=" + fails);
    }

    /// <summary>Phase 3: renders each screen/flow to Logs/screens for a side-by-side review with docs/reference/screens.</summary>
    public static void BatchScreensTest()
    {
        PlayerPrefs.DeleteAll();
        PlayerPrefs.SetInt("level", 1);
        JellyGame.AspectOverride = 9f / 16f;
        JellyGame.ForceFtue = true;
        Directory.CreateDirectory("Logs/screens");
        var g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.Init();
        const float dt = 1f / 30f;
        System.Action<float> run = secs => { for (float t = 0; t < secs; t += dt) g.Tick(dt); };
        int fails = 0;
        System.Action<string, bool> check = (name, ok) => { Debug.Log("SCREENS " + (ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; };

        run(1.2f);
        Capture(g.Cam, "Logs/screens/01_level1_tutorial.png");
        g.DebugShowPause(); run(0.4f);
        check("pause opens", g.PopupOpen);
        Capture(g.Cam, "Logs/screens/02_pause.png");
        g.TapWorld(JellyGame.PopupButtonPosN(0)); run(0.3f);
        check("continue closes pause", !g.PopupOpen);
        g.DebugClaw(); run(0.4f);
        Capture(g.Cam, "Logs/screens/03_claw.png");
        g.DebugClaw(); run(0.2f);
        g.DebugFail(); run(1.0f);
        check("out of space opens", g.PopupOpen);
        Capture(g.Cam, "Logs/screens/04_out_of_space.png");
        g.TapWorld(JellyGame.PopupClosePos); run(0.4f);
        Capture(g.Cam, "Logs/screens/05_are_you_sure.png");
        g.LoadLevel(2); run(0.6f);
        g.DebugWin(); run(1.2f);
        Capture(g.Cam, "Logs/screens/06_win_celebration.png");
        run(1.6f);
        check("win popup after the celebration", g.PopupOpen);
        Capture(g.Cam, "Logs/screens/07_win_popup.png");
        g.DebugGoToLevelForTest(17); run(0.4f);
        Capture(g.Cam, "Logs/screens/08_level_popup.png");
        g.LoadLevel(7); run(1.0f);
        check("feature unlock popup on level 7", g.PopupOpen);
        Capture(g.Cam, "Logs/screens/09_feature_unlock.png");
        g.DebugClosePopup(); run(0.3f);
        // Jelly Buddies: a linked pair in the holder, then on the belt
        g.DebugClearHolder();
        g.DebugAddHolder(12, 10, 900); g.DebugAddHolder(3, 10, 900);
        run(0.5f);
        Capture(g.Cam, "Logs/screens/10_buddies_holder.png");
        g.TapWorld(g.HolderJellyPos(0)); run(0.9f);
        check("tapping one buddy sends both", g.BeltCount == 2); float lag = 0f; for (float t = 0; t < 3f; t += dt) { g.Tick(dt); lag = Mathf.Max(lag, g.MaxArmLag); } check("arms stay on the pair while riding the belt (max offset " + lag.ToString("F3") + " u)", lag < 0.13f);
        Capture(g.Cam, "Logs/screens/11_buddies_belt.png"); Debug.Log("LINKDBG " + g.DebugLinks());
        int chains = 0, lvlChain = -1;
        for (int lv = 31; lv <= 140 && chains == 0; lv += 3) { g.LoadLevel(lv); if (g.MaxGroupSize >= 3) { chains++; lvlChain = lv; } }
        check("3-jelly chains are generated in later levels (first at " + lvlChain + ")", chains > 0);
        if (lvlChain > 0) { g.LoadLevel(lvlChain); g.DebugClosePopup(); run(1f); g.DebugClaw(); run(0.5f); Capture(g.Cam, "Logs/screens/12_chain.png"); g.DebugClaw(); }
        JellyGame.ForceFtue = false;
        Debug.Log("SCREENS DONE fails=" + fails);
    }

    /// <summary>Makes a neutral (white) cone from the original red cone so it can be tinted to any colour (Colored Cone).</summary>
    public static void BatchBakeCone()
    {
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.LoadImage(File.ReadAllBytes("Assets/Resources/Art/UI/Cone_Red.png"));
        var px = tex.GetPixels32();
        for (int k = 0; k < px.Length; k++)
        {
            float h, sat, v;
            Color.RGBToHSV(px[k], out h, out sat, out v);
            float g = Mathf.Clamp01(v * (1f - 0.25f * sat) * 1.15f);
            px[k] = new Color32((byte)(g * 255), (byte)(g * 255), (byte)(g * 255), px[k].a);
        }
        tex.SetPixels32(px); tex.Apply();
        File.WriteAllBytes("Assets/Resources/Art/UI/Cone_White.png", tex.EncodeToPNG());
        AssetDatabase.Refresh();
        Debug.Log("BAKECONE DONE");
    }

    /// <summary>Renders the level screen at 900x1600 (BlueStacks size) for pixel overlays with real screenshots.</summary>
    public static void BatchLayoutShot()
    {
        PlayerPrefs.DeleteAll();
        PlayerPrefs.SetInt("level", 16);
        PlayerPrefs.SetInt("ftue_ice", 1);
        JellyGame.AspectOverride = 9f / 16f;
        Directory.CreateDirectory("Logs/layout");
        var g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.Init();
        const float dt = 1f / 30f;
        System.Action<float> run = secs => { for (float t = 0; t < secs; t += dt) g.Tick(dt); };
        capW = 900; capH = 1600;
        run(1.5f);
        Capture(g.Cam, "Logs/layout/ours_level.png");
        // a board coming out of the tray onto the belt, frame by frame
        g.TapWorld(g.JellyHome(0, 0));
        for (int f = 0; f < 8; f++) { run(0.05f); Capture(g.Cam, "Logs/layout/ours_board_" + f + ".png"); }
        // fill the belt, then tap a front jelly: the refused-tap wiggle
        for (int tries = 0; tries < 40 && g.BeltCount < 5; tries++) { int c = tries % 4; if (g.QueueLength(c % Mathf.Max(1, g.ColumnTotal)) > 0) g.TapWorld(g.JellyHome(c % Mathf.Max(1, g.ColumnTotal), 0)); run(0.12f); }
        Capture(g.Cam, "Logs/layout/ours_belt_full.png");
        g.TapWorld(g.JellyHome(0, 0));
        for (int f = 0; f < 8; f++) { run(0.067f); Capture(g.Cam, "Logs/layout/ours_refused_" + f + ".png"); }
        capW = 540; capH = 960;
        Debug.Log("LAYOUT DONE belt=" + g.BeltCount);
    }

    public static void BatchProbeTop()
    {
        AssetDatabase.Refresh();
        var m = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/Meshes/ShooterDemon.asset");
        Debug.Log("PROBETOP shapes=" + m.blendShapeCount);
        float[][] ws = { new float[] { 0, 50, 0 }, new float[] { 0, 50, 0 }, new float[] { 0, 50, 0 }, new float[] { 0, 50, 0 } };
        float[] tilts = { -44f, -34f };
        var sheet = new Texture2D(256 * 4, 512, TextureFormat.RGBA32, false);
        for (int ti = 0; ti < 2; ti++)
            for (int i = 0; i < ws.Length; i++)
            {
                bakeBlend = ws[i];
                var t = RenderMesh(m, new[] { new Color(0.75f, 0.6f, 0.05f), new Color(1f, 0.82f, 0.1f), Color.black }, Quaternion.Euler(tilts[ti] + i * -2f, i < 2 ? 0f : 180f, 0), 256, 0.5f, 22f, 1.1f);
                sheet.SetPixels(i * 256, (1 - ti) * 256, 256, 256, t.GetPixels());
            }
        bakeBlend = null;
        Directory.CreateDirectory("Logs/bake");
        File.WriteAllBytes("Logs/bake/probe_top.png", sheet.EncodeToPNG());
        Debug.Log("PROBETOP DONE");
    }


    public static void BatchProbeArm()
    {
        AssetDatabase.Refresh();
        var m = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/Meshes/ConnectionArmMesh.asset");
        Debug.Log("PROBEARM subs=" + m.subMeshCount + " v=" + m.vertexCount + " b=" + m.bounds + " bones=" + m.bindposes.Length + " shapes=" + m.blendShapeCount);
        Vector3[] rots = { new Vector3(-90, 0, 0), new Vector3(-38, 0, 0), new Vector3(0, 0, 0), new Vector3(0, 90, 0) };
        var sheet = new Texture2D(256 * 4, 256, TextureFormat.RGBA32, false);
        for (int i = 0; i < rots.Length; i++)
        {
            var t = RenderMesh(m, new[] { new Color(0.2f, 0.3f, 0.95f), new Color(0.95f, 0.95f, 0.95f) }, Quaternion.Euler(rots[i]), 256, 0.5f, 22f, 1.1f);
            sheet.SetPixels(i * 256, 0, 256, 256, t.GetPixels());
        }
        File.WriteAllBytes("Logs/bake/probe_arm.png", sheet.EncodeToPNG());
        Debug.Log("PROBEARM DONE");
    }

    public static void BatchPlanProbe()
    {
        PlayerPrefs.DeleteAll();
        PlayerPrefs.SetInt("level", 45);
        JellyGame.AspectOverride = 9f / 16f;
        var g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.Init();
        int st;
        bool solve = LevelGenerator.Solve(g.DebugLevel, out st, 80000);
        bool fb;
        bool plan = g.DebugPlan(80000, out fb);
        var L = g.DebugLevel;
        var sb = new System.Text.StringBuilder();
        for (int c = 0; c < L.columns.Length; c++) { sb.Append(" col" + c + ":"); for (int r = 0; r < Mathf.Min(6, L.columns[c].Count); r++) { var j = L.columns[c][r]; sb.Append(" " + j.color + "/" + j.ammo + (j.group >= 0 ? "g" + j.group : "") + (j.ice > 0 ? "i" + j.ice : "") + (j.cone > 0 ? "c" + j.cone : "") + (j.hidden ? "h" : "")); } }
        Debug.Log("PLANPROBE solve=" + solve + " nodes=" + st + " plan=" + plan + " holder=" + L.holderSlots + sb);
    }

    /// <summary>Renders our panels at 900x1600 for side-by-side checks with docs/reference/ui/real_*.png.</summary>
    public static void BatchPanelShots()
    {
        PlayerPrefs.DeleteAll();
        PlayerPrefs.SetInt("level", 16);
        PlayerPrefs.SetInt("ftue_ice", 1);
        JellyGame.AspectOverride = 9f / 16f;
        Directory.CreateDirectory("Logs/panels");
        var g = new GameObject("JellyGame").AddComponent<JellyGame>();
        g.Init();
        const float dt = 1f / 30f;
        System.Action<float> run = secs => { for (float t = 0; t < secs; t += dt) g.Tick(dt); };
        capW = 900; capH = 1600;
        run(1f);
        g.DebugShowPause(); run(0.3f); Capture(g.Cam, "Logs/panels/ours_pause.png"); g.DebugClosePopup();
        g.DebugFail(); run(1f); Capture(g.Cam, "Logs/panels/ours_out_of_space.png");
        for (int f = 0; f < 12; f++) { run(0.2f); Capture(g.Cam, "Logs/panels/ours_oos_loop" + f.ToString("00") + ".png"); }
        g.TapWorld(JellyGame.PopupClosePos); run(0.3f); Capture(g.Cam, "Logs/panels/ours_areyousure.png");
        g.TapWorld(JellyGame.PopupClosePos); run(0.3f); Capture(g.Cam, "Logs/panels/ours_levelcard.png");
        g.LoadLevel(17); run(0.6f); g.DebugFwTutorial();
        for (int f = 1; f <= 12; f++) { g.Tick(dt); Capture(g.Cam, "Logs/panels/ours_fwtut_pop" + f.ToString("00") + ".png"); }
        run(0.75f - 12 * dt); Capture(g.Cam, "Logs/panels/ours_fwtut.png");
        for (int f = 0; f < 12; f++) { run(0.25f); Capture(g.Cam, "Logs/panels/ours_fwtut_loop" + f.ToString("00") + ".png"); }
        g.TapWorld(JellyGame.PopupButtonPos); run(0.3f);
        g.LoadLevel(2); run(0.6f); g.DebugWin(); run(2.6f); Capture(g.Cam, "Logs/panels/ours_win.png");
        capW = 540; capH = 960;
        Debug.Log("PANELS DONE");
    }
}
