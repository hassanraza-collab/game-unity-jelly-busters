using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace JellyBusters
{
    public enum JState { Queue, Holder, Flying, Belt, Merging, Gone }

    public class Jelly
    {
        public int color, ammo, group;
        public JState state;
        public int col, row, slot;
        public Transform t;
        public SpriteRenderer sr;
        public Label label;
        public Vector3 home;          // where it rests (queue / holder)
        public float d;               // distance along belt
        public Vector3 flyFrom, flyTo;
        public float flyStart, flyDur;
        public Action<Jelly> onArrive;
        public bool hidden;
        public float revealT = -10f;
    }

    public class Label
    {
        public TextMesh main, shadow;
        public void Set(string s) { main.text = s; shadow.text = s; }
        public void SetColor(Color c) { main.color = c; var s = shadow.color; s.a = c.a; shadow.color = s; }
    }

    public class Btn
    {
        public SpriteRenderer sr;
        public Action act;
        public GameObject go;
    }

    class Bullet
    {
        public Transform t;
        public Vector3 from, to;
        public float start, dur;
        public GameObject cell;
    }

    public class JellyGame : MonoBehaviour
    {
        public static JellyGame Instance;

        // ---- layout ------------------------------------------------------------------------------------------
        const float FrameScale = 0.5f;
        static readonly Vector2 FrameCenter = new Vector2(0f, 3.25f);
        const float PxW = 0.01f * FrameScale;
        const float BeltSpeed = 1.9f;
        const float EntrySpacing = 0.45f;
        const int BeltCapacity = 5;
        const float HolderY = -1.5f;
        const float QueueY0 = -2.85f;
        const float RowSpacing = 1.08f;
        const float ColSpacing = 1.42f;
        const int VisibleRows = 4;
        const float BoosterY = -7.05f;

        Vector2 P(float px, float py)
        {
            return new Vector2(FrameCenter.x + (px - 684f) * PxW, FrameCenter.y + (791.5f - py) * PxW);
        }

        // ---- state -------------------------------------------------------------------------------------------
        Camera cam;
        Material spriteMat;
        Font font;
        Sprite whiteSprite, cellSprite, circleSprite;
        readonly Dictionary<string, Sprite> spriteCache = new Dictionary<string, Sprite>();
        readonly Dictionary<string, AudioClip> clipCache = new Dictionary<string, AudioClip>();
        AudioSource sfx, music;

        BeltPath path;
        float[] laneDist;
        int[] lapLanes;

        LevelData level;
        BoardGrid grid;
        GameObject[] cellObjs;
        float cellSize, gridLeft, gridBottom;
        Transform boardRoot, jellyRoot, holderRoot, uiRoot, popupRoot, fxRoot, staticRoot, lobbyRoot;
        public enum GameScreen { Lobby, Game }
        public GameScreen CurrentScreen = GameScreen.Game;
        public bool startInLobby;
        Jelly failedJelly;
        Label lobbyCoinLabel, lobbyLevelLabel, lobbyTimerLabel, lobbyLivesLabel;
        readonly List<SpriteRenderer> lobbyHearts = new List<SpriteRenderer>();
        readonly List<Transform> lobbyJellies = new List<Transform>();
        readonly List<Btn> lobbyButtons = new List<Btn>();
        const int PlayOnCost = 800;

        List<Jelly>[] columns;
        List<Jelly> jellies = new List<Jelly>();
        List<Jelly> belt = new List<Jelly>();
        Jelly[] holder = new Jelly[7];
        int holderCap = 5;
        float nextEntry;
        List<Bullet> bullets = new List<Bullet>();
        List<GameObject> holderSlots = new List<GameObject>();

        public enum GState { Playing, Won, Failed }
        public GState gstate = GState.Playing;
        enum Mode { None, Propeller, Claw }
        Mode mode = Mode.None;

        int levelNum = 1;
        int coins = 900;
        int[] stock = { 3, 3, 3, 1 }; // propeller, claw, merger(unused), +1
        public bool auto;
        float autoTimer;
        float lastPop, lastShoot;
        bool soundOn = true;
        Label soundLabel;
        readonly List<GameObject> hintRings = new List<GameObject>();
        float hintUntil;

        Label coinLabel, levelLabel, hintLabel;
        List<Btn> hudButtons = new List<Btn>();
        List<Btn> popupButtons = new List<Btn>();
        Btn propBtn, clawBtn, mergerBtn, slotBtn;
        Label propCount, clawCount, slotCount, mergerCount;
        Texture2D[] pictures;
        bool initialised;

        // ---- bootstrap ---------------------------------------------------------------------------------------
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoCreate()
        {
            if (Instance == null && FindFirstObjectByType<JellyGame>() == null)
            {
                var go = new GameObject("JellyGame");
                go.AddComponent<JellyGame>().startInLobby = true;
            }
        }

        void Awake() { Instance = this; }

        void Start() { Init(); }

        public void Init()
        {
            if (initialised) return;
            initialised = true;
            if (Application.isPlaying) Application.targetFrameRate = 60;
            coins = PlayerPrefs.GetInt("coins", 900);
            levelNum = PlayerPrefs.GetInt("level", 1);
            soundOn = PlayerPrefs.GetInt("sound", 1) == 1;

            cam = Camera.main;
            if (cam == null)
            {
                var cg = new GameObject("Main Camera");
                cg.tag = "MainCamera";
                cam = cg.AddComponent<Camera>();
            }
            cam.orthographic = true;
            cam.backgroundColor = new Color(0.78f, 0.68f, 0.57f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.transform.position = new Vector3(0, 0, -10);
            float aspect = AspectOverride > 0f ? AspectOverride : (float)Screen.width / Mathf.Max(1, Screen.height);
            cam.orthographicSize = Mathf.Max(8f, 4.7f / Mathf.Max(0.3f, aspect));

            var sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            spriteMat = new Material(sh);
            font = Resources.Load<Font>("Fonts/Lato-Black");
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            whiteSprite = MakeWhite();
            cellSprite = MakeCellSprite();
            circleSprite = MakeCircle();

            sfx = gameObject.AddComponent<AudioSource>();
            music = gameObject.AddComponent<AudioSource>();
            var mc = Clip("InLevelMusic");
            if (mc != null && Application.isPlaying) { music.clip = mc; music.loop = true; music.volume = 0.25f; music.mute = !soundOn; music.Play(); }

            pictures = Resources.LoadAll<Texture2D>("Pictures");
            Array.Sort(pictures, (a, b) => string.Compare(a.name, b.name, StringComparison.Ordinal));

            BuildPath();
            BuildStaticScene();
            BuildLobby();
            if (startInLobby) ShowLobby(); else StartLevel(levelNum);
        }

        // ---- helpers -----------------------------------------------------------------------------------------
        Sprite S(string path)
        {
            Sprite s;
            if (spriteCache.TryGetValue(path, out s)) return s;
            s = Resources.Load<Sprite>(path);
            spriteCache[path] = s;
            return s;
        }

        AudioClip Clip(string name)
        {
            AudioClip c;
            if (clipCache.TryGetValue(name, out c)) return c;
            c = Resources.Load<AudioClip>("Audio/" + name);
            clipCache[name] = c;
            return c;
        }

        void Play(string name, float vol = 0.8f)
        {
            if (!Application.isPlaying || !soundOn) return;
            var c = Clip(name);
            if (c != null) sfx.PlayOneShot(c, vol);
        }

        static Sprite MakeWhite()
        {
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var px = new Color[16];
            for (int i = 0; i < 16; i++) px[i] = Color.white;
            t.SetPixels(px);
            t.Apply();
            t.filterMode = FilterMode.Point;
            return Sprite.Create(t, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
        }

        static Sprite MakeCellSprite()
        {
            const int N = 32;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false);
            for (int y = 0; y < N; y++)
            {
                for (int x = 0; x < N; x++)
                {
                    float v = 0.9f + 0.1f * (y / (float)N);
                    int e = Mathf.Min(Mathf.Min(x, N - 1 - x), Mathf.Min(y, N - 1 - y));
                    if (e < 2) v = 0.62f;
                    else if (e < 4) v = 0.80f;
                    if ((x < 8 && y > N - 9) && e >= 3) v = Mathf.Min(1.15f, v + 0.12f);
                    t.SetPixel(x, y, new Color(v, v, v, 1f));
                }
            }
            t.Apply();
            t.filterMode = FilterMode.Bilinear;
            return Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
        }

        static Sprite MakeCircle()
        {
            const int N = 32;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = x - 15.5f, dy = y - 15.5f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / 15.5f;
                    float a = Mathf.Clamp01((1f - d) * 4f);
                    t.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
        }

        SpriteRenderer MakeSprite(Transform parent, Sprite s, Vector3 pos, float scale, int order, Color? col = null)
        {
            var go = new GameObject(s != null ? s.name : "sprite");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = new Vector3(scale, scale, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = s;
            sr.sharedMaterial = spriteMat;
            sr.sortingOrder = order;
            sr.color = col ?? Color.white;
            return sr;
        }

        Label MakeLabel(Transform parent, string text, float size, Color col, int order, Vector3 pos)
        {
            var root = new GameObject("label");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = pos;
            var l = new Label();
            l.shadow = MakeText(root.transform, text, size, new Color(0, 0, 0, 0.85f), order, new Vector3(0.025f, -0.035f, 0.01f));
            l.main = MakeText(root.transform, text, size, col, order + 1, Vector3.zero);
            return l;
        }

        TextMesh MakeText(Transform parent, string text, float size, Color col, int order, Vector3 pos)
        {
            var go = new GameObject("t");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.font = font;
            tm.fontSize = 64;
            tm.characterSize = size;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = col;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = font.material;
            mr.sortingOrder = order;
            return tm;
        }

        // ---- static scene (frame, belt path, HUD, boosters) ------------------------------------------------
        void BuildPath()
        {
            path = new BeltPath();
            float R = 110f, xl = 82f, xr = 1285f, yt = 85f, yb = 1485f, xs = 205f, yg = 1230f;
            path.Add(P(xs, yb));
            path.bottomD0 = 0f;
            path.bottomX0 = P(xs, yb).x;
            path.Add(P(xr - R, yb));
            Arc(path, xr - R, yb - R, R, 90f, 0f);
            path.rightD0 = path.Length;
            path.rightY0 = P(xr, yb - R).y;
            path.Add(P(xr, yt + R));
            Arc(path, xr - R, yt + R, R, 0f, -90f);
            path.topD0 = path.Length;
            path.topX0 = P(xr - R, yt).x;
            path.Add(P(xl + R, yt));
            Arc(path, xl + R, yt + R, R, -90f, -180f);
            path.leftD0 = path.Length;
            path.leftY0 = P(xl, yt + R).y;
            path.Add(P(xl, yg));
        }

        void Arc(BeltPath bp, float cx, float cy, float r, float a0, float a1)
        {
            const int steps = 10;
            for (int i = 1; i <= steps; i++)
            {
                float a = Mathf.Lerp(a0, a1, i / (float)steps) * Mathf.Deg2Rad;
                bp.Add(P(cx + r * Mathf.Cos(a), cy + r * Mathf.Sin(a)));
            }
        }

        void BuildStaticScene()
        {
            staticRoot = new GameObject("Static").transform;
            var root = staticRoot;
            uiRoot = new GameObject("UI").transform;
            popupRoot = new GameObject("Popup").transform;
            fxRoot = new GameObject("FX").transform;

            // conveyor frame
            var frame = MakeSprite(root, S("Art/UI/Level_View_Conveyor_IMG"), new Vector3(FrameCenter.x, FrameCenter.y, 0), FrameScale, 5);

            // HUD
            MakeSprite(uiRoot, S("Art/UI/Coin_1"), new Vector3(-3.5f, 7.45f, 0), 0.55f, 52);
            var pill = MakeSprite(uiRoot, whiteSprite, new Vector3(-2.55f, 7.45f, 0), 1f, 50, new Color(0.15f, 0.12f, 0.1f, 0.85f));
            pill.transform.localScale = new Vector3(1.9f, 0.62f, 1f);
            coinLabel = MakeLabel(uiRoot, "900", 0.05f, Color.white, 53, new Vector3(-2.45f, 7.45f, 0));
            var lvl = MakeSprite(uiRoot, whiteSprite, new Vector3(0f, 7.45f, 0), 1f, 50, new Color(0.2f, 0.3f, 0.85f, 1f));
            lvl.transform.localScale = new Vector3(2.4f, 0.62f, 1f);
            levelLabel = MakeLabel(uiRoot, "Level 1", 0.05f, Color.white, 53, new Vector3(0f, 7.45f, 0));
            var pause = MakeSprite(uiRoot, S("Art/UI/Pause_Button_Normal"), new Vector3(3.55f, 7.45f, 0), 0.55f, 52);
            AddHudButton(pause, ShowPause);

            hintLabel = MakeLabel(uiRoot, "", 0.045f, Color.white, 60, new Vector3(0, -0.98f, 0));
            // hint button (top bar, between the level pill and pause)
            var hintBg = MakeSprite(uiRoot, S("Art/UI/Booster_Button"), new Vector3(2.15f, 7.45f, 0), 0.34f, 51);
            MakeLabel(uiRoot, "Hint", 0.04f, Color.white, 54, new Vector3(2.15f, 7.42f, 0));
            AddHudButton(hintBg, () => ShowHint());

            // boosters
            propBtn = MakeBooster("Art/UI/Booster_Icon_Propeller", -3.0f, out propCount, () => OnBooster(0));
            clawBtn = MakeBooster("Art/UI/Booster_Icon_Claw", -1.0f, out clawCount, () => OnBooster(1));
            mergerBtn = MakeBooster("Art/UI/Booster_Icon_Merger", 1.0f, out mergerCount, () => OnBooster(2));
            slotBtn = MakeBooster("Art/UI/Booster_Icon_Add_Slot", 3.0f, out slotCount, () => OnBooster(3));
        }

        Btn MakeBooster(string icon, float x, out Label count, Action act)
        {
            var bg = MakeSprite(uiRoot, S("Art/UI/Booster_Button"), new Vector3(x, BoosterY, 0), 0.62f, 51);
            MakeSprite(uiRoot, S(icon), new Vector3(x, BoosterY + 0.03f, 0), 0.30f, 52);
            var badge = MakeSprite(uiRoot, circleSprite, new Vector3(x + 0.52f, BoosterY - 0.45f, 0), 0.55f, 53, new Color(0.95f, 0.3f, 0.25f));
            count = MakeLabel(uiRoot, "3", 0.04f, Color.white, 54, new Vector3(x + 0.52f, BoosterY - 0.45f, 0));
            return AddHudButton(bg, act);
        }

        Btn AddHudButton(SpriteRenderer sr, Action a)
        {
            var b = new Btn { sr = sr, act = a, go = sr.gameObject };
            hudButtons.Add(b);
            return b;
        }

        // ---- levels ------------------------------------------------------------------------------------------
        LevelParams ParamsFor(int n)
        {
            var p = new LevelParams { id = n, seed = n * 7919 + 13 };
            p.width = Mathf.Clamp(20 + (n - 1) * 2, 20, 34);
            p.colors = n <= 2 ? 2 : n <= 4 ? 3 : n <= 8 ? 4 : n <= 14 ? 5 : n <= 24 ? 6 : Mathf.Min(9, 6 + (n - 24) / 8);
            p.columns = n <= 2 ? 2 : n <= 10 ? 3 : 4;
            p.pairs = n < 7 ? 0 : Mathf.Min(1 + (n - 7) / 4, 4);
            p.scrambleSwaps = n < 4 ? 0 : Mathf.Min(2 + n, 24);
            p.hidden = n < 9 ? 0 : Mathf.Min(1 + (n - 9) / 6, 5);
            return p;
        }

        public void LoadLevel(int n)
        {
            levelNum = Mathf.Max(1, n);
            PlayerPrefs.SetInt("level", levelNum);
            ClearLevel();

            var p = ParamsFor(levelNum);
            Texture2D tex = pictures.Length > 0 ? pictures[(levelNum - 1) % pictures.Length] : null;
            level = LevelGenerator.FromTexture(tex, p);
            grid = new BoardGrid(level.w, level.h, level.cells);

            gstate = GState.Playing;
            mode = Mode.None;
            holderCap = 5;
            nextEntry = 0f;
            stock[3] = 1;

            BuildBoard();
            BuildQueue();
            BuildHolder();
            RefreshHud();
            Hint("");
        }

        void ClearLevel()
        {
            foreach (var r in new[] { boardRoot, jellyRoot, holderRoot })
                if (r != null) Kill(r.gameObject);
            for (int i = fxRoot.childCount - 1; i >= 0; i--) Kill(fxRoot.GetChild(i).gameObject);
            ClearPopup();
            ClearHint();
            jellies.Clear();
            belt.Clear();
            bullets.Clear();
            holderSlots.Clear();
            for (int i = 0; i < holder.Length; i++) holder[i] = null;
        }

        void BuildBoard()
        {
            boardRoot = new GameObject("Board").transform;
            // grid area (in belt-frame pixels): x 205..1175, y 195..1230
            Vector2 centre = P(690f, 712.5f);
            float areaW = 970f * PxW, areaH = 1035f * PxW;
            cellSize = Mathf.Min(areaW / level.w, areaH / level.h);
            gridLeft = centre.x - level.w * cellSize * 0.5f;
            gridBottom = centre.y - level.h * cellSize * 0.5f;

            cellObjs = new GameObject[level.w * level.h];
            for (int y = 0; y < level.h; y++)
            {
                for (int x = 0; x < level.w; x++)
                {
                    int c = level.cells[y * level.w + x];
                    if (c < 0) continue;
                    var sr = MakeSprite(boardRoot, cellSprite, CellPos(x, y), cellSize * 0.97f, 8, Palette.Colors[c]);
                    cellObjs[y * level.w + x] = sr.gameObject;
                }
            }

            // lane distances along the belt (same order as BoardGrid.LapLanes)
            lapLanes = BoardGrid.LapLanes(level.w, level.h);
            int n = lapLanes.Length / 2;
            laneDist = new float[n];
            for (int i = 0; i < n; i++)
            {
                int side = lapLanes[2 * i], lane = lapLanes[2 * i + 1];
                float cx = gridLeft + (lane + 0.5f) * cellSize;
                float cy = gridBottom + (lane + 0.5f) * cellSize;
                switch (side)
                {
                    case 0: laneDist[i] = path.bottomD0 + (cx - path.bottomX0); break;
                    case 1: laneDist[i] = path.rightD0 + (cy - path.rightY0); break;
                    case 2: laneDist[i] = path.topD0 + (path.topX0 - cx); break;
                    default: laneDist[i] = path.leftD0 + (path.leftY0 - cy); break;
                }
            }
        }

        Vector3 CellPos(int x, int y)
        {
            return new Vector3(gridLeft + (x + 0.5f) * cellSize, gridBottom + (y + 0.5f) * cellSize, 0f);
        }

        void BuildQueue()
        {
            jellyRoot = new GameObject("Jellies").transform;
            int C = level.columns.Length;
            columns = new List<Jelly>[C];
            var groupsSeen = new Dictionary<int, int>();
            for (int c = 0; c < C; c++)
            {
                columns[c] = new List<Jelly>();
                foreach (var spec in level.columns[c])
                {
                    var j = NewJelly(spec.color, spec.ammo, spec.group, spec.hidden);
                    j.state = JState.Queue;
                    j.col = c;
                    columns[c].Add(j);
                }
            }
            for (int c = 0; c < C; c++) LayoutColumn(c, true);
        }

        Jelly NewJelly(int color, int ammo, int group, bool hidden = false)
        {
            var j = new Jelly { color = color, ammo = ammo, group = group, hidden = hidden };
            var spr = S("Art/Jellies/Jelly_" + (hidden ? 9 : color));
            var sr = MakeSprite(jellyRoot, spr, Vector3.zero, 0.58f, 20);
            j.sr = sr;
            j.t = sr.transform;
            j.label = MakeLabel(j.t, hidden ? "?" : ammo.ToString(), 0.12f, Color.white, 21, new Vector3(0, -0.02f, 0));
            j.t.localScale = Vector3.one * 0.58f;
            if (hidden) j.sr.color = new Color(0.82f, 0.82f, 1f, 1f);
            jellies.Add(j);
            return j;
        }

        /// <summary>Turns a hidden "?" jelly into its real colour and ammo, with a little pop.</summary>
        void Reveal(Jelly j)
        {
            if (!j.hidden) return;
            j.hidden = false;
            j.sr.sprite = S("Art/Jellies/Jelly_" + j.color);
            j.sr.color = Color.white;
            j.label.Set(j.ammo.ToString());
            j.revealT = Now;
            Play("Pop", 0.5f);
        }

        void LayoutColumn(int c, bool snap)
        {
            int C = columns.Length;
            float x = (c - (C - 1) * 0.5f) * ColSpacing;
            for (int r = 0; r < columns[c].Count; r++)
            {
                var j = columns[c][r];
                j.row = r;
                j.col = c;
                j.home = new Vector3(x, QueueY0 - r * RowSpacing, 0);
                bool vis = r < VisibleRows;
                j.t.gameObject.SetActive(vis);
                if (r == 0 && j.hidden) Reveal(j);
                float a = r == 0 ? 1f : 0.55f;
                if (j.hidden) a = 1f; // mystery jellies stay bright so they stand out in the queue
                j.sr.color = j.hidden ? new Color(0.82f, 0.82f, 1f, a) : new Color(1, 1, 1, a);
                j.label.SetColor(new Color(1, 1, 1, a));
                if (snap) j.t.position = j.home;
            }
        }

        void BuildHolder()
        {
            holderRoot = new GameObject("Holder").transform;
            holderSlots.Clear();
            for (int i = 0; i < 7; i++)
            {
                var sr = MakeSprite(holderRoot, S("Art/UI/Level_View_Holder_IMG"), HolderPos(i), 0.42f, 6);
                holderSlots.Add(sr.gameObject);
                sr.gameObject.SetActive(i < holderCap);
            }
            LayoutHolderSlots();
        }

        Vector3 HolderPos(int i)
        {
            return new Vector3((i - (holderCap - 1) * 0.5f) * 1.18f, HolderY, 0);
        }

        void LayoutHolderSlots()
        {
            for (int i = 0; i < holderSlots.Count; i++)
            {
                holderSlots[i].SetActive(i < holderCap);
                holderSlots[i].transform.position = HolderPos(i);
                if (holder[i] != null) holder[i].home = HolderPos(i);
            }
        }

        // ---- HUD -----------------------------------------------------------------------------------------------
        void RefreshHud()
        {
            coinLabel.Set(coins.ToString());
            levelLabel.Set("Level " + levelNum);
            propCount.Set(stock[0].ToString());
            clawCount.Set(stock[1].ToString());
            mergerCount.Set(stock[2].ToString());
            slotCount.Set(stock[3].ToString());
            propBtn.sr.color = Mode.Propeller == mode ? new Color(1f, 1f, 0.5f) : Color.white;
            clawBtn.sr.color = Mode.Claw == mode ? new Color(1f, 1f, 0.5f) : Color.white;
        }

        void Hint(string s) { hintLabel.Set(s); }

        float toastUntil;
        void Toast(string s) { Hint(s); toastUntil = Now + 1.6f; }

        // ---- input -----------------------------------------------------------------------------------------------
        void Update()
        {
            HandleInput();
            Tick(Time.deltaTime);
        }

        public void Tick(float dt)
        {
            Now += dt;
            RunScheduled();
            if (CurrentScreen == GameScreen.Lobby) UpdateLobby(dt);
            if (gstate == GState.Playing)
            {
                UpdateJellies(dt);
                if (auto) AutoStep(dt);
            }
            UpdateBullets();
            UpdateShrinkers();
            UpdateHint();
            if (Now > toastUntil && mode == Mode.None && hintLabel.main.text.Length > 0 && !hintHeld) Hint("");
            if (gstate == GState.Playing && grid != null && grid.remaining == 0 && bullets.Count == 0) Win();
        }

        bool hintHeld;
        public float Now;
        public Camera Cam { get { return cam; } }
        class Timed { public float at; public Action a; }
        readonly List<Timed> scheduled = new List<Timed>();
        class Shrinker { public Transform t; public Vector3 s0; public float start, dur; }
        readonly List<Shrinker> shrinkers = new List<Shrinker>();
        public static float AspectOverride = 0f;

        void Schedule(float delay, Action a) { scheduled.Add(new Timed { at = Now + delay, a = a }); }

        void Kill(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
        }

        void Shrink(Transform t, float dur)
        {
            if (t != null) shrinkers.Add(new Shrinker { t = t, s0 = t.localScale, start = Now, dur = dur });
        }

        void RunScheduled()
        {
            for (int i = scheduled.Count - 1; i >= 0; i--)
            {
                if (Now < scheduled[i].at) continue;
                var a = scheduled[i].a;
                scheduled.RemoveAt(i);
                a();
            }
        }

        void UpdateShrinkers()
        {
            for (int i = shrinkers.Count - 1; i >= 0; i--)
            {
                var sh = shrinkers[i];
                if (sh.t == null) { shrinkers.RemoveAt(i); continue; }
                float k = (Now - sh.start) / sh.dur;
                if (k >= 1f) { Kill(sh.t.gameObject); shrinkers.RemoveAt(i); }
                else sh.t.localScale = sh.s0 * (1f + 0.25f * k) * (1f - k);
            }
        }

        void HandleInput()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.rKey.wasPressedThisFrame && CurrentScreen == GameScreen.Game) LoadLevel(levelNum);
                if (kb.nKey.wasPressedThisFrame) LoadLevel(levelNum + 1);
                if (kb.aKey.wasPressedThisFrame) auto = !auto;
            }
            var ptr = Pointer.current;
            if (ptr == null || !ptr.press.wasPressedThisFrame) return;
            Vector2 sp = ptr.position.ReadValue();
            Vector3 wp = cam.ScreenToWorldPoint(new Vector3(sp.x, sp.y, -cam.transform.position.z));
            OnTap(wp);
        }

        /// <summary>Point-in-sprite test from the transform and sprite size (does not rely on cached renderer bounds).</summary>
        static bool Hit(SpriteRenderer sr, Vector3 wp)
        {
            if (sr == null || sr.sprite == null || !sr.gameObject.activeInHierarchy) return false;
            var t = sr.transform;
            Vector3 sc = t.lossyScale;
            Vector3 c = t.position + Vector3.Scale(sr.sprite.bounds.center, sc);
            Vector3 e = Vector3.Scale(sr.sprite.bounds.extents, sc);
            return Mathf.Abs(wp.x - c.x) <= Mathf.Abs(e.x) && Mathf.Abs(wp.y - c.y) <= Mathf.Abs(e.y);
        }

        void OnTap(Vector3 wp)
        {
            if (popupButtons.Count > 0)
            {
                foreach (var b in popupButtons) if (Hit(b.sr, wp)) { Play("Tap"); b.act(); return; }
                return;
            }
            if (CurrentScreen == GameScreen.Lobby)
            {
                foreach (var b in lobbyButtons) if (Hit(b.sr, wp)) { Play("Tap"); b.act(); return; }
                return;
            }
            foreach (var b in hudButtons) if (Hit(b.sr, wp)) { Play("Tap"); b.act(); return; }
            if (gstate != GState.Playing) return;

            // jellies
            for (int i = jellies.Count - 1; i >= 0; i--)
            {
                var j = jellies[i];
                if (j.state != JState.Queue && j.state != JState.Holder) continue;
                if (!Hit(j.sr, wp)) continue;
                OnJellyTapped(j);
                return;
            }
        }

        void OnJellyTapped(Jelly j)
        {
            if (mode == Mode.Propeller) { UsePropeller(j); return; }
            if (mode == Mode.Claw) { UseClaw(j); return; }
            if (j.state == JState.Queue && j.row != 0)
            {
                Toast("Only the front jelly can go");
                return;
            }
            TrySend(UnitOf(j), false);
        }

        // ---- units (linked groups) -------------------------------------------------------------------------------
        List<Jelly> UnitOf(Jelly j)
        {
            var u = new List<Jelly>();
            if (j.group < 0) { u.Add(j); return u; }
            foreach (var m in jellies)
                if (m.group == j.group && m.state != JState.Gone) u.Add(m);
            u.Sort((a, b) => a.col.CompareTo(b.col));
            return u;
        }

        int BeltUsed()
        {
            int n = 0;
            foreach (var j in jellies) if (j.state == JState.Flying || j.state == JState.Belt) n++;
            return n;
        }

        bool TrySend(List<Jelly> unit, bool claw)
        {
            foreach (var m in unit)
            {
                if (m.state == JState.Queue && !claw && m.row != 0) { Toast("Partner is not at the front yet"); return false; }
                if (m.state == JState.Flying || m.state == JState.Belt) return false;
            }
            if (BeltCapacity - BeltUsed() < unit.Count) { Toast("Conveyor is full"); Play("Fail", 0.3f); return false; }
            Play("Tap");
            SendUnit(unit);
            return true;
        }

        void SendUnit(List<Jelly> unit)
        {
            ClearHint();
            Vector3 gate = path.Eval(0f);
            foreach (var j in unit)
            {
                if (j.state == JState.Queue)
                {
                    columns[j.col].Remove(j);
                    LayoutColumn(j.col, false);
                }
                else if (j.state == JState.Holder) { holder[j.slot] = null; }
                j.state = JState.Flying;
                j.t.gameObject.SetActive(true);
                j.sr.color = Color.white;
                j.label.SetColor(Color.white);
                j.sr.sortingOrder = 30;
                float entry = Mathf.Max(Now + 0.30f, nextEntry);
                nextEntry = entry + EntrySpacing;
                j.flyFrom = j.t.position;
                j.flyTo = new Vector3(gate.x, gate.y, 0);
                j.flyStart = Now;
                j.flyDur = entry - Now;
                j.onArrive = EnterBelt;
            }
        }

        void EnterBelt(Jelly j)
        {
            j.state = JState.Belt;
            j.d = 0f;
            belt.Add(j);
        }

        // ---- per-frame jelly update -----------------------------------------------------------------------------
        void UpdateJellies(float dt)
        {
            for (int i = jellies.Count - 1; i >= 0; i--)
            {
                var j = jellies[i];
                switch (j.state)
                {
                    case JState.Queue:
                    case JState.Holder:
                        j.t.position = Vector3.Lerp(j.t.position, j.home, 1f - Mathf.Exp(-14f * dt));
                        {
                            float punch = Mathf.Max(0f, 1f - (Now - j.revealT) / 0.35f);
                            float baseScale = j.state == JState.Holder ? 0.52f : 0.58f;
                            j.t.localScale = Vector3.one * baseScale * (1f + 0.4f * punch * punch);
                            bool head = j.state == JState.Queue && j.row == 0;
                            j.t.rotation = Quaternion.Euler(0f, 0f, head ? Mathf.Sin(Now * 4f + j.col) * 4f : 0f);
                        }
                        break;
                    case JState.Flying:
                        {
                            float k = j.flyDur <= 0.001f ? 1f : (Now - j.flyStart) / j.flyDur;
                            if (k >= 1f)
                            {
                                j.t.position = j.flyTo;
                                var cb = j.onArrive;
                                j.onArrive = null;
                                if (cb != null) cb(j);
                            }
                            else
                            {
                                float e = Mathf.SmoothStep(0f, 1f, k);
                                Vector3 p = Vector3.Lerp(j.flyFrom, j.flyTo, e);
                                p.y += Mathf.Sin(e * Mathf.PI) * 0.35f;
                                j.t.position = p;
                            }
                            break;
                        }
                    case JState.Belt:
                        UpdateBeltJelly(j, dt);
                        break;
                    case JState.Merging:
                        {
                            float k = (Now - j.flyStart) / j.flyDur;
                            if (k >= 1f) { jellies.Remove(j); Shrink(j.t, 0.12f); j.state = JState.Gone; }
                            else
                            {
                                float e = Mathf.SmoothStep(0f, 1f, k);
                                Vector3 p = Vector3.Lerp(j.flyFrom, j.flyTo, e);
                                p.y += Mathf.Sin(e * Mathf.PI) * 0.25f;
                                j.t.position = p;
                            }
                            break;
                        }
                }
            }
        }

        void UpdateBeltJelly(Jelly j, float dt)
        {
            float prev = j.d;
            j.d += BeltSpeed * dt;
            if (j.ammo > 0) FireBetween(j, prev, j.d);
            if (j.state != JState.Belt) return;
            if (j.d >= path.Length) { OnLapEnd(j); return; }
            Vector2 p = path.Eval(j.d);
            j.t.position = new Vector3(p.x, p.y, 0);
        }

        void FireBetween(Jelly j, float a, float b)
        {
            for (int i = 0; i < laneDist.Length; i++)
            {
                float dl = laneDist[i];
                if (dl <= a || dl > b) continue;
                int tx, ty;
                if (grid.TryHit(lapLanes[2 * i], lapLanes[2 * i + 1], j.color, out tx, out ty))
                {
                    j.ammo--;
                    Shoot(j, tx, ty, 0f);
                    j.label.Set(j.ammo.ToString());
                    if (j.ammo <= 0)
                    {
                        j.ammo = 0;
                        OnSpent(j);
                        return;
                    }
                }
            }
        }

        void Shoot(Jelly j, int tx, int ty, float delay)
        {
            if (Now - lastShoot > 0.09f) { Play("Shoot", 0.22f); lastShoot = Now; }
            int idx = ty * level.w + tx;
            var cell = cellObjs[idx];
            cellObjs[idx] = null;
            var go = new GameObject("bullet");
            go.transform.SetParent(fxRoot, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = circleSprite;
            sr.sharedMaterial = spriteMat;
            sr.sortingOrder = 40;
            sr.color = Color.Lerp(Palette.Colors[j.color], Color.white, 0.35f);
            go.transform.localScale = Vector3.one * (cellSize * 1.6f);
            var b = new Bullet { t = go.transform, from = j.t.position, to = CellPos(tx, ty), start = Now + delay, dur = 0.10f, cell = cell };
            go.SetActive(delay <= 0f);
            bullets.Add(b);
        }

        void UpdateBullets()
        {
            for (int i = bullets.Count - 1; i >= 0; i--)
            {
                var b = bullets[i];
                if (Now < b.start) continue;
                if (!b.t.gameObject.activeSelf) b.t.gameObject.SetActive(true);
                float k = (Now - b.start) / b.dur;
                if (k >= 1f)
                {
                    if (b.cell != null) PopCell(b.cell);
                    Kill(b.t.gameObject);
                    bullets.RemoveAt(i);
                }
                else b.t.position = Vector3.Lerp(b.from, b.to, k);
            }
        }

        void PopCell(GameObject cell)
        {
            if (Now - lastPop > 0.04f) { Play("Pop", 0.35f); lastPop = Now; }
            Shrink(cell.transform, 0.12f);
        }

        // ---- spent / lap end -------------------------------------------------------------------------------------
        void OnSpent(Jelly j)
        {
            if (j.group < 0) { Vanish(j); return; }
            CheckGroupDone(j.group);
        }

        void CheckGroupDone(int group)
        {
            if (group < 0) return;
            var members = new List<Jelly>();
            foreach (var m in jellies) if (m.group == group && m.state != JState.Gone) members.Add(m);
            foreach (var m in members) if (m.ammo > 0) return;
            foreach (var m in members) Vanish(m);
        }

        void Vanish(Jelly j)
        {
            if (j.state == JState.Gone) return;
            if (j.state == JState.Queue) { columns[j.col].Remove(j); LayoutColumn(j.col, false); }
            else if (j.state == JState.Holder) holder[j.slot] = null;
            else if (j.state == JState.Belt) belt.Remove(j);
            j.state = JState.Gone;
            jellies.Remove(j);
            Shrink(j.t, 0.18f);
        }

        void OnLapEnd(Jelly j)
        {
            belt.Remove(j);
            if (j.ammo <= 0 && j.group >= 0)
            {
                // spent member of an unfinished group keeps a holder slot
            }
            int slot = -1;
            for (int i = 0; i < holderCap; i++) if (holder[i] == null) { slot = i; break; }
            if (slot < 0) { failedJelly = j; j.state = JState.Flying; j.onArrive = null; j.flyDur = 1e9f; j.flyStart = Now; j.flyFrom = j.flyTo = j.t.position; Fail(); return; }
            holder[slot] = j;
            j.slot = slot;
            j.state = JState.Holder;
            j.home = HolderPos(slot);
            j.t.localScale = Vector3.one * 0.52f;
            j.sr.sortingOrder = 20;
            j.sr.color = j.ammo > 0 ? Color.white : new Color(1, 1, 1, 0.75f);
        }

        // ---- boosters ------------------------------------------------------------------------------------------
        void OnBooster(int which)
        {
            if (gstate != GState.Playing) return;
            if (which == 2) { UseMerger(); return; }
            if (which == 3)
            {
                if (stock[3] <= 0) { Toast("No extra slots left"); return; }
                if (holderCap >= 6) { Toast("Holder is already at max size"); return; }
                stock[3]--;
                holderCap++;
                LayoutHolderSlots();
                Play("ExtraSlot");
                RefreshHud();
                return;
            }
            Mode m = which == 0 ? Mode.Propeller : Mode.Claw;
            if (stock[which] <= 0) { Toast("Out of boosters"); return; }
            if (mode == m) { EndMode(); return; }
            mode = m;
            hintHeld = true;
            Hint(m == Mode.Propeller ? "Propeller: pick a jelly that flies over the edges!" : "Claw: pick any jelly from the queue!");
            RefreshHud();
        }

        void EndMode() { mode = Mode.None; hintHeld = false; Hint(""); RefreshHud(); }

        // ---- Merger: merges same-coloured jellies in the holder (original: ActivateHolderMerge / MergeMachinesByColor) ----
        bool HasMergeOptions()
        {
            var seen = new HashSet<int>();
            for (int i = 0; i < holderCap; i++)
            {
                var j = holder[i];
                if (j == null) continue;
                if (j.ammo <= 0) return true;                 // spent jellies are cleaned up
                if (!seen.Add(j.color)) return true;
            }
            return false;
        }

        void UseMerger()
        {
            if (stock[2] <= 0) { Toast("No mergers left"); return; }
            if (!HasMergeOptions()) { Toast("Nothing to merge in the holder"); return; }

            // 1. linked groups in the holder are broken up, and spent (0 ammo) jellies are removed
            for (int i = 0; i < holderCap; i++)
            {
                var j = holder[i];
                if (j == null) continue;
                j.group = -1;
            }
            for (int i = 0; i < holderCap; i++)
            {
                var j = holder[i];
                if (j == null || j.ammo > 0) continue;
                holder[i] = null;
                j.state = JState.Gone;
                jellies.Remove(j);
                Shrink(j.t, 0.18f);
            }

            // 2. same-colour jellies merge into the one with the most ammo (ammo is added together)
            var byColor = new Dictionary<int, List<Jelly>>();
            for (int i = 0; i < holderCap; i++)
            {
                var j = holder[i];
                if (j == null) continue;
                List<Jelly> l;
                if (!byColor.TryGetValue(j.color, out l)) { l = new List<Jelly>(); byColor[j.color] = l; }
                l.Add(j);
            }
            foreach (var kv in byColor)
            {
                var l = kv.Value;
                if (l.Count < 2) continue;
                Jelly target = l[0];
                foreach (var m in l) if (m.ammo > target.ammo) target = m;
                foreach (var m in l)
                {
                    if (m == target) continue;
                    target.ammo += m.ammo;
                    holder[m.slot] = null;
                    m.state = JState.Merging;
                    m.flyFrom = m.t.position;
                    m.flyTo = target.t.position;
                    m.flyStart = Now;
                    m.flyDur = 0.35f;
                }
                target.label.Set(target.ammo.ToString());
                target.revealT = Now;     // little pop
            }

            // 3. close the gaps
            var kept = new List<Jelly>();
            for (int i = 0; i < holderCap; i++) if (holder[i] != null) kept.Add(holder[i]);
            for (int i = 0; i < holder.Length; i++) holder[i] = null;
            for (int i = 0; i < kept.Count; i++)
            {
                holder[i] = kept[i];
                kept[i].slot = i;
                kept[i].home = HolderPos(i);
            }
            stock[2]--;
            Play("Merger");
            RefreshHud();
        }

        void UsePropeller(Jelly j)
        {
            Reveal(j);
            var targets = new List<Vector2Int>();
            for (int y = 0; y < level.h; y++)
                for (int x = 0; x < level.w; x++)
                    if (grid.c[y * level.w + x] == j.color) targets.Add(new Vector2Int(x, y));
            if (targets.Count == 0) { Toast("Nothing of this colour is left"); return; }
            Vector2 c = new Vector2(level.w * 0.5f, level.h * 0.5f);
            targets.Sort((a, b) => (a - c).sqrMagnitude.CompareTo((b - c).sqrMagnitude));
            int n = Mathf.Min(j.ammo, targets.Count);
            for (int i = 0; i < n; i++)
            {
                var t = targets[i];
                grid.c[t.y * level.w + t.x] = -1;
                grid.remaining--;
                Shoot(j, t.x, t.y, 0.05f + i * 0.025f);
            }
            j.ammo -= n;
            j.label.Set(j.ammo.ToString());
            stock[0]--;
            Play("ClawIn");
            EndMode();
            if (j.ammo <= 0) OnSpent(j);
        }

        void UseClaw(Jelly j)
        {
            Reveal(j);
            var unit = UnitOf(j);
            if (TrySend(unit, true)) { stock[1]--; Play("ClawIn"); EndMode(); }
        }

        // ---- auto player (also acts as a built-in solver for testing) --------------------------------------------------
        /// <summary>Asks the solver for the best next move from the live position.</summary>
        bool PlanLive(out List<Jelly> unit, int budget, bool fallbackBest)
        {
            unit = new List<Jelly>();
            var cols = new List<int[]>[columns.Length];
            for (int c = 0; c < columns.Length; c++)
            {
                cols[c] = new List<int[]>();
                foreach (var j in columns[c]) cols[c].Add(new[] { j.color, j.ammo, j.group });
            }
            var hl = new List<Jelly>();
            var hv = new List<int[]>();
            for (int i = 0; i < holderCap; i++)
                if (holder[i] != null) { hl.Add(holder[i]); hv.Add(new[] { holder[i].color, holder[i].ammo, holder[i].group }); }

            LevelGenerator.Move mv;
            if (!LevelGenerator.PlanNext(grid, cols, hv, holderCap, out mv, budget, fallbackBest)) return false;
            foreach (int c in mv.queueCols) unit.Add(columns[c][0]);
            foreach (int i in mv.holderIdx) unit.Add(hl[i]);
            return unit.Count > 0;
        }

        void AutoStep(float dt)
        {
            autoTimer -= dt;
            if (autoTimer > 0f) return;
            autoTimer = 0.25f;
            if (BeltUsed() > 0) return;     // play one move at a time, exactly like the solver assumes

            List<Jelly> unit;
            if (PlanLive(out unit, 40000, false)) { TrySend(unit, false); return; }
            // no winning plan from here: try the propeller on a leftover jelly
            foreach (var j in jellies)
            {
                if (stock[0] > 0 && (j.state == JState.Queue || j.state == JState.Holder) && j.ammo > 0)
                {
                    mode = Mode.Propeller;
                    UsePropeller(j);
                    return;
                }
            }
        }

        // ---- hint ---------------------------------------------------------------------------------------------------
        /// <summary>Highlights the jelly (or linked group) the solver recommends tapping next.</summary>
        public bool ShowHint()
        {
            if (CurrentScreen != GameScreen.Game || gstate != GState.Playing) return false;
            ClearHint();
            List<Jelly> unit;
            if (!PlanLive(out unit, 4000, true)) { Toast("No good move - try a booster!"); return false; }
            foreach (var j in unit)
            {
                var ring = new GameObject("hint");
                ring.transform.SetParent(j.t, false);
                var sr = ring.AddComponent<SpriteRenderer>();
                sr.sprite = circleSprite;
                sr.sharedMaterial = spriteMat;
                sr.color = new Color(1f, 0.95f, 0.3f, 0.75f);
                sr.sortingOrder = 19;
                ring.transform.localScale = Vector3.one * 2.9f;
                hintRings.Add(ring);
                hintTargets.Add(j);
            }
            hintUntil = Now + 8f;
            Hint(unit.Count > 1 ? "Tap one of the glowing jellies" : "Tap the glowing jelly");
            hintHeld = true;
            return true;
        }

        readonly List<Jelly> hintTargets = new List<Jelly>();

        void ClearHint()
        {
            foreach (var r in hintRings) Kill(r);
            hintRings.Clear();
            hintTargets.Clear();
            if (hintLabel != null && hintHeld && mode == Mode.None) { hintHeld = false; Hint(""); }
        }

        void UpdateHint()
        {
            if (hintRings.Count == 0) return;
            if (Now > hintUntil) { ClearHint(); return; }
            float k = 2.9f + 0.4f * Mathf.Sin(Now * 7f);
            foreach (var r in hintRings) if (r != null) r.transform.localScale = Vector3.one * k;
        }

        // ---- end of level -----------------------------------------------------------------------------------------
        static readonly string[] Praise = { "STELLAR!", "PHENOMENAL!", "IMPECCABLE!", "TRIUMPHANT!", "MAGNIFICENT!", "OUTSTANDING!" };

        class PopBtn
        {
            public string text;
            public Action act;
            public Sprite sprite;
        }

        void Win()
        {
            gstate = GState.Won;
            Play("Win");
            Schedule(0.7f, ShowWin);
        }

        void ShowWin()
        {
            OpenPopup(Praise[UnityEngine.Random.Range(0, Praise.Length)], "Level " + levelNum + " cleared!", null,
                new PopBtn
                {
                    text = "Claim 30",
                    act = () =>
                    {
                        coins += 30;
                        PlayerPrefs.SetInt("coins", coins);
                        Play("Coin");
                        LoadLevel(levelNum + 1);
                    }
                });
        }

        void Fail()
        {
            if (gstate != GState.Playing) return;
            gstate = GState.Failed;
            Play("Fail");
            Schedule(0.5f, ShowFail);
        }

        // Fail flow observed in the original: "Out of Space!" -> (close) "Are You Sure? You will lose a life!" -> (close) level card.
        void ShowFail()
        {
            OpenPopup("Out of Space!", "Clear the conveyor and free up a slot\nto keep playing!", ShowAreYouSure,
                new PopBtn { text = "Play On  " + PlayOnCost, act = PlayOn });
        }

        void ShowAreYouSure()
        {
            OpenPopup("Are You Sure?", "You will lose a life!", () => { Lives.Lose(); ShowLevelCard(); },
                new PopBtn { text = "Play On  " + PlayOnCost, act = PlayOn });
        }

        void ShowLevelCard()
        {
            var buttons = new List<PopBtn>();
            if (Lives.Count > 0) buttons.Add(new PopBtn { text = "Restart", act = () => LoadLevel(levelNum) });
            else buttons.Add(new PopBtn { text = "Get Lives", act = ShowNoLives });
            OpenPopup("Level " + levelNum, "Lives left: " + Lives.Count + "/" + Lives.Max, ShowLobby, buttons.ToArray());
        }

        /// <summary>Continue after "Out of Space": costs coins and adds one extra holder slot (effect inferred).</summary>
        void PlayOn()
        {
            if (coins < PlayOnCost) { Toast("Not enough coins"); return; }
            coins -= PlayOnCost;
            PlayerPrefs.SetInt("coins", coins);
            holderCap = Mathf.Min(7, holderCap + 1);
            LayoutHolderSlots();
            if (failedJelly != null)
            {
                int slot = -1;
                for (int i = 0; i < holderCap; i++) if (holder[i] == null) { slot = i; break; }
                if (slot >= 0)
                {
                    var j = failedJelly;
                    holder[slot] = j;
                    j.slot = slot;
                    j.state = JState.Holder;
                    j.home = HolderPos(slot);
                    j.t.localScale = Vector3.one * 0.52f;
                    j.sr.sortingOrder = 20;
                }
                failedJelly = null;
            }
            gstate = GState.Playing;
            ClearPopup();
            RefreshHud();
            Play("ExtraSlot");
        }

        void ShowPause()
        {
            if (gstate != GState.Playing) return;
            OpenPopup("Paused", "Leaving the level costs a life", ClearPopup,
                new PopBtn { text = "Resume", act = ClearPopup },
                new PopBtn { text = "Quit", act = () => { Lives.Lose(); ShowLobby(); }, sprite = S("Art/UI/Lobby_PlayButton_Red") });
        }

        void ShowNoLives()
        {
            var buttons = new List<PopBtn>();
            if (coins >= Lives.RefillCost)
                buttons.Add(new PopBtn
                {
                    text = "Refill  " + Lives.RefillCost,
                    act = () =>
                    {
                        coins -= Lives.RefillCost;
                        PlayerPrefs.SetInt("coins", coins);
                        Lives.RefillAll();
                        ClearPopup();
                        if (CurrentScreen == GameScreen.Lobby) RefreshLobby();
                    }
                });
            OpenPopup("Out of Lives", "Next life in " + Lives.Format(Lives.SecondsToNext), ClearPopup, buttons.ToArray());
        }

        void OpenPopup(string title, string sub, Action onClose, params PopBtn[] buttons)
        {
            ClearPopup();
            float extra = Mathf.Max(0, buttons.Length - 1) * 1.3f;
            var dim = MakeSprite(popupRoot, whiteSprite, new Vector3(0, 0, 0), 1f, 200, new Color(0, 0, 0, 0.7f));
            dim.transform.localScale = new Vector3(40f, 40f, 1f);
            var panel = MakeSprite(popupRoot, whiteSprite, new Vector3(0, 1.2f - extra * 0.5f, 0), 1f, 201, new Color(0.13f, 0.28f, 0.75f, 1f));
            panel.transform.localScale = new Vector3(6.6f, 4.4f + extra, 1f);
            float top = 1.2f - extra * 0.5f + (4.4f + extra) * 0.5f;
            MakeLabel(popupRoot, title, 0.1f, new Color(1f, 0.85f, 0.2f), 203, new Vector3(0, top - 0.7f, 0));
            MakeLabel(popupRoot, sub, 0.045f, Color.white, 203, new Vector3(0, top - 1.9f, 0));
            for (int i = 0; i < buttons.Length; i++)
            {
                float y = -0.25f - i * 1.3f;
                var bs = MakeSprite(popupRoot, buttons[i].sprite != null ? buttons[i].sprite : S("Art/UI/Lobby_PlayButton_Green"), new Vector3(0, y, 0), 0.7f, 202);
                MakeLabel(popupRoot, buttons[i].text, 0.055f, Color.white, 204, new Vector3(0, y - 0.03f, 0));
                popupButtons.Add(new Btn { sr = bs, act = buttons[i].act, go = bs.gameObject });
            }
            if (onClose != null)
            {
                var x = MakeSprite(popupRoot, S("Art/UI/Button_Close"), new Vector3(3.1f, top - 0.1f, 0), 0.5f, 205);
                popupButtons.Add(new Btn { sr = x, act = onClose, go = x.gameObject });
            }
        }

        void ClearPopup()
        {
            popupButtons.Clear();
            for (int i = popupRoot.childCount - 1; i >= 0; i--) Kill(popupRoot.GetChild(i).gameObject);
        }

        // ---- lobby -------------------------------------------------------------------------------------------------
        void BuildLobby()
        {
            lobbyRoot = new GameObject("Lobby").transform;
            var bg = MakeSprite(lobbyRoot, S("Art/UI/Lobby_BG"), Vector3.zero, 1f, -50);
            bg.transform.localScale = new Vector3(8f, 2200f, 1f); // 128x1 gradient strip stretched over the screen

            // title: one coloured letter at a time
            string title = "JELLY BUSTERS";
            float x0 = -(title.Length - 1) * 0.31f;
            for (int i = 0; i < title.Length; i++)
            {
                if (title[i] == ' ') continue;
                var c = Palette.Colors[(i * 3) % 9];
                MakeLabel(lobbyRoot, title[i].ToString(), 0.2f, c, 10, new Vector3(x0 + i * 0.62f, 5.6f + (i % 2 == 0 ? 0.08f : -0.08f), 0));
            }
            MakeLabel(lobbyRoot, "PUZZLE GAME", 0.06f, Color.white, 10, new Vector3(0, 4.75f, 0));

            // top bar: lives (left), coins (right)
            var livesPill = MakeSprite(lobbyRoot, whiteSprite, new Vector3(-2.4f, 7.45f, 0), 1f, 50, new Color(0.1f, 0.1f, 0.15f, 0.75f));
            livesPill.transform.localScale = new Vector3(3.6f, 0.7f, 1f);
            for (int i = 0; i < Lives.Max; i++)
            {
                var h = MakeSprite(lobbyRoot, S("Art/UI/Heart_Icon"), new Vector3(-3.75f + i * 0.5f, 7.45f, 0), 0.28f, 52);
                lobbyHearts.Add(h);
            }
            lobbyTimerLabel = MakeLabel(lobbyRoot, "", 0.04f, Color.white, 53, new Vector3(-1.15f, 7.45f, 0));
            var coinPill = MakeSprite(lobbyRoot, whiteSprite, new Vector3(2.7f, 7.45f, 0), 1f, 50, new Color(0.1f, 0.1f, 0.15f, 0.75f));
            coinPill.transform.localScale = new Vector3(2.2f, 0.7f, 1f);
            MakeSprite(lobbyRoot, S("Art/UI/Coin_1"), new Vector3(1.9f, 7.45f, 0), 0.55f, 52);
            lobbyCoinLabel = MakeLabel(lobbyRoot, "900", 0.05f, Color.white, 53, new Vector3(2.85f, 7.45f, 0));

            // jelly parade
            for (int i = 0; i < 6; i++)
            {
                var jr = MakeSprite(lobbyRoot, S("Art/Jellies/Jelly_" + new[] { 0, 1, 2, 3, 4, 5 }[i]), new Vector3(-3.1f + i * 1.24f, 2.2f, 0), 0.55f, 20);
                lobbyJellies.Add(jr.transform);
            }

            // level + play
            lobbyLevelLabel = MakeLabel(lobbyRoot, "Level 1", 0.09f, Color.white, 10, new Vector3(0, 0.1f, 0));
            lobbyLivesLabel = MakeLabel(lobbyRoot, "", 0.045f, Color.white, 10, new Vector3(0, -0.75f, 0));
            var play = MakeSprite(lobbyRoot, S("Art/UI/Lobby_PlayButton_Green"), new Vector3(0, -2.5f, 0), 1.5f, 30);
            MakeLabel(lobbyRoot, "PLAY", 0.11f, Color.white, 31, new Vector3(0, -2.55f, 0));
            lobbyButtons.Add(new Btn { sr = play, act = OnPlayPressed, go = play.gameObject });

            // booster stock
            string[] icons = { "Propeller", "Claw", "Merger", "Add_Slot" };
            for (int i = 0; i < 4; i++)
            {
                float x = -2.7f + i * 1.8f;
                MakeSprite(lobbyRoot, S("Art/UI/Booster_Button"), new Vector3(x, -5.6f, 0), 0.5f, 30);
                MakeSprite(lobbyRoot, S("Art/UI/Booster_Icon_" + icons[i]), new Vector3(x, -5.58f, 0), 0.25f, 31);
                lobbyBoosterLabels.Add(MakeLabel(lobbyRoot, "x3", 0.045f, Color.white, 32, new Vector3(x, -6.4f, 0)));
            }
            // sound toggle
            var snd = MakeSprite(lobbyRoot, S("Art/UI/Lobby_PlayButton_Blue"), new Vector3(0f, -7.0f, 0), 0.55f, 30);
            soundLabel = MakeLabel(lobbyRoot, soundOn ? "Sound: ON" : "Sound: OFF", 0.045f, Color.white, 31, new Vector3(0f, -7.02f, 0));
            lobbyButtons.Add(new Btn { sr = snd, act = ToggleSound, go = snd.gameObject });
            lobbyRoot.gameObject.SetActive(false);
        }

        void ToggleSound()
        {
            soundOn = !soundOn;
            PlayerPrefs.SetInt("sound", soundOn ? 1 : 0);
            music.mute = !soundOn;
            soundLabel.Set(soundOn ? "Sound: ON" : "Sound: OFF");
        }

        readonly List<Label> lobbyBoosterLabels = new List<Label>();

        public void ShowLobby()
        {
            ClearLevel();
            CurrentScreen = GameScreen.Lobby;
            gstate = GState.Playing;
            staticRoot.gameObject.SetActive(false);
            uiRoot.gameObject.SetActive(false);
            lobbyRoot.gameObject.SetActive(true);
            RefreshLobby();
        }

        void StartLevel(int n)
        {
            CurrentScreen = GameScreen.Game;
            lobbyRoot.gameObject.SetActive(false);
            staticRoot.gameObject.SetActive(true);
            uiRoot.gameObject.SetActive(true);
            LoadLevel(n);
        }

        void OnPlayPressed()
        {
            if (Lives.Count <= 0) { ShowNoLives(); return; }
            StartLevel(levelNum);
        }

        void RefreshLobby()
        {
            lobbyCoinLabel.Set(coins.ToString());
            lobbyLevelLabel.Set("Level " + levelNum);
            int lives = Lives.Count;
            for (int i = 0; i < lobbyHearts.Count; i++)
                lobbyHearts[i].sprite = S(i < lives ? "Art/UI/Heart_Icon" : "Art/UI/Heart_Icon_Off");
            int sec = Lives.SecondsToNext;
            lobbyTimerLabel.Set(lives >= Lives.Max ? "FULL" : Lives.Format(sec));
            lobbyLivesLabel.Set(lives > 0 ? "" : "No lives left!");
            int[] stockIdx = { 0, 1, 2, 3 };
            for (int i = 0; i < lobbyBoosterLabels.Count; i++) lobbyBoosterLabels[i].Set("x" + stock[stockIdx[i]]);
        }

        float lobbyRefreshAt;
        void UpdateLobby(float dt)
        {
            for (int i = 0; i < lobbyJellies.Count; i++)
            {
                var p = lobbyJellies[i].position;
                p.y = 2.2f + Mathf.Sin(Now * 3f + i * 0.9f) * 0.18f;
                lobbyJellies[i].position = p;
            }
            if (Now >= lobbyRefreshAt) { lobbyRefreshAt = Now + 1f; RefreshLobby(); }
        }

        // ---- debug hooks (used for scripted verification) -----------------------------------------------------------
        public void TapWorld(Vector3 wp) { OnTap(wp); }
        public static Vector3 PausePos { get { return new Vector3(3.55f, 7.45f, 0f); } }
        public static Vector3 PopupClosePos { get { return new Vector3(3.1f, 3.3f, 0f); } }
        public static Vector3 LobbyPlayPos { get { return new Vector3(0f, -2.5f, 0f); } }
        public static Vector3 PopupButtonPosN(int i) { return new Vector3(0f, -0.25f - i * 1.3f, 0f); }
        public int Coins { get { return coins; } set { coins = value; PlayerPrefs.SetInt("coins", coins); } }
        public Vector3 HolderJellyPos(int slot) { return holder[slot].home; }
        public string HintText { get { return hintLabel.main.text; } }
        public string DebugHolder() { var sb = new System.Text.StringBuilder(); for (int i = 0; i < holder.Length; i++) sb.Append(holder[i] == null ? "-" : holder[i].state + "@" + holder[i].home.x.ToString("0.0")).Append(' '); return sb.ToString(); }
        public int HolderCount(int color) { int n = 0; foreach (var h in holder) if (h != null && h.color == color) n++; return n; }
        public int HolderAmmo(int color) { int n = 0; foreach (var h in holder) if (h != null && h.color == color) n += h.ammo; return n; }
        public void DebugAddHolder(int color, int ammo, int group) { for (int i = 0; i < holderCap; i++) if (holder[i] == null) { var j = NewJelly(color, ammo, group); j.state = JState.Holder; j.slot = i; holder[i] = j; j.home = HolderPos(i); j.t.position = j.home; j.t.localScale = Vector3.one * 0.52f; return; } }
        public void DebugClearHolder() { for (int i = 0; i < holder.Length; i++) if (holder[i] != null) { var j = holder[i]; holder[i] = null; jellies.Remove(j); Kill(j.t.gameObject); } }
        public static Vector3 HintButtonPos { get { return new Vector3(2.15f, 7.45f, 0f); } }
        public static Vector3 SoundButtonPos { get { return new Vector3(0f, -7.0f, 0f); } }
        public bool SoundOn { get { return soundOn; } }
        public int HintCount { get { return hintTargets.Count; } }
        public Vector3 HintTargetPos(int i) { return hintTargets[i].t.position; }
        public bool PopupOpen { get { return popupButtons.Count > 0; } }
        public void StartLevelForTest(int n) { StartLevel(n); }
        public int HolderUsed { get { int c = 0; foreach (var h in holder) if (h != null) c++; return c; } }
        public void ForceHolderFull() { for (int i = 0; i < holderCap; i++) if (holder[i] == null) { var j = NewJelly(0, 5, -1); j.state = JState.Holder; j.slot = i; holder[i] = j; j.home = HolderPos(i); j.t.position = j.home; } }
        public Vector3 JellyHome(int col, int row) { return columns[col][row].home; }
        public int ColumnCount(int col) { return columns[col].Count; }
        public int CellsLeft { get { return grid.remaining; } }
        public int HiddenCount { get { int n = 0; foreach (var j in jellies) if (j.hidden) n++; return n; } }
        public int LevelNumber { get { return levelNum; } }
        public int HolderCap { get { return holderCap; } }
        public int BeltCount { get { return BeltUsed(); } }
        public int StockOf(int i) { return stock[i]; }
        public static Vector3 BoosterPos(int i) { return new Vector3(-3f + 2f * i, BoosterY, 0f); }
        public static Vector3 PopupButtonPos { get { return new Vector3(0f, -0.25f, 0f); } }

        public string DebugState()
        {
            return string.Format("level={0} state={1} cellsLeft={2} jellies={3} belt={4} holder={5}/{6} auto={7}",
                levelNum, gstate, grid != null ? grid.remaining : -1, jellies.Count, BeltUsed(),
                System.Array.FindAll(holder, h => h != null).Length, holderCap, auto);
        }
    }
}
