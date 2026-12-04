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
        public int iceColor = -1, iceAmmo, iceGroup = -1;   // jelly frozen inside an ice block (real levels)
        public JState state;
        public int col, row, slot;
        public Transform t;
        public SpriteRenderer sr;
        public Label label;
        public Vector3 home;          // where it rests (queue / holder)
        public float d;               // distance along belt
        public Vector3 idleOffset;    // visual offset from idle breathing (pivot at the bottom)
        public float phase, popT = -10f, wiggleT = -10f, flyBase, beltScale;
        public int lapHits;
        public float sizeMul = 1f;   // blockers in a queue slot (ice, cone) are scaled to the real game's size
        public SkinnedMeshRenderer mesh;        // real-time 3D body (original ShooterDemon mesh); the sprite stays as the hit area
        public MaterialPropertyBlock mpb;
        public float lastDim = -1f;
        public Vector3 flyFrom, flyTo;
        public float flyStart, flyDur;
        public Action<Jelly> onArrive;
        public bool hidden;
        public int order = 1000000;   // position in the generated solution (solver tie-break)
        public int ice;               // > 0: this is an ice block with that many jellies left to melt
        public bool crate;            // with ice > 0: a crate instead, broken by clearing "ice" jellies of crateColor (-1 = any)
        public int crateColor = -1;
        public Color tint = Color.white;   // sprite tint kept by the queue layout (cone, crate)
        public int weight = -1;       // >= 0 (with ice > 0): a weight of this colour
        public int[] layers; public int layer;   // nesting doll: next colour layers (colour, ammo, ...); layer = pairs used
        public bool layerPause;
        public int half;              // yin & yang half jelly: 1 white, 2 black
        public int flip;              // locked jellies: 1 unlocked, 2 locked (swaps on every send while in the queue)
        public SpriteRenderer lockIcon;       // a layer was used up on the belt: the new colour waits for the holder
        public List<SpriteRenderer> pips;
        public int mower = -1;        // >= 0: the lawnmower of hedge (wall) index mower; drives off at the head of its column
        public bool Blocker { get { return ice > 0 || cone > 0 || mower >= 0; } }   // ice, crate, weight, cone, mower
        public bool firework;         // Firework pre-booster item sitting in the holder
        public int cone;              // > 0: this is a cone locking the column until that many picture cells are destroyed
        public float revealT = -10f;
        public bool prop;             // flying with the Propeller booster (moved by UpdatePropeller)
    }

    public class Label
    {
        public TextMesh main, shadow;
        public TextMesh[] ring;      // optional outline copies
        public void Set(string s) { main.text = s; shadow.text = s; if (ring != null) foreach (var r in ring) r.text = s; }
        public void SetColor(Color c)
        {
            main.color = c; var s = shadow.color; s.a = c.a; shadow.color = s;
            if (ring != null) foreach (var r in ring) { var rc = r.color; rc.a = c.a; r.color = rc; }
        }
        Color edge0; bool edgeSaved;
        /// <summary>Back-row look (real game): the number tinted by the jelly, as if seen inside it - a pale tint of the body
        /// colour with an outline in a deeper shade of it, fully opaque. Pass null to restore the normal white/dark number.</summary>
        public void SetInside(Color? body)
        {
            if (!edgeSaved) { edge0 = shadow.color; edgeSaved = true; }
            Color face = body.HasValue ? Color.Lerp(body.Value, Color.white, 0.55f) : Color.white;
            Color edge = body.HasValue ? Color.Lerp(body.Value, Color.black, 0.35f) : edge0;
            main.color = face; shadow.color = edge;
            if (ring != null) foreach (var r in ring) r.color = edge;
        }
        public void SetOrder(int o)
        {
            shadow.GetComponent<MeshRenderer>().sortingOrder = o; main.GetComponent<MeshRenderer>().sortingOrder = o + 1;
            if (ring != null) foreach (var r in ring) r.GetComponent<MeshRenderer>().sortingOrder = o;
        }
    }

    public class Btn
    {
        public SpriteRenderer sr;
        public Action act;
        public GameObject go;
    }

    class Bullet
    {
        public Transform t, trail;
        public Vector3 from, to;
        public float start, dur;
        public GameObject cell;
    }

    public class JellyGame : MonoBehaviour
    {
        public static JellyGame Instance;

        // ---- layout ------------------------------------------------------------------------------------------
        const float FrameScale = BeltGeometry.FrameScale;
        // The original draws the level view (background, conveyor, holder slots) with a lit sprite shader under a white
        // directional light plus ambient; measured on hud_static2.png the art shows 11-18 % brighter than its texture
        // (background 121,108,108 -> 137,124,127), slightly more in blue. Sprite colours above 1 reproduce that.
        static readonly Color LevelLit = new Color(1.13f, 1.14f, 1.17f, 1f);
        static readonly Vector2 FrameCenter = BeltGeometry.FrameCenter;
        const float PxW = 0.01f * FrameScale;
        static float BeltSpeed { get { return BeltGeometry.Speed; } }
        static float EntrySpacing { get { return BeltGeometry.EntrySpacing; } }
        readonly ScenarioPlayer scen = new ScenarioPlayer();
        int BeltCapacity = 5;            // 6 with the Extra Skateboard pre-booster (belt counter 6/6)
        // Measured on the real game (BlueStacks, 900x1600) and the original Level View prefab: camera ortho size 8.3,
        // holder slots / queue rows / queue columns all 1.3 apart, holder at y -3.25, first queue row at y -4.5.
        const float HolderY = -3.25f;
        const float QueueY0 = -4.61f;            // real first row centre y 1246 px
        const float RowSpacing = 1.3f;
        const float ColSpacing = 1.3f;
        const float HolderSpacing = 1.3f;
        const int VisibleRows = 2;      // the real game shows two rows; the third hides behind the booster bar
        const float BoosterY = -7.16f;
        const float BoosterDX = 1.56f;
        const float HudY = 7.408f;          // real: y 86 px
        const float JellyQueueScale = 0.81f;     // real queue jelly 113 x 116 px
        const float JellyHolderScale = 0.72f;

        Vector2 P(float px, float py) { return BeltGeometry.P(px, py); }

        // ---- state -------------------------------------------------------------------------------------------
        Camera cam;
        Material spriteMat, cellMat, jellyMat, jellyOutlineMat;
        Mesh jellyMesh;
        public static bool Use3DJellies = true;
        Font font;
        Sprite whiteSprite, cellSprite, circleSprite, trailSprite, cellFrontSprite, cellShadowSprite;
        readonly Dictionary<string, Sprite> spriteCache = new Dictionary<string, Sprite>();
        readonly Dictionary<string, AudioClip> clipCache = new Dictionary<string, AudioClip>();
        AudioSource sfx, music;

        BeltPath path;
        float[] laneDist;
        int[] lapLanes;

        LevelData level;
        BoardGrid grid;
        GameObject[] cellObjs;
        GameObject[] cellViews;       // every visible cube (cellObjs empties at shoot time, this at pop time)
        GameObject[] cellFronts;      // its front face, shown while the cell below is empty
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
        class WallView { public Transform t; public Label label; public bool hedge, wires; public List<Transform> cups; }
        readonly Dictionary<int, WallView> wallViews = new Dictionary<int, WallView>();

        public enum GState { Playing, Won, Failed }
        public GState gstate = GState.Playing;
        enum Mode { None, Propeller, Claw }
        Mode mode = Mode.None;

        int levelNum = 1;
        int coins = 900;
        int[] stock = { 3, 3, 3, 1 }; // propeller, claw, merger(unused), +1
        public bool auto;
        float autoTimer;
        float lastPop, lastShoot, deadlockCheckAt, cleanupAt;
        bool soundOn = true;
        Label soundLabel;
        readonly List<GameObject> hintRings = new List<GameObject>();
        float hintUntil;

        Label coinLabel, levelLabel, hintLabel, lobbyMetaLabel;
        List<Btn> hudButtons = new List<Btn>();
        List<Btn> popupButtons = new List<Btn>();
        Btn propBtn, clawBtn, mergerBtn, slotBtn;
        Transform boosterRoot;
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
            Instance = this;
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
            cam.backgroundColor = new Color(0.29f, 0.24f, 0.25f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.transform.position = new Vector3(0, 0, -10);
            float aspect = AspectOverride > 0f ? AspectOverride : (float)Screen.width / Mathf.Max(1, Screen.height);
            // tall phones: keep the 9:16 width (4.67 / aspect) but zoom the play area in up to 11 % so it uses the extra
            // height; the belt still has side margin (only the gate box, which already runs off the left edge, is trimmed)
            float fitW = 4.67f / Mathf.Max(0.3f, aspect);
            cam.orthographicSize = Mathf.Max(8.3f, fitW / Mathf.Clamp(fitW / 8.3f, 1f, 1.11f));
            if (AspectOverride > 0f) cam.aspect = AspectOverride;     // tests / captures: canvases are sized from cam.aspect

            // A material asset in Resources (created by JellyTools) guarantees the shader is included in player builds;
            // Shader.Find alone fails in builds when no asset references the shader.
            spriteMat = Resources.Load<Material>("SpriteUnlit");
            cellMat = Resources.Load<Material>("CellSprite");
            jellyMat = Resources.Load<Material>("JellyLit");
            jellyOutlineMat = Resources.Load<Material>("JellyOutline");
            jellyMesh = Resources.Load<Mesh>("Meshes/ShooterDemon");
            if (spriteMat == null)
            {
                var sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                spriteMat = new Material(sh);
            }
            if (cellMat == null)
            {
                var csh = Shader.Find("JellyBusters/CellSprite");
                cellMat = csh != null ? new Material(csh) : spriteMat;
            }
            font = Resources.Load<Font>("Fonts/Lato-Black");
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            whiteSprite = MakeWhite();
            cellSprite = MakeCellSprite();
            cellFrontSprite = MakeCellFrontSprite();
            cellShadowSprite = MakeCellShadowSprite();
            circleSprite = MakeCircle();
            trailSprite = MakeTrail();

            SoundBank.Init(gameObject);
            SoundBank.SetEnabled(soundOn);
            SoundBank.SetMusicOn(PlayerPrefs.GetInt("music", 1) == 1);
            SoundBank.SetMusic("InLevelMusic");
            AnimLib.Load();
            idleClip = AnimLib.Clip("Shooter_Idle");
            cellClip = AnimLib.Clip("Cell_Destroy_Animation");
            takenClip = AnimLib.Clip("Skateboard_Queue_Taken");
            moveInClip = AnimLib.Clip("Level_View_Move_In");
            scen.OnEvent = OnScenarioEvent;

            pictures = PictureLibrary.Load();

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
            SoundBank.Play(name, Now);      // volumes come from the original's data (SoundBank), not from the call site
        }

        // scenario events: sound / haptic (the original's PlaySoundCommand / HapticFeedbackCommand)
        void OnScenarioEvent(ScenarioEvent e, object owner)
        {
            if (e.type == "sound") SoundBank.Play(e.arg, Now);
            else if (e.type == "haptic")
            {
                HapticType h;
                if (System.Enum.TryParse(e.arg, out h)) Haptics.Play(h, Now);
            }
        }

        public void PlayScenario(string name, object owner) { scen.Play(name, owner, Now); }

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

        // Cell sprite: a rounded 3D "pillow" lit per pixel (normals from a height field), imitating the original's lit voxel mesh with its
        // black outline pass. Texture channels: R = diffuse shade, G = specular, A = coverage (read by the JellyBusters/CellSprite shader).
        // Cell cube, matched to the real board (hud_static2.png, level 17, cell ~18 px): the face is the plain palette colour
        // (measured faces equal or slightly brighter than the palette), a 1 px dark seam between cubes, a small corner radius,
        // a 2-3 px bevel that is darker on the left / bottom and lighter on the top / right, and a short light streak low on
        // the face. The texture is linear (not sRGB) so shade 1.0 really leaves the colour unchanged.
        static float CellHeight(float u, float v, out float outline, out float cover)
        {
            float px = u - 0.5f, py = v - 0.5f, r = 0.07f;
            float qx = Mathf.Abs(px) - (0.5f - r), qy = Mathf.Abs(py) - (0.5f - r);
            float d = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
            cover = Mathf.Clamp01(1.5f - d * 64f);                         // opaque to the cell edge: no background gaps
            float e = -d;
            const float thick = 0.022f;                                    // ~1 px seam at 18 px per cell
            outline = Mathf.Clamp01((thick - e) * 64f + 0.5f);
            // separable rounded edges (no diagonal creases): each side rises over ~4 px to the flat face
            float ex = Mathf.Min(u, 1f - u) - thick, ey = Mathf.Min(v, 1f - v) - thick;
            float sx = Mathf.Clamp01(ex / 0.2f), sy = Mathf.Clamp01(ey / 0.2f);
            sx = 1f - (1f - sx) * (1f - sx); sy = 1f - (1f - sy) * (1f - sy);
            return sx * sy;
        }

        // real faces: palette colour, except near-black which the original shows as a lifted charcoal (measured 52,59,63)
        // Real cube face colours measured on the level 17 board (hud_static2.png, 3x3 at the flat centre of each cube);
        // the real renderer shifts some hues (pink bluer, orange redder), so a single curve can't reproduce them.
        static readonly Dictionary<string, Color32> RealFace = new Dictionary<string, Color32>
        {
            { "03_orange", new Color32(253, 134, 0, 255) },
            { "04_yellow", new Color32(255, 214, 6, 255) },      // golden (cube profile 255,206..226,1)
            { "08_pink", new Color32(241, 0, 135, 255) },
            { "19_cyan", new Color32(0, 239, 253, 255) },
            { "22_green", new Color32(77, 245, 64, 255) },
            { "28_white", new Color32(243, 243, 243, 255) },
            { "31_black", new Color32(49, 57, 61, 255) },
            { "32_green", new Color32(45, 105, 65, 255) },
        };

        static Color CellFace(int c)
        {
            if (RealFace.TryGetValue(Palette.Names[c], out var rf)) return (Color)rf;
            var k = Palette.Colors[c];
            if (k.r + k.g + k.b < 0.35f) return new Color(52 / 255f, 59 / 255f, 63 / 255f);
            float l = 0.3f * k.r + 0.59f * k.g + 0.11f * k.b;           // real faces are more saturated (orange 253,134,0)
            const float sat = 1.3f;
            return new Color(Mathf.Clamp01(l + (k.r - l) * sat), Mathf.Clamp01(l + (k.g - l) * sat), Mathf.Clamp01(l + (k.b - l) * sat), 1f);
        }

        static Sprite MakeCellSprite()
        {
            const int N = 64;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false, true);   // linear data
            Vector3 L = new Vector3(0.6f, -0.55f, 0.58f).normalized;         // real (12x zoom of level 17): dark top + left bands, light bottom + right
            Vector3 H = (L + new Vector3(0, 0, 1)).normalized;
            float flat = Vector3.Dot(new Vector3(0, 0, 1), L);
            const float eps = 1f / N;
            for (int y = 0; y < N; y++)
            {
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N, v = (y + 0.5f) / N;
                    float ol, cv, o2;
                    float h = CellHeight(u, v, out ol, out cv);
                    float hx = CellHeight(u + eps, v, out o2, out o2) - CellHeight(u - eps, v, out o2, out o2);
                    float hy = CellHeight(u, v + eps, out o2, out o2) - CellHeight(u, v - eps, out o2, out o2);
                    Vector3 n = new Vector3(-hx * 2.2f, -hy * 2.2f, 1f).normalized;
                    float diff = 1.03f + 1.15f * (Vector3.Dot(n, L) - flat);         // flat face = 1.03 x palette colour; real left edge ~0.7
                    float spec = Mathf.Pow(Mathf.Max(0f, Vector3.Dot(n, H)), 12f) * 0.35f * (1f - h);   // whitish highlight on the lit (right / top) bevel
                    float gx = (u - 0.5f) / 0.27f, gy = (v - 0.33f) / 0.055f;       // wide soft whitish streak ~2/3 down the face
                    float streak = Mathf.Clamp01(1f - (gx * gx + gy * gy)); streak = streak * streak * 0.55f;
                    spec = Mathf.Max(spec, streak);
                    bool corner = (u < 0.08f || u > 0.92f) && (v < 0.08f || v > 0.92f);
                    float shade = Mathf.Lerp(diff, corner ? 0.05f : 0.16f, ol);      // seam: the cube's colour darkened (real 176,43,0 on orange), black only at the corners
                    spec *= 1f - ol;
                    t.SetPixel(x, y, new Color(Mathf.Clamp01(shade * 0.8f), Mathf.Clamp01(spec), 0f, cv));   // R stored /1.25 so shade > 1 fits
                }
            }
            t.Apply();
            t.filterMode = FilterMode.Bilinear;
            return Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
        }

        // front face of a cube: a darker, saturated band (top 0.82 -> bottom 0.66 of the colour, real 25,140,240 under cyan)
        // with the black seam along its sides and bottom; same R=shade/1.25, G=spec, A=cover encoding as the top face
        static Sprite MakeCellFrontSprite()
        {
            const int W = 64, H = 42;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false, true);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = (x + 0.5f) / W, v = (y + 0.5f) / H;        // v = 1 at the top (touching the top face)
                    float shade = Mathf.Lerp(0.42f, 0.55f, v);                 // deep: real cyan front 25,140,240
                    shade *= 0.92f + 0.08f * Mathf.Clamp01(u * 3f);    // a touch darker at the left edge
                    bool seam = u < 0.025f || u > 0.975f || v < 0.06f;
                    if (seam) shade = 0.04f;
                    t.SetPixel(x, y, new Color(Mathf.Clamp01(shade * 0.8f), 0f, 0f, 1f));
                }
            t.wrapMode = TextureWrapMode.Clamp;
            t.Apply();
            t.filterMode = FilterMode.Bilinear;
            return Sprite.Create(t, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), W);     // 1 x 0.66 units; scaled to 1 x CellFrontH
        }

        // blurred square used as a cube's drop shadow (1 x 1 unit core with a soft falloff to the sprite edge)
        static Sprite MakeCellShadowSprite()
        {
            const int N = 48;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = Mathf.Abs((x + 0.5f) / N - 0.5f) * 2f, v = Mathf.Abs((y + 0.5f) / N - 0.5f) * 2f;
                    float tu = Mathf.Clamp01((u - 0.55f) / 0.45f), tv = Mathf.Clamp01((v - 0.55f) / 0.45f);
                    float a = (1f - tu * tu * (3f - 2f * tu)) * (1f - tv * tv * (3f - 2f * tv));   // solid core, soft edge
                    t.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            t.wrapMode = TextureWrapMode.Clamp;
            t.Apply();
            t.filterMode = FilterMode.Bilinear;
            return Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
        }

        // tapered streak: full width and opaque at the top (the ball end), thin and transparent at the bottom
        static Sprite MakeTrail()
        {
            const int W = 16, H = 64;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false);
            for (int y = 0; y < H; y++)
            {
                float v = (y + 0.5f) / H;
                float half = 0.5f * Mathf.Lerp(0.15f, 1f, v);
                for (int x = 0; x < W; x++)
                {
                    float u = Mathf.Abs((x + 0.5f) / W - 0.5f);
                    float a = Mathf.Clamp01((half - u) * W) * Mathf.Pow(v, 1.4f);
                    t.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            }
            t.Apply();
            t.filterMode = FilterMode.Bilinear;
            return Sprite.Create(t, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), H);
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

        // number like the real game: white, bold, thick dark outline all round
        Label MakeOutlinedLabel(Transform parent, string text, float size, int order, Vector3 pos) { return MakeOutlinedLabel(parent, text, size, order, pos, Color.white, 0.42f); }

        Label MakeOutlinedLabel(Transform parent, string text, float size, int order, Vector3 pos, Color col, float thick)
        {
            var root = new GameObject("label");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = pos;
            var l = new Label();
            float o = size * thick;
            var ring = new List<TextMesh>();
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI / 4f;
                ring.Add(MakeText(root.transform, text, size, new Color(0.04f, 0.03f, 0.05f, 1f), order, new Vector3(Mathf.Cos(a) * o, Mathf.Sin(a) * o, 0.01f)));
            }
            l.ring = ring.ToArray();
            l.shadow = ring[6];
            l.main = MakeText(root.transform, text, size, col, order + 1, Vector3.zero);
            return l;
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
        void BuildPath() { path = BeltGeometry.Path; }

        void BuildStaticScene()
        {
            staticRoot = new GameObject("Static").transform;
            var root = staticRoot;
            uiRoot = new GameObject("UI").transform;
            boosterRoot = new GameObject("Boosters").transform;
            popupRoot = new GameObject("Popup").transform;
            fxRoot = new GameObject("FX").transform;

            // background bands (colours sampled from the real game): dark plum backdrop, lighter floor under the queue, navy booster bar
            // original level background (Level_View_Level_BG, 1550 x 2048): scaled so its floor line lands where the real one is
            // (y 1215 px on a 900 x 1600 screen) -> 0.91 screen px per texture px, top of the texture at the top of the screen
            var lbg = S("Art/UI/Level_View_Level_BG");
            if (lbg != null)
            {
                float kpx = 0.010375f, scr = 0.910f;
                float hW = lbg.rect.height * scr * kpx;
                var bgr = MakeSprite(root, lbg, new Vector3(0, 8.3f - hW * 0.5f, 0), 1f, 1, LevelLit);
                bgr.transform.localScale = Vector3.one * (lbg.rect.width * scr * kpx / lbg.bounds.size.x);
                // tall phones show more than 8.3 u above the centre: continue the texture's top colour up to the view edge
                float viewTop = cam.orthographicSize;
                if (viewTop > 8.3f)
                {
                    var fill = MakeSprite(root, whiteSprite, new Vector3(0, 8.3f + (viewTop - 8.3f) * 0.5f + 0.02f, 0), 1f, 1, new Color(140 / 255f, 126 / 255f, 130 / 255f));
                    fill.transform.localScale = new Vector3(30f, viewTop - 8.3f + 0.1f, 1f);
                }
            }
            // booster bar: navy from y 1440 px to the bottom (measured)
            barY = -cam.orthographicSize + 0.83f;                 // pinned to the bottom of the screen like the booster UI
            var bar = MakeSprite(root, whiteSprite, new Vector3(0, barY, 0), 1f, 3, new Color(0.02f, 0.05f, 0.38f));
            bar.transform.localScale = new Vector3(30f, 1.66f, 1f);
            barStrip = bar.transform;
            var barLine = MakeSprite(root, whiteSprite, new Vector3(0, barY + 0.83f, 0), 1f, 4, new Color(0.01f, 0.02f, 0.2f));
            barLine.transform.localScale = new Vector3(30f, 0.05f, 1f);
            barStripLine = barLine.transform;

            // conveyor frame (+ a soft drop shadow for depth, like the original's Conveyor_Shadow layer)
            var fsprite = S("Art/UI/Level_View_Conveyor_IMG");
            var fshadow = MakeSprite(root, fsprite, new Vector3(FrameCenter.x + 0.04f, FrameCenter.y - 0.13f, 0), FrameScale * 1.01f, 4, new Color(0f, 0f, 0f, 0.38f));
            var frame = MakeSprite(root, fsprite, new Vector3(FrameCenter.x, FrameCenter.y, 0), FrameScale, 5, LevelLit);
            BuildGate(root);
            BuildBeltArrows(root);
            beltCounter = MakeLabel(root, "5/5", 0.06f, Color.white, 30, new Vector3(-3.03f, -1.62f, 0));
            counterBase = beltCounter.main.transform.parent.localPosition;

            // HUD, measured on the real game in pixels (900 x 1600): coin 72 px at (60, 84), coin pill 163 x 48 at (146, 86),
            // level pill 199 x 48 at (450, 88), pause 86 px at (831, 86)
            MakePill(uiRoot, new Vector3(-3.154f, 7.408f, 0), 1.69f, 0.5f, new Color(0.08f, 0.06f, 0.07f, 0.97f), 50);
            var coinS = S("Art/UI/Coin_1");
            MakeSprite(uiRoot, coinS, new Vector3(-4.046f, 7.428f, 0), 0.75f / coinS.bounds.size.x, 52);
            var plusBg = MakeSprite(uiRoot, circleSprite, new Vector3(-3.83f, 7.13f, 0), 1f, 53, new Color(0.02f, 0.35f, 0.08f));
            plusBg.transform.localScale = Vector3.one * (0.34f / circleSprite.bounds.size.x);
            var plusFg = MakeSprite(uiRoot, circleSprite, new Vector3(-3.83f, 7.14f, 0), 1f, 54, new Color(0.15f, 0.7f, 0.2f));
            plusFg.transform.localScale = Vector3.one * (0.28f / circleSprite.bounds.size.x);
            MakeLabel(uiRoot, "+", 0.05f, Color.white, 55, new Vector3(-3.83f, 7.15f, 0));
            coinLabel = MakeLabel(uiRoot, "900", 0.055f, Color.white, 53, new Vector3(-2.99f, 7.385f, 0));
            MakePill(uiRoot, new Vector3(0f, 7.387f, 0), 2.12f, 0.58f, new Color(0.01f, 0.04f, 0.32f), 49);
            MakePill(uiRoot, new Vector3(0f, 7.387f, 0), 2.06f, 0.5f, new Color(0.02f, 0.2f, 0.9f), 50);
            levelLabel = MakeLabel(uiRoot, "Level 1", 0.055f, Color.white, 53, new Vector3(0f, 7.38f, 0));
            var pauseS = S("Art/UI/Pause_Button_Normal");
            var pause = MakeSprite(uiRoot, pauseS, new Vector3(3.953f, 7.408f, 0), 0.89f / pauseS.bounds.size.x, 52);
            pauseHit = pause;
            AddHudButton(pause, ShowPause);

            hintLabel = MakeLabel(uiRoot, "", 0.045f, Color.white, 60, new Vector3(0, -0.98f, 0));
            // hint button: our own addition (the original has none); small, between the level pill and pause
            var hintBg = MakeSprite(uiRoot, S("Art/UI/Booster_Button"), new Vector3(2.55f, HudY, 0), 0.30f, 51);
            MakeLabel(uiRoot, "Hint", 0.035f, Color.white, 54, new Vector3(2.55f, HudY - 0.03f, 0));
            AddHudButton(hintBg, () => ShowHint());

            // boosters
            propBtn = MakeBooster("Art/UI/Booster_Icon_Propeller", -1.5f * BoosterDX, out propCount, () => OnBooster(0));
            clawBtn = MakeBooster("Art/UI/Booster_Icon_Claw", -0.5f * BoosterDX, out clawCount, () => OnBooster(1));
            mergerBtn = MakeBooster("Art/UI/Booster_Icon_Merger", 0.5f * BoosterDX, out mergerCount, () => OnBooster(2));
            slotBtn = MakeBooster("Art/UI/Booster_Icon_Add_Slot", 1.5f * BoosterDX, out slotCount, () => OnBooster(3));
            BuildOriginalHud();
        }

        // measured: button 96 px wide at y 1490, icon fills ~80 %, red counter badge 45 px at (+48, +41) px from the centre
        Btn MakeBooster(string icon, float x, out Label count, Action act)
        {
            var bs = S("Art/UI/Booster_Button");
            var bg = MakeSprite(boosterRoot, bs, new Vector3(x, BoosterY, 0), 0.996f / bs.bounds.size.x, 51);
            var ic = S(icon);
            MakeSprite(boosterRoot, ic, new Vector3(x, BoosterY + 0.04f, 0), 0.92f / Mathf.Max(ic.bounds.size.x, ic.bounds.size.y), 52);
            var bd = S("Art/UI/Booster_Counter_Indication");
            var bpos = new Vector3(x + 0.498f, BoosterY - 0.425f, 0);
            if (bd != null) MakeSprite(boosterRoot, bd, bpos, 0.47f / bd.bounds.size.x, 53);
            else MakeSprite(boosterRoot, circleSprite, bpos, 0.47f / circleSprite.bounds.size.x, 53, new Color(0.9f, 0.15f, 0.12f));
            count = MakeLabel(boosterRoot, "3", 0.05f, Color.white, 54, bpos + new Vector3(0, 0.01f, 0));
            return AddHudButton(bg, act);
        }

        // rounded pill = rectangle + two end caps
        void MakePill(Transform parent, Vector3 pos, float w, float h, Color col, int order)
        {
            var mid = MakeSprite(parent, whiteSprite, pos, 1f, order, col);
            mid.transform.localScale = new Vector3(w - h, h, 1f);
            for (int s = -1; s <= 1; s += 2)
            {
                var cap = MakeSprite(parent, circleSprite, pos + new Vector3(s * (w - h) * 0.5f, 0, 0), 1f, order, col);
                cap.transform.localScale = new Vector3(h / cap.sprite.bounds.size.x, h / cap.sprite.bounds.size.y, 1f);
            }
        }

        // ---- scrolling chevrons on the belt (original: Level_View_Treadmil_Arrow_IMG, spacing 1.2, scale 0.2) -------------
        readonly List<Transform> beltArrows = new List<Transform>();
        Label beltCounter;
        float arrowPhase;
        float counterWarnT = -10f;
        Vector3 counterBase;
        const float ArrowSpacing = 1.2f;

        // The belt gate: a dark skate-producer machine on the left and a small roller with chevrons where boards enter the belt.
        // Measured on the real game (BlueStacks): a big dark machine block at the left edge, an orange tray in front of it,
        // and in the tray the spare skateboards (original Skate_inventory art: bent boards, light rim, orange wheels),
        // one per free belt slot, at most 4 visible.
        Transform skateStack;
        int skateStackShown = -1;
        void BuildGate(Transform root)
        {
            MakeRoundRect(root, new Vector3(-4.14f, -0.95f, 0), 1.72f, 1.66f, 0.14f, new Color(0f, 0f, 0f, 0.3f), 6);
            // producer box: grey-brown top (real 114,101,95) over a darker front band (56,47,36) (pb_p4.png)
            // the box sits in front of the tray and its boards (tray_real.png)
            MakeRoundRect(root, new Vector3(-4.2f, -0.86f, 0), 1.62f, 1.6f, 0.12f, new Color(56 / 255f, 47 / 255f, 36 / 255f), 15);
            MakeRoundRect(root, new Vector3(-4.22f, -0.74f, 0), 1.56f, 1.36f, 0.12f, new Color(112 / 255f, 99 / 255f, 93 / 255f), 16);
            skateStack = new GameObject("SkateStack").transform;
            skateStack.SetParent(root, false);
            producerT = skateStack;
            producerBase = skateStack.position;
            RefreshSkateStack();
        }

        // tray with its spare boards: the real tray cut from BlueStacks at each count (fail_flow.mp4: 1/5 -> 1 board ... 4/5 and
        // 5/5 -> 4 boards, packed against the belt end; tools: Real_Tray_n.png, 0 = empty). Screen box x 112-202, y 836-934.
        void RefreshSkateStack()
        {
            if (skateStack == null) return;
            int free = Mathf.Clamp(BeltCapacity - BeltUsed(), 0, BeltCapacity);
            if (free == skateStackShown) return;
            skateStackShown = free;
            for (int i = skateStack.childCount - 1; i >= 0; i--) Kill(skateStack.GetChild(i).gameObject);
            var sp = S("Art/Belt/Real_Tray_" + Mathf.Min(free, 5));
            if (sp == null) return;
            var tr = MakeSprite(skateStack, sp, Px(157f, 885f), 1f, 12);
            tr.transform.localScale = Vector3.one * (90f * 0.010375f / sp.bounds.size.x);
        }

        void BuildBeltArrows(Transform root)
        {
            beltArrows.Clear();
            var spr = S("Art/UI/Level_View_Treadmil_Arrow_IMG");
            int n = Mathf.RoundToInt(path.Length / ArrowSpacing);
            for (int i = 0; i < n; i++)
            {
                // engraved chevron (real game): a dark groove with a faint light lip below it, so it reads as pressed into the belt
                var lip = MakeSprite(root, spr, Vector3.zero, 0.2f, 6, new Color(0.6f, 0.53f, 0.5f, 0.16f));
                var sr = MakeSprite(lip.transform, spr, new Vector3(0f, 0.12f, 0f), 1f, 7, new Color(0.04f, 0.03f, 0.03f, 0.42f));
                sr.transform.localPosition = new Vector3(0f, 0.12f, 0f);
                beltArrows.Add(lip.transform);
            }
            UpdateBeltArrows(0f);
        }

        void UpdateBeltArrows(float dt)
        {
            if (beltArrows.Count == 0 || path == null) return;
            arrowPhase = Mathf.Repeat(arrowPhase + BeltSpeed * BeltSpeedMul * dt, path.Length);
            float step = path.Length / beltArrows.Count;
            for (int i = 0; i < beltArrows.Count; i++)
            {
                float d = Mathf.Repeat(arrowPhase + i * step, path.Length);
                Vector2 p = path.Eval(d);
                Vector2 q = path.Eval(Mathf.Min(path.Length, d + 0.05f));
                Vector2 dir = q - p;
                if (dir.sqrMagnitude < 1e-8f) dir = path.Eval(d) - path.Eval(Mathf.Max(0f, d - 0.05f));
                float ang = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;   // sprite points up
                beltArrows[i].position = new Vector3(p.x, p.y - 0.015f, 0);
                if (beltArrows[i].childCount > 0) beltArrows[i].GetChild(0).position = new Vector3(p.x, p.y + 0.02f, 0);   // groove above the lip, in screen space
                beltArrows[i].rotation = Quaternion.Euler(0, 0, ang);
            }
        }

        SpriteRenderer pauseHit;
        // the hidden tap sprites sit at 9:16 positions; on other screen shapes the visible (canvas) buttons move, so each tap
        // area is moved onto its button
        void SnapHit(SpriteRenderer hit, Transform ui)
        {
            if (hit == null || !(ui is RectTransform rt)) return;
            var c = UiCenter(rt);
            float k = UiK, s0 = hit.transform.localScale.x;
            hit.transform.position = new Vector3(c.x, c.y, hit.transform.position.z);
            if (!snapScaled.Contains(hit)) { hit.transform.localScale *= k; snapScaled.Add(hit); }
        }
        readonly HashSet<SpriteRenderer> snapScaled = new HashSet<SpriteRenderer>();

        Btn AddHudButton(SpriteRenderer sr, Action a)
        {
            var b = new Btn { sr = sr, act = a, go = sr.gameObject };
            hudButtons.Add(b);
            return b;
        }

        // ---- levels ------------------------------------------------------------------------------------------
        LevelParams ParamsFor(int n) { return LevelParams.For(n); }

        public void LoadLevel(int n)
        {
            levelNum = Mathf.Max(1, n);
            BeltCapacity = 5;
            PlayerPrefs.SetInt("level", levelNum);
            ClearLevel();

            var p = ParamsFor(levelNum);
            level = RealLevels.Load(levelNum);                      // real level file when we have it
            if (level == null) level = LevelGenerator.FromTexture(PictureLibrary.For(levelNum), p);
            grid = new BoardGrid(level.w, level.h, level.cells, level.walls, level.pencils, level.blocks);
            lastColorLeft = (int[])grid.colorLeft.Clone();

            gstate = GState.Playing;
            fastLoop = false; fastBlend = 0f;
            scen.Play("Level_Start", this, Now);
            moveInStart = Now;
            Schedule(0.5f, StartFtue);
            mode = Mode.None;
            holderCap = 5;
            nextEntry = 0f;
            stock[3] = 1;

            superHolder = SuperHolderActive;
            if (superHolder) holderCap = 6;
            BuildBoard();
            BuildQueue();
            BuildHolder();
            if (superHolder) MarkSuperSlot();
            RefreshHud();
            Hint("");
        }

        void ClearLevel()
        {
            foreach (var r in new[] { boardRoot, jellyRoot, holderRoot })
                if (r != null) Kill(r.gameObject);
            for (int i = fxRoot.childCount - 1; i >= 0; i--) Kill(fxRoot.GetChild(i).gameObject);
            ClearPopup();
            if (ftueRoot != null) { Kill(ftueRoot.gameObject); ftueRoot = null; }
            ClearHint();
            foreach (var pp in particles) if (pp.t != null) Kill(pp.t.gameObject);
            particles.Clear();
            wallViews.Clear();
            pencilViews.Clear();
            blockViews.Clear();
            mowers.Clear(); mowerPending.Clear();
            jellies.Clear();
            belt.Clear();
            bullets.Clear();
            cellPops.Clear();
            dying.Clear();
            holderSlots.Clear();
            holderWarn.Clear();
            links.Clear();
            boards.Clear();
            skateStackShown = -1;
            for (int i = 0; i < holder.Length; i++) holder[i] = null;
        }

        void BuildBoard()
        {
            boardRoot = new GameObject("Board").transform;
            var lay = BeltGeometry.GridLayout(level.w, level.h);
            cellSize = lay.cs;
            gridLeft = lay.left;
            gridBottom = lay.bottom;

            cellObjs = new GameObject[level.w * level.h];
            cellViews = new GameObject[level.w * level.h];
            cellFronts = new GameObject[level.w * level.h];
            for (int y = 0; y < level.h; y++)
            {
                for (int x = 0; x < level.w; x++)
                {
                    int c = level.cells[y * level.w + x];
                    if (c < 0) continue;
                    var tone = 0.97f + 0.06f * (((x * 73856093) ^ (y * 19349663)) & 255) / 255f;     // original: slight per-cell tone spread
                    var sr = MakeSprite(boardRoot, cellSprite, CellPos(x, y), cellSize, 8, CellFace(c) * tone);
                    sr.sharedMaterial = cellMat;
                    sr.gameObject.name = "c" + (y * level.w + x);
                    cellObjs[y * level.w + x] = sr.gameObject;
                    cellViews[y * level.w + x] = sr.gameObject;
                    // front face (real game: cubes are 3D blocks seen slightly from the front; wherever a cube has nothing
                    // below it, its ~0.65-cell-tall front shows - this is what gives the board its slab-like depth)
                    var fr = MakeSprite(sr.transform, cellFrontSprite, Vector3.zero, 1f, 7, CellFace(c) * tone);
                    fr.sharedMaterial = cellMat;
                    fr.transform.localPosition = new Vector3(0f, -0.5f - CellFrontH * 0.5f, 0f);
                    fr.transform.localScale = new Vector3(1f, CellFrontH * 64f / 42f, 1f);   // sprite is 1 x 0.656 units
                    fr.gameObject.SetActive(y == 0);
                    // soft drop shadow, behind every cube (only visible at the board edge and in holes): falls down-left,
                    // away from the lower-right light; reaches under the front face
                    var sh = MakeSprite(sr.transform, cellShadowSprite, Vector3.zero, 1f, 6, new Color(0.08f, 0.04f, 0.06f, 0.5f));
                    sh.transform.localPosition = new Vector3(-0.18f, -0.55f, 0f);
                    sh.transform.localScale = new Vector3(2.2f, 2.5f, 1f);          // solid ~0.2 cell beyond the cube, soft falloff ~0.6 cell
                    cellFronts[y * level.w + x] = fr.gameObject;
                }
            }

            // brick walls (overlays with a hit-point counter)
            wallViews.Clear();
            for (int k = 0; k < level.walls.Count; k++)
            {
                var ws = level.walls[k];
                if (ws.cupcakes != null)
                {
                    wallViews[k] = BuildCupcakeBox(k, ws);
                    continue;
                }
                if (ws.hedge)
                {
                    var hs = S(ws.wires ? "Art/Blockers/Chain_Blocker" : "Art/Blockers/Bushes_Blocker");
                    var hsr = MakeSprite(boardRoot, hs, new Vector3(gridLeft + (ws.x + ws.w * 0.5f) * cellSize, gridBottom + (ws.y + ws.h * 0.5f) * cellSize, 0), 1f, 9);
                    hsr.transform.localScale = new Vector3((ws.w + 0.3f) * cellSize / hs.bounds.size.x, (ws.h + 0.3f) * cellSize / hs.bounds.size.y, 1f);
                    wallViews[k] = new WallView { t = hsr.transform, label = null, hedge = true, wires = ws.wires };
                    continue;
                }
                var wsr = MakeSprite(boardRoot, S("Art/UI/Brick_Wall"), new Vector3(gridLeft + (ws.x + ws.w * 0.5f) * cellSize, gridBottom + (ws.y + ws.h * 0.5f) * cellSize, 0), 1f, 9);
                wsr.transform.localScale = new Vector3(ws.w * cellSize / 2.42f, ws.h * cellSize / 2.84f, 1f);
                var lab = MakeLabel(boardRoot, ws.hp.ToString(), Mathf.Min(0.09f, ws.h * cellSize * 0.16f), Color.white, 12, wsr.transform.position);
                wallViews[k] = new WallView { t = wsr.transform, label = lab };
            }

            BuildPencils();
            BuildBlocks();
            BuildMystery();

            // lane distances along the belt (same order as BoardGrid.LapLanes)
            lapLanes = BoardGrid.LapLanes(level.w, level.h);
            laneDist = BeltGeometry.LaneDist(level.w, level.h);
        }

        // ---- pencil (original Gate blocker, PixelFightBlockerGateView; real intro level 84) ------------------------------
        // A coloured pencil lies on a line of cubes with its sharpener at the base end; the sharpener shows the cells left.
        // "Hit the Pencil with a matching color to shorten it!": each matching hit slides it 1 cell into the sharpener
        // (original _moveDuration 0.15 s) with a puff of shavings; other colours are stopped. Art: the original pencilL
        // (sharpener) and pencilR (pencil) sprites, their red parts tinted with the pencil's colour.
        class PencilView
        {
            public Transform root, shaftT, shaftF, tipT, tipF; public Label label; public float shown; public int len; public Color col;
            // colour hydrant: one hose piece per cell, phase rings, the hydrant head; its colour lerps on a phase change
            public bool hydrant; public List<SpriteRenderer[]> hose; public List<KeyValuePair<int, Transform>> rings; public SpriteRenderer headT;
            public Color colFrom, colTo; public float lerpT = -10f;
            public bool accordion; public int lo; public float shownLo; public Transform bodyT, bodyF, lT, lF, rT, rF;
        }
        readonly List<PencilView> pencilViews = new List<PencilView>();
        const float PencilThick = 1.8f;    // pencil thickness in cells (tutorial: 102 px pencil over 57 px cubes ~1.8)

        void BuildPencils()
        {
            pencilViews.Clear();
            for (int k = 0; k < grid.pencils.Length; k++)
            {
                var ps = grid.pencils[k];
                if (ps.hydrant) { pencilViews.Add(BuildHydrant(k)); continue; }
                if (ps.accordion) { pencilViews.Add(BuildAccordion(k)); continue; }
                var v = new PencilView { len = ps.len, shown = ps.len, col = CellFace(ps.color) };
                v.root = new GameObject("pencil" + k).transform;
                v.root.SetParent(boardRoot, false);
                v.root.position = CellPos(ps.x, ps.y);
                v.root.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(ps.dy, ps.dx) * Mathf.Rad2Deg);
                Func<string, int, Color, Transform> piece = (name, order, c) =>
                {
                    var sp = S("Art/Blockers/" + name);
                    var sr = MakeSprite(v.root, sp, Vector3.zero, 1f, order, c);
                    sr.transform.localRotation = Quaternion.identity;
                    return sr.transform;
                };
                v.shaftT = piece("Pencil_Shaft_Tint", 10, v.col); v.shaftF = piece("Pencil_Shaft_Fixed", 11, Color.white);
                v.tipT = piece("Pencil_Tip_Tint", 10, v.col); v.tipF = piece("Pencil_Tip_Fixed", 11, Color.white);
                // sharpener (tutorial: 100 x 113 px next to a 102 px thick pencil), just past the base end, a shade darker
                var shT = piece("Pencil_Sharpener_Tint", 12, Color.Lerp(v.col, Color.black, 0.15f)); var shF = piece("Pencil_Sharpener_Fixed", 13, Color.white);
                float sh = S("Art/Blockers/Pencil_Sharpener_Tint").bounds.size.y;
                float shScale = PencilThick * 1.15f * cellSize / sh, shX = -0.5f * cellSize - 0.32f * PencilThick * cellSize;
                foreach (var t in new[] { shT, shF })
                {
                    t.localPosition = new Vector3(shX, 0f, 0f);
                    t.rotation = Quaternion.identity;                 // upright, whatever the pencil's direction
                    t.localScale = Vector3.one * shScale;
                }
                v.label = MakeOutlinedLabel(v.root, ps.len.ToString(), 0.06f, 14, new Vector3(shX, 0.04f * cellSize, 0f));
                v.label.main.transform.parent.rotation = Quaternion.identity;
                LayoutPencil(v);
                pencilViews.Add(v);
            }
        }

        // ---- colour hydrant (original ColorChanging; real intro level 221) ---------------------------------------------------
        // "Hit it with a matching Jelly to wind up the hose and clear the path!": a hose over a line of cubes from its hydrant.
        // The hose shows the colour of the current phase (its tip cell); rings (the original's ring indication, RingOffset
        // -0.35 cell) mark where the next colours start. Each matching hit winds one cell back in; when a phase is done the
        // hose lerps to the next colour (ColorLerpDuration 0.45 s). Art: the tutorial's CCRed hose and hydrant and the
        // "Color changing" ring band, their colour parts tinted.
        const float HoseThick = 0.95f;
        PencilView BuildHydrant(int k)
        {
            var ps = grid.pencils[k];
            var c0 = CellFace(grid.ReqColor(k));
            var v = new PencilView { hydrant = true, len = ps.len, shown = ps.len, col = c0, colFrom = c0, colTo = c0, hose = new List<SpriteRenderer[]>(), rings = new List<KeyValuePair<int, Transform>>() };
            v.root = new GameObject("hydrant" + k).transform;
            v.root.SetParent(boardRoot, false);
            v.root.position = CellPos(ps.x, ps.y);
            v.root.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(ps.dy, ps.dx) * Mathf.Rad2Deg);
            Func<string, int, Color, SpriteRenderer> piece = (name, order, c) =>
            {
                var sr = MakeSprite(v.root, S("Art/Blockers/" + name), Vector3.zero, 1f, order, c);
                sr.transform.localRotation = Quaternion.identity;
                return sr;
            };
            for (int s = 0; s < ps.len; s++) v.hose.Add(new[] { piece("Hose_Tint", 10, c0), piece("Hose_Fixed", 11, Color.white) });
            for (int s = 1; s < ps.len; s++)
                if (ps.seg[s] != ps.seg[s - 1])
                {
                    var rt = piece("HoseRing_Tint", 12, CellFace(ps.seg[s - 1])); var rf = piece("HoseRing_Fixed", 13, Color.white);
                    rf.transform.SetParent(rt.transform, true);
                    float rk = HoseThick * 1.25f * cellSize / rt.sprite.bounds.size.x;
                    rt.transform.localPosition = new Vector3((s - 0.5f - 0.35f + 0.35f) * cellSize, 0f, 0f);
                    rt.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);       // the band wraps across the hose
                    rt.transform.localScale = Vector3.one * rk;
                    v.rings.Add(new KeyValuePair<int, Transform>(s, rt.transform));
                }
            v.headT = piece("Hydrant_Tint", 14, c0); var hf = piece("Hydrant_Fixed", 15, Color.white);
            hf.transform.SetParent(v.headT.transform, true);
            v.headT.transform.localPosition = new Vector3(-0.95f * cellSize, 0f, 0f);
            v.headT.transform.rotation = Quaternion.identity;
            v.headT.transform.localScale = Vector3.one * (1.9f * cellSize / v.headT.sprite.bounds.size.y);
            LayoutPencil(v);
            return v;
        }

        void LayoutHydrant(PencilView v)
        {
            var sp = S("Art/Blockers/Hose_Tint");
            float ky = HoseThick * cellSize / sp.bounds.size.y;
            for (int s = 0; s < v.hose.Count; s++)
            {
                float f = Mathf.Clamp01(v.shown - s);                       // 0 = wound in, 1 = full cell
                foreach (var r in v.hose[s])
                {
                    r.enabled = f > 0.01f;
                    r.transform.localPosition = new Vector3((s - 0.5f + f * 0.5f) * cellSize, 0f, 0f);
                    r.transform.localScale = new Vector3(f * 1.04f * cellSize / sp.bounds.size.x, ky, 1f);
                }
            }
            foreach (var kv in v.rings) kv.Value.gameObject.SetActive(kv.Key < v.shown - 0.05f);
        }

        // ---- accordion (original Accordion; real intro level 462) -----------------------------------------------------------
        // "Hit the Accordion with a matching color to shorten it!": a bellows strip over a line of cubes; each matching hit
        // squeezes it in by a cell from alternate ends. Art: the original Accordion_Blocker body and side handles, tinted.
        PencilView BuildAccordion(int k)
        {
            var ps = grid.pencils[k];
            var v = new PencilView { accordion = true, len = ps.len, shown = ps.len, col = CellFace(ps.color) };
            v.root = new GameObject("accordion" + k).transform;
            v.root.SetParent(boardRoot, false);
            v.root.position = CellPos(ps.x, ps.y);
            v.root.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(ps.dy, ps.dx) * Mathf.Rad2Deg);
            Func<string, int, Color, Transform> piece = (name, order, c) =>
            {
                var sr = MakeSprite(v.root, S("Art/Blockers/" + name), Vector3.zero, 1f, order, c);
                sr.transform.localRotation = Quaternion.identity;
                return sr.transform;
            };
            v.bodyT = piece("Accordion_Blocker_Body_Tint", 10, v.col); v.bodyF = piece("Accordion_Blocker_Body_Fixed", 11, Color.white);
            v.lT = piece("Accordion_Blocker_L_Side_Tint", 12, v.col); v.lF = piece("Accordion_Blocker_L_Side_Fixed", 13, Color.white);
            v.rT = piece("Accordion_Blocker_R_Side_Tint", 12, v.col); v.rF = piece("Accordion_Blocker_R_Side_Fixed", 13, Color.white);
            v.label = MakeOutlinedLabel(v.root, ps.len.ToString(), 0.06f, 14, Vector3.zero);
            v.label.main.transform.parent.rotation = Quaternion.identity;
            LayoutPencil(v);
            return v;
        }

        void LayoutAccordion(PencilView v)
        {
            float cs = cellSize, h = 1.25f * cs;
            var bs = S("Art/Blockers/Accordion_Blocker_Body_Tint"); var ls = S("Art/Blockers/Accordion_Blocker_L_Side_Tint");
            float x0 = (v.shownLo - 0.5f) * cs, x1 = (v.shown - 0.5f) * cs, len = Mathf.Max(0f, x1 - x0);
            float ky = h / bs.bounds.size.y, sideW = ls.bounds.size.x * (h / ls.bounds.size.y);
            foreach (var t in new[] { v.bodyT, v.bodyF }) { t.localPosition = new Vector3((x0 + x1) * 0.5f, 0f, 0f); t.localScale = new Vector3(Mathf.Max(0f, len - sideW) / bs.bounds.size.x, ky, 1f); }
            foreach (var t in new[] { v.lT, v.lF }) { t.localPosition = new Vector3(x0 + sideW * 0.4f, 0f, 0f); t.localScale = Vector3.one * (h / ls.bounds.size.y); }
            foreach (var t in new[] { v.rT, v.rF }) { t.localPosition = new Vector3(x1 - sideW * 0.4f, 0f, 0f); t.localScale = Vector3.one * (h / ls.bounds.size.y); }
            if (v.label != null) v.label.main.transform.parent.localPosition = new Vector3((x0 + x1) * 0.5f, 0f, 0f);
        }

        void LayoutPencil(PencilView v)
        {
            if (v.hydrant) { LayoutHydrant(v); return; }
            if (v.accordion) { LayoutAccordion(v); return; }
            float cs = cellSize, h = PencilThick * cs;
            var shaftSp = S("Art/Blockers/Pencil_Shaft_Tint"); var tipSp = S("Art/Blockers/Pencil_Tip_Tint");
            float ky = h / shaftSp.bounds.size.y;
            float tipW = tipSp.bounds.size.x * ky;
            float total = Mathf.Max(0f, v.shown) * cs;                 // from the base cell's back edge to the tip
            float shaftW = Mathf.Max(0f, total - tipW);
            float x0 = -0.5f * cs;
            foreach (var t in new[] { v.shaftT, v.shaftF })
            {
                t.localPosition = new Vector3(x0 + shaftW * 0.5f, 0f, 0f);
                t.localScale = new Vector3(shaftW / shaftSp.bounds.size.x, ky, 1f);
            }
            float tw = Mathf.Min(tipW, total);
            foreach (var t in new[] { v.tipT, v.tipF })
            {
                t.localPosition = new Vector3(x0 + shaftW + tw * 0.5f, 0f, 0f);
                t.localScale = new Vector3(tw / tipSp.bounds.size.x, ky, 1f);
            }
        }

        void UpdatePencils(float dt)
        {
            if (grid == null) return;
            for (int k = 0; k < pencilViews.Count; k++)
            {
                var v = pencilViews[k];
                if (v.root == null) continue;
                int len = grid.pencilLen[k];
                if (v.accordion && grid.pencilLo[k] != v.lo)
                {
                    var ps0 = grid.pencils[k];
                    Burst(CellPos(ps0.x + ps0.dx * (grid.pencilLo[k] - 1), ps0.y + ps0.dy * (grid.pencilLo[k] - 1)), v.col, 6, 1.8f, 0.45f, 0.12f);   // Accordion_Chunks
                    v.lo = grid.pencilLo[k];
                    v.label.Set(Mathf.Max(0, grid.pencilLen[k] - v.lo).ToString());
                    Haptics.Play(HapticType.Light, Now);
                    if (grid.pencilLen[k] <= v.lo) { Burst(v.root.position, v.col, 16, 2.6f, 0.7f, 0.2f); Shrink(v.root, 0.3f); Play("Pop", 0.7f); v.root = null; continue; }
                }
                if (Mathf.Abs(v.shownLo - v.lo) > 0.001f) { v.shownLo = Mathf.MoveTowards(v.shownLo, v.lo, dt / 0.15f); LayoutPencil(v); }
                if (len != v.len)
                {
                    var ps = grid.pencils[k];
                    var tip = CellPos(ps.x + ps.dx * Mathf.Max(0, len), ps.y + ps.dy * Mathf.Max(0, len));
                    Burst(tip, v.col, 5, 1.6f, 0.45f, 0.12f);          // PS_PencilSharpen shavings / PS_HitSparkles
                    Burst(tip, v.hydrant ? Color.white : new Color(0.96f, 0.82f, 0.55f), 3, 1.4f, 0.4f, 0.1f);
                    v.len = len;
                    if (v.label != null) v.label.Set(Mathf.Max(0, len - grid.pencilLo[k]).ToString());
                    if (v.hydrant && len > 0)
                    {
                        var next = CellFace(grid.ReqColor(k));
                        if (next != v.colTo) { v.colFrom = v.col; v.colTo = next; v.lerpT = Now; Play("ExtraSlot", 0.4f); }
                    }
                    Haptics.Play(HapticType.Light, Now);
                    if (len <= grid.pencilLo[k])
                    {
                        Burst(v.root.position, v.col, 16, 2.6f, 0.7f, 0.2f);
                        Shrink(v.root, 0.3f);
                        Play("Pop", 0.7f);
                        v.root = null;
                        continue;
                    }
                }
                if (v.hydrant && v.lerpT > 0f)
                {
                    float u = Mathf.Clamp01((Now - v.lerpT) / 0.45f);
                    v.col = Color.Lerp(v.colFrom, v.colTo, u);
                    foreach (var h in v.hose) h[0].color = v.col;
                    v.headT.color = v.col;
                    if (u >= 1f) v.lerpT = -10f;
                }
                float target = v.len;
                if (Mathf.Abs(v.shown - target) > 0.001f)
                {
                    v.shown = Mathf.MoveTowards(v.shown, target, dt / 0.15f);   // original _moveDuration 0.15 s per cell
                    LayoutPencil(v);
                }
            }
        }

        // ---- cube block (original MergedPixel, JellyBusters_Merged_Pixel_Prefab; real intro level 159) ---------------------
        // One big bevelled cube over w x h same-coloured cells with its hits left on it ("More hits needed to bust it!").
        // Matching hits nudge it (Connected_Cell_Damage_Animation: up 0.05, x 0.985, 0.067 s, after _damageMergedAnimationDelay
        // 0.15 s); at 0 it stretches up and vanishes (Connected_Cell_Destroy_Animation, 0.15 s) and the cubes behind it open.
        class BlockView { public Transform t; public SpriteRenderer sr; public Label label; public int hp; public float hitT = -10f, dieT = -10f; public Vector3 basePos; public Vector3 baseScale; }
        readonly List<BlockView> blockViews = new List<BlockView>();
        Sprite blockSprite;

        void BuildBlocks()
        {
            blockViews.Clear();
            if (grid.blocks.Length == 0) return;
            if (blockSprite == null)
                blockSprite = Sprite.Create(cellSprite.texture, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 64, 0, SpriteMeshType.FullRect, new Vector4(16, 16, 16, 16));
            for (int k = 0; k < grid.blocks.Length; k++)
            {
                var bs = grid.blocks[k];
                int colour = level.cells[bs.y * level.w + bs.x];
                for (int y = bs.y; y < bs.y + bs.h; y++)
                    for (int x = bs.x; x < bs.x + bs.w; x++)
                    {
                        int i = y * level.w + x;
                        if (cellViews[i] != null) cellViews[i].SetActive(false);   // the block draws them as one cube
                    }
                var centre = new Vector3(gridLeft + (bs.x + bs.w * 0.5f) * cellSize, gridBottom + (bs.y + bs.h * 0.5f) * cellSize, 0f);
                var sr = MakeSprite(boardRoot, blockSprite, centre, cellSize, 10, CellFace(colour));
                sr.sharedMaterial = cellMat;
                sr.drawMode = SpriteDrawMode.Sliced;
                sr.size = new Vector2(bs.w, bs.h);
                // dark rim around the whole group (the original's VoxelOutlineConnected), so it reads as one big cube
                var rim = MakeSprite(sr.transform, whiteSprite, Vector3.zero, 1f, 9, new Color(0.08f, 0.05f, 0.06f, 0.85f));
                rim.transform.localPosition = Vector3.zero;
                rim.transform.localScale = new Vector3((bs.w + 0.16f) / rim.sprite.bounds.size.x, (bs.h + 0.16f) / rim.sprite.bounds.size.y, 1f);
                if (bs.y == 0)
                {
                    var fr = MakeSprite(sr.transform, cellFrontSprite, Vector3.zero, 1f, 7, CellFace(colour));
                    fr.sharedMaterial = cellMat;
                    fr.transform.localPosition = new Vector3(0f, -bs.h * 0.5f - CellFrontH * 0.5f, 0f);
                    fr.transform.localScale = new Vector3(bs.w, CellFrontH * 64f / 42f, 1f);
                }
                float labSize = Mathf.Min(0.09f, Mathf.Min(bs.w, bs.h) * cellSize * 0.2f) / cellSize;   // local size (the block is scaled by cellSize)
                var lab = MakeOutlinedLabel(sr.transform, (bs.w * bs.h).ToString(), labSize, 12, new Vector3(0f, 0.05f, 0f));
                blockViews.Add(new BlockView { t = sr.transform, sr = sr, label = lab, hp = bs.w * bs.h, basePos = centre, baseScale = sr.transform.localScale });
            }
        }

        void UpdateBlocks()
        {
            if (grid == null) return;
            for (int k = 0; k < blockViews.Count; k++)
            {
                var v = blockViews[k];
                if (v.t == null) continue;
                int hp = grid.blockHp[k];
                if (hp != v.hp && v.dieT < 0f)
                {
                    v.hp = hp;
                    v.hitT = Now + 0.15f;
                    if (hp <= 0)
                    {
                        v.dieT = Now + 0.15f;
                        var bs = grid.blocks[k];
                        for (int y = bs.y; y < bs.y + bs.h; y++)
                            for (int x = bs.x; x < bs.x + bs.w; x++)
                            {
                                int i = y * level.w + x;
                                if (cellObjs[i] != null) { ExposeAbove(cellObjs[i]); Kill(cellObjs[i]); cellObjs[i] = null; }
                            }
                    }
                    else v.label.Set(hp.ToString());
                }
                float th = Now - v.hitT;
                Vector3 off = Vector3.zero; Vector3 sc = v.baseScale;
                if (th >= 0f && th < 0.067f) { float u = th < 0.033f ? th / 0.033f : (0.067f - th) / 0.034f; off.y = 0.05f * u * cellSize; sc.x *= 1f - 0.015f * u; }
                if (v.dieT > 0f && Now >= v.dieT)
                {
                    float u = (Now - v.dieT) / 0.15f;
                    if (u >= 1f) { Burst(v.t.position, v.sr.color, 18, 2.6f, 0.6f, 0.18f); Play("Pop", 0.5f); Kill(v.t.gameObject); v.t = null; continue; }
                    float sy = u < 0.44f ? Mathf.Lerp(1f, 1.2f, u / 0.44f) : Mathf.Lerp(1.2f, 0f, (u - 0.44f) / 0.56f);
                    float sx = u < 0.44f ? Mathf.Lerp(1f, 0.985f, u / 0.44f) : Mathf.Lerp(0.985f, 0f, (u - 0.44f) / 0.56f);
                    sc = new Vector3(v.baseScale.x * sx, v.baseScale.y * sy, 1f);
                }
                v.t.position = v.basePos + off;
                v.t.localScale = sc;
            }
        }

        public int BlockCount { get { int n = 0; if (grid != null) foreach (int hp in grid.blockHp) if (hp > 0) n++; return n; } }
        public int BlockHpLeft { get { int n = 0; if (grid != null) foreach (int hp in grid.blockHp) if (hp > 0) n += hp; return n; } }

        // ---- mystery cubes (original HiddenPixel; real intro level 134) --------------------------------------------------
        // "Clear the way to the Mystery Cubes to reveal their colors!": lilac cubes (Voxel_Color_Hidden_Pixel 0.73 0.65 0.74 /
        // 0.45 0.28 0.46) with a black "!" (Hidden_Pixel_Prefab). Revealed (BoardGrid.Exposed) when a cube next to one pops
        // or it is the first from an edge in its row or column; it then flips to its real colour.
        static readonly Color MysteryFace = new Color(0.73f, 0.65f, 0.74f), MysteryFront = new Color(0.45f, 0.28f, 0.46f);
        readonly Dictionary<int, TextMesh> mysteryMarks = new Dictionary<int, TextMesh>();
        class MysteryFlip { public int idx; public float t0; }
        readonly List<MysteryFlip> mysteryFlips = new List<MysteryFlip>();
        bool mysteryDirty;

        void BuildMystery()
        {
            mysteryMarks.Clear(); mysteryFlips.Clear();
            foreach (int i in level.mystery)
            {
                if (cellViews[i] == null) continue;
                var sr = cellViews[i].GetComponent<SpriteRenderer>();
                sr.color = MysteryFace;
                var fr = cellFronts[i] != null ? cellFronts[i].GetComponent<SpriteRenderer>() : null;
                if (fr != null) fr.color = MysteryFront;
                var tm = MakeText(cellViews[i].transform, "!", 0.11f / cellViews[i].transform.lossyScale.x * cellSize, new Color(0.05f, 0.03f, 0.06f), 9, new Vector3(0f, 0.02f, 0f));
                mysteryMarks[i] = tm;
            }
            mysteryDirty = true;
            UpdateMystery(true);
        }

        void UpdateMystery(bool instant = false)
        {
            if (mysteryDirty && grid != null)
            {
                mysteryDirty = false;
                var reveal = new List<int>();
                foreach (var kv in mysteryMarks)
                {
                    int i = kv.Key;
                    if (grid.c[i] < 0 || grid.Exposed(i % level.w, i / level.w)) reveal.Add(i);
                }
                foreach (int i in reveal)
                {
                    var tm = mysteryMarks[i]; mysteryMarks.Remove(i);
                    if (tm != null) Kill(tm.gameObject);
                    if (instant) { SetCellColour(i, 1f); continue; }
                    mysteryFlips.Add(new MysteryFlip { idx = i, t0 = Now });
                    Play("HiddenDestroy", 0.25f);
                }
            }
            for (int k = mysteryFlips.Count - 1; k >= 0; k--)
            {
                var f = mysteryFlips[k];
                float u = Mathf.Clamp01((Now - f.t0) / 0.25f);
                SetCellColour(f.idx, u);
                if (cellViews[f.idx] != null && grid.c[f.idx] >= 0) cellViews[f.idx].transform.localScale = Vector3.one * cellSize * (1f + 0.25f * Mathf.Sin(u * Mathf.PI));
                if (u >= 1f) mysteryFlips.RemoveAt(k);
            }
        }

        void SetCellColour(int i, float u)
        {
            if (cellViews[i] == null) return;
            int x = i % level.w, y = i / level.w, c = level.cells[i];
            var tone = 0.97f + 0.06f * (((x * 73856093) ^ (y * 19349663)) & 255) / 255f;
            var face = CellFace(c) * tone; face.a = 1f;
            var sr = cellViews[i].GetComponent<SpriteRenderer>(); if (sr != null) sr.color = Color.Lerp(MysteryFace, face, u);
            var fr = cellFronts[i] != null ? cellFronts[i].GetComponent<SpriteRenderer>() : null;
            if (fr != null) fr.color = Color.Lerp(MysteryFront, face, u);
        }

        public int MysteryHidden { get { return mysteryMarks.Count; } }

        public int HydrantCount { get { int n = 0; if (grid != null) for (int k = 0; k < grid.pencils.Length; k++) if (grid.pencils[k].hydrant && grid.pencilLen[k] > 0) n++; return n; } }
        public int PencilCount { get { int n = 0; if (grid != null) for (int k = 0; k < grid.pencils.Length; k++) if (!grid.pencils[k].hydrant && !grid.pencils[k].accordion && grid.PencilAlive(k)) n++; return n; } }
        public int AccordionCount { get { int n = 0; if (grid != null) for (int k = 0; k < grid.pencils.Length; k++) if (grid.pencils[k].accordion && grid.PencilAlive(k)) n++; return n; } }
        public int PencilCellsLeft { get { return grid == null ? 0 : grid.PencilLeft; } }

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
                    var j = spec.weight >= 0 && spec.ice > 0 ? NewWeight(spec.ice, spec.weight) : spec.mower >= 0 ? NewMower(spec.mower) : spec.cone > 0 ? NewCone(spec.cone, spec.color) : spec.ice > 0 && spec.crate ? NewCrate(spec.ice, spec.crateColor) : spec.ice > 0 ? NewIce(spec.ice) : spec.half > 0 ? NewHalf(spec.half) : NewJelly(spec.color, spec.ammo, spec.group, spec.hidden);
                    if (spec.layers != null && spec.ice <= 0) { j.layers = spec.layers; MakePips(j); }
                    if (spec.flip != 0 && spec.ice <= 0) { j.flip = spec.flip; UpdateLockIcon(j); }
                    if (spec.ice > 0 && spec.ammo > 0) { j.iceColor = spec.color; j.iceAmmo = spec.ammo; j.iceGroup = spec.group; }
                    j.order = spec.order;
                    j.state = JState.Queue;
                    j.col = c;
                    columns[c].Add(j);
                }
            }
            for (int c = 0; c < C; c++) LayoutColumn(c, true);
        }

        // the baked sprite was rendered from the same mesh at this tilt and fit (see JellyTools.BatchBake3D)
        static readonly Quaternion MeshTilt = Quaternion.Euler(-38f, 0f, 0f);   // matches the real jellies (horns up, chin down)
        const float BakeSize = 1.77f, BakePad = 1.16f;
        static readonly Quaternion BeltTilt = Quaternion.Euler(-70f, 0f, 0f);   // board_exit.mp4: top of the head, chin to the outside

        readonly Dictionary<int, Vector3> meshOffsets = new Dictionary<int, Vector3>();
        float meshK;
        Mesh[] skateMeshes; Material skateMat;
        // the original Skateboard prefab: Board at y 0.0675, Wheels1 / Wheels2 at x -/+0.312; it hangs under the shooter at
        // Skateboard_Holder (0, -0.265, 0) in the shooter's own space, so it is built in the jelly mesh's space and tilt
        Transform BuildSkateModel(Transform parent)
        {
            if (skateMeshes == null)
            {
                skateMeshes = new[] { Resources.Load<Mesh>("Meshes/Skate/Skate_Board"), Resources.Load<Mesh>("Meshes/Skate/Skate_Wheels1"), Resources.Load<Mesh>("Meshes/Skate/Skate_Wheels2") };
                skateMat = Resources.Load<Material>("SkateLit");
            }
            if (skateMeshes[0] == null || skateMat == null || meshK <= 0f) return null;
            var model = new GameObject("skate3d").transform;
            model.SetParent(parent, false);
            model.localRotation = BeltTilt;
            model.localScale = new Vector3(1.05f, 1f, 1.1f) * meshK;   // real: the deck sticks out ~20 px past each side of the jelly
            model.localPosition = meshOffsets[1] + BeltTilt * new Vector3(0f, -0.265f, 0f) * meshK;
            float[] xs = { 0f, -0.3117596f, 0.3117596f };
            for (int i = 0; i < 3; i++)
            {
                var go = new GameObject(i == 0 ? "Board" : "Wheels" + i, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(model, false);
                go.transform.localPosition = new Vector3(xs[i], 0.06753291f, 0f);
                go.GetComponent<MeshFilter>().sharedMesh = skateMeshes[i];
                var mr = go.GetComponent<MeshRenderer>(); mr.sharedMaterial = skateMat; mr.sortingOrder = 24;
            }
            // centre the deck under the jelly (the jelly mesh is centred on its transform): the holder offset alone, seen through
            // our top-down tilt, pushed the board to the outer side of the jelly
            var deck = model.Find("Board").GetComponent<MeshRenderer>();
            var c = parent.InverseTransformPoint(deck.bounds.center);
            model.localPosition -= new Vector3(c.x, c.y, 0f);
            return model;
        }
        Vector3 MeshCentre(Quaternion tilt, float k)
        {
            Vector3 mn = Vector3.one * 1e9f, mx = -Vector3.one * 1e9f;
            foreach (var v in jellyMesh.vertices) { var w = tilt * v; mn = Vector3.Min(mn, w); mx = Vector3.Max(mx, w); }
            var c = (mn + mx) * 0.5f;
            return new Vector3(-c.x * k, -c.y * k, 0f);
        }

        void AttachMesh(Jelly j)
        {
            if (jellyMesh == null || jellyMat == null || jellyOutlineMat == null) return;
            var go = new GameObject("mesh");
            go.transform.SetParent(j.t, false);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = jellyMesh;
            smr.sharedMaterials = new[] { jellyMat, jellyMat, jellyOutlineMat };
            smr.sortingOrder = j.sr.sortingOrder;
            smr.updateWhenOffscreen = true;
            // fit exactly like the bake: rotated bounds, ortho size = max extent * pad, image = BakeSize world units
            var verts = jellyMesh.vertices;
            Vector3 mn = Vector3.one * 1e9f, mx = -Vector3.one * 1e9f;
            foreach (var v in verts) { var w = MeshTilt * v; mn = Vector3.Min(mn, w); mx = Vector3.Max(mx, w); }
            Vector3 ctr = (mn + mx) * 0.5f, ext = (mx - mn) * 0.5f;
            float k = BakeSize / (2f * Mathf.Max(ext.x, ext.y) * BakePad);
            go.transform.localRotation = MeshTilt;
            go.transform.localScale = Vector3.one * k;
            go.transform.localPosition = new Vector3(-ctr.x * k, -ctr.y * k, 0f);
            if (!meshOffsets.ContainsKey(0)) { meshOffsets[0] = go.transform.localPosition; meshOffsets[1] = MeshCentre(BeltTilt, k); meshK = k; }
            j.mesh = smr;
            j.mpb = new MaterialPropertyBlock();
            j.sr.enabled = false;
            SetJellyColor(j);
        }

        void SetJellyColor(Jelly j)
        {
            if (j.mesh == null) return;
            Color body = j.hidden ? new Color(0.85f, 0.86f, 0.95f) : Palette.Colors[j.color];
            if (!j.hidden && body.r + body.g + body.b < 0.35f) body = new Color(50 / 255f, 62 / 255f, 72 / 255f);   // real black jelly: charcoal
            float dim = j.sr.color.a < 0.99f ? 0.5f : 1f;
            j.mpb.SetColor("_Color", Color.Lerp(body, Color.black, 0.8f)); j.mpb.SetFloat("_Dim", dim);   // face submesh: original PixelFightFace_M is black
            j.mesh.SetPropertyBlock(j.mpb, 0);
            j.mpb.SetColor("_Color", body);
            j.mesh.SetPropertyBlock(j.mpb, 1);
            j.lastDim = dim;
        }

        void SyncJellyMesh(Jelly j, Pose p)
        {
            if (j.mesh == null) return;
            if (j.mesh.sortingOrder != j.sr.sortingOrder) j.mesh.sortingOrder = j.sr.sortingOrder;
            // real belt jellies are seen from above facing the board (horns toward the cubes, the mouth pouch bulging at them
            // on every shot, the face's dashes showing as they turn the corners); in the queue / holder they face the camera
            bool onBelt = j.state == JState.Belt;
            var wantTilt = onBelt ? BeltTilt : MeshTilt;
            if (j.mesh.transform.localRotation != wantTilt)
            {
                j.mesh.transform.localRotation = wantTilt;
                j.mesh.transform.localPosition = meshOffsets[onBelt ? 1 : 0];   // each tilt keeps the body centred on the jelly's spot
            }
            float dim = j.sr.color.a < 0.99f ? 0.5f : 1f;
            if (Mathf.Abs(dim - j.lastDim) > 0.01f) SetJellyColor(j);
            j.mesh.SetBlendShapeWeight(0, p.shoot);
            j.mesh.SetBlendShapeWeight(1, Mathf.Clamp(50f + p.squash, 0f, 100f));   // 50 = rest pose
            j.mesh.SetBlendShapeWeight(2, p.smile);
        }

        Jelly NewJelly(int color, int ammo, int group, bool hidden = false)
        {
            var j = new Jelly { color = color, ammo = ammo, group = group, hidden = hidden };
            j.phase = (jellies.Count * 0.37f) % 1f;
            var spr = S(color == BoardGrid.JOKER ? "Art/Jellies/Shooter_Joker" : "Art/Jellies/Jelly_" + (hidden ? Palette.White : color));
            var sr = MakeSprite(jellyRoot, spr, Vector3.zero, JellyQueueScale, 20);
            j.sr = sr;
            j.t = sr.transform;
            j.label = MakeOutlinedLabel(j.t, hidden ? "?" : ammo.ToString(), 0.095f, 21, new Vector3(0, 0.02f, 0));   // real: smaller, outlined
            j.t.localScale = Vector3.one * JellyQueueScale;
            if (hidden) j.sr.color = new Color(0.82f, 0.82f, 1f, 1f);
            if (Use3DJellies && color != BoardGrid.JOKER) AttachMesh(j);
            jellies.Add(j);
            return j;
        }

        Jelly NewCone(int counter, int colour)
        {
            var j = new Jelly { color = Mathf.Max(0, colour), ammo = 0, group = -1, cone = counter };
            var cs = S("Art/UI/Cone_White");
            var sr = MakeSprite(jellyRoot, cs != null ? cs : S("Art/UI/Cone_Red"), Vector3.zero, 1.0f, 20, cs != null ? Color.Lerp(Palette.Colors[j.color], Color.white, 0.1f) : Color.white);
            j.sr = sr; j.tint = sr.color;
            j.t = sr.transform;
            j.sizeMul = 1.1f / (sr.sprite.bounds.size.x * JellyQueueScale);   // cone about as wide as a jelly
            j.label = MakeOutlinedLabel(j.t, counter.ToString(), 0.095f / j.sizeMul, 21, new Vector3(0, -0.2f / j.sizeMul, 0));
            jellies.Add(j);
            return j;
        }

        // Counters driven by destroyed cubes are synced from the grid every frame, whatever destroyed them
        // (shots, Propeller, Firework): cones count their own colour, walls count every cube.
        int[] lastColorLeft;
        void SyncCubeCounters()
        {
            if (grid == null || columns == null) return;
            if (lastColorLeft == null || lastColorLeft.Length != grid.colorLeft.Length) lastColorLeft = (int[])grid.colorLeft.Clone();
            for (int k = 0; k < grid.colorLeft.Length; k++)
            {
                int d = lastColorLeft[k] - grid.colorLeft[k];
                if (d > 0) MeltCones(d, k);
                lastColorLeft[k] = grid.colorLeft[k];
            }
            for (int k = 0; k < grid.walls.Length; k++)
            {
                WallView v;
                if (!wallViews.TryGetValue(k, out v)) continue;
                if (grid.wallHp[k] <= 0) UpdateWall(k, true);
                else if (v.label != null) v.label.Set(grid.wallHp[k].ToString());
            }
        }

        /// <summary>Destroyed cubes of the cone's colour count it down; at 0 the cone disappears and the column opens.</summary>
        void MeltCones(int n, int colour)
        {
            if (n <= 0) return;
            for (int c = 0; c < columns.Length; c++)
            {
                bool changed = false;
                for (int i = columns[c].Count - 1; i >= 0; i--)
                {
                    var j = columns[c][i];
                    if (j.cone <= 0 || j.color != colour) continue;
                    j.cone -= n;
                    if (j.cone <= 0)
                    {
                        columns[c].RemoveAt(i);
                        j.state = JState.Gone;
                        jellies.Remove(j);
                        Burst(j.t.position, new Color(1f, 0.55f, 0.2f), 12, 2.4f, 0.7f, 0.2f);
                        Shrink(j.t, 0.3f);
                        Play("Pop", 0.6f);
                        changed = true;
                    }
                    else j.label.Set(j.cone.ToString());
                }
                if (changed) LayoutColumn(c, false);
            }
        }

        static readonly Color IceNumber = new Color(16 / 255f, 52 / 255f, 96 / 255f);
        Jelly NewIce(int counter)
        {
            var j = new Jelly { color = 0, ammo = 0, group = -1, ice = counter };
            var ice = S("Art/UI/Ice_Cube");
            var sr = MakeSprite(jellyRoot, ice, Vector3.zero, 1.0f, 20, new Color(0.82f, 0.96f, 1f));   // real ice reads a deeper cyan than the raw sprite
            j.sr = sr;
            j.t = sr.transform;
            j.sizeMul = 1.04f / (ice.bounds.size.x * JellyQueueScale);    // real ice block: ~100 px = 1.04 u wide
            // real ice (reference capture): plain dark navy number, no outline, about 40 % of the block height
            j.label = MakeLabel(j.t, counter.ToString(), 0.08f / j.sizeMul, IceNumber, 21, new Vector3(0, 0f, 0));
            j.label.shadow.gameObject.SetActive(false);
            jellies.Add(j);
            return j;
        }

        // ---- cupcake box (original Cupcake; real intro level 289) ------------------------------------------------------------
        // A box (Cupcakes_container) over cubes holding cupcakes (muffin base + icing tinted with its colour). It stops every
        // shot. Each jelly of a cupcake's colour that is used up flies that cupcake out; the box goes when it is empty.
        WallView BuildCupcakeBox(int k, WallSpec ws)
        {
            var bsp = S("Art/Blockers/Cupcakes_container");
            var centre = new Vector3(gridLeft + (ws.x + ws.w * 0.5f) * cellSize, gridBottom + (ws.y + ws.h * 0.5f) * cellSize, 0);
            var box = MakeSprite(boardRoot, bsp, centre, 1f, 9);
            box.transform.localScale = new Vector3((ws.w + 0.3f) * cellSize / bsp.bounds.size.x, (ws.h + 0.3f) * cellSize / bsp.bounds.size.y, 1f);
            var v = new WallView { t = box.transform, hedge = true, cups = new List<Transform>() };
            int n = ws.cupcakes.Length, cols = Mathf.Min(n, Mathf.Max(1, ws.w)), rows = Mathf.CeilToInt(n / (float)cols);
            float size = Mathf.Min(ws.w * cellSize / cols, ws.h * cellSize / rows) * 0.9f;
            for (int i = 0; i < n; i++)
            {
                int cx = i % cols, cy = i / cols;
                var pos = centre + new Vector3((cx - (cols - 1) * 0.5f) * ws.w * cellSize / cols, ((rows - 1) * 0.5f - cy) * ws.h * cellSize / rows, 0f);
                var cup = new GameObject("cupcake" + i).transform; cup.SetParent(boardRoot, false); cup.position = pos;
                var baseSp = S("Art/Blockers/Cupcake_Muffin_Base");
                var b = MakeSprite(cup, baseSp, Vector3.zero, 1f, 10); b.transform.localPosition = new Vector3(0f, -size * 0.18f, 0f); b.transform.localScale = Vector3.one * (size * 0.8f / baseSp.bounds.size.x);
                var ic = MakeSprite(cup, S("Art/Blockers/Cupcake_Muffin_Tint"), Vector3.zero, 1f, 11, CellFace(ws.cupcakes[i])); ic.transform.localPosition = new Vector3(0f, size * 0.16f, 0f); ic.transform.localScale = Vector3.one * (size * 0.85f / ic.sprite.bounds.size.x);
                v.cups.Add(cup);
            }
            return v;
        }

        void EatCupcake(int colour)
        {
            if (grid == null) return;
            int k = grid.EatCupcake(colour);
            if (k < 0) return;
            WallView v;
            if (wallViews.TryGetValue(k, out v) && v.cups != null && grid.lastCupcake >= 0 && grid.lastCupcake < v.cups.Count && v.cups[grid.lastCupcake] != null)
            {
                var cup = v.cups[grid.lastCupcake];
                Burst(cup.position, CellFace(colour), 10, 2f, 0.5f, 0.13f);
                Shrink(cup, 0.25f);
                v.cups[grid.lastCupcake] = null;
                Play("Pop", 0.5f);
            }
            if (grid.wallHp[k] <= 0) { if (v != null && v.cups != null) foreach (var c in v.cups) if (c != null) Shrink(c, 0.25f); UpdateWall(k, true); }
        }

        public int CupcakeBoxCount { get { int n = 0; if (grid != null) for (int k = 0; k < grid.walls.Length; k++) if (grid.walls[k].cupcakes != null && grid.wallHp[k] > 0) n++; return n; } }
        public int CupcakesLeft { get { int n = 0; if (grid != null && grid.cupLeft != null) for (int k = 0; k < grid.cupLeft.Length; k++) if (grid.cupLeft[k] != null) foreach (int c in grid.cupLeft[k]) if (c >= 0) n++; return n; } }

        // ---- hedge + lawnmower (original RemovableWall / RemovableWallKey; real intro level 189) -----------------------------
        // "Get the lawnmower to the front of the queue to trim the Hedge!": the hedge (Bushes_Blocker) covers cubes and stops
        // shots like a wall but never counts down. Its lawnmower (Bushes_Lawn_Mower) sits in a queue slot, can't be tapped, and
        // when it reaches the head of its column it flies up in a 0.4 s curve (PixelFightRemovableWallAnimationsConfiguration:
        // control point +1.1 up, waypoint 1 above the queue), then drives straight through its hedge, trimming it, and 5 units on.
        readonly HashSet<Jelly> mowerPending = new HashSet<Jelly>();
        class MowerFx { public Transform t; public int k; public Vector3 from, mid, ctrl, target, end; public float t0, driveT0 = -1f; public bool cut, cutter; }
        readonly List<MowerFx> mowers = new List<MowerFx>();

        Jelly NewMower(int hedge)
        {
            var j = new Jelly { color = 0, ammo = 0, group = -1, mower = hedge };
            bool cutter = level.walls[hedge].wires;
            var sp = S(cutter ? "Art/Blockers/Cutter" : "Art/Blockers/Bushes_Lawn_Mower");
            var sr = MakeSprite(jellyRoot, sp, Vector3.zero, 1f, 20, Color.white);
            j.sr = sr; j.t = sr.transform;
            j.sizeMul = 1.05f / (sp.bounds.size.x * JellyQueueScale);
            j.label = MakeLabel(j.t, "", 0.05f, Color.white, 21, Vector3.zero);
            jellies.Add(j);
            return j;
        }

        void LaunchMower(Jelly j)
        {
            if (j.state != JState.Queue || columns == null || j.t == null) return;
            int c = j.col;
            columns[c].Remove(j);
            j.state = JState.Gone;
            jellies.Remove(j);
            mowerPending.Remove(j);
            LayoutColumn(c, false);
            var ws = grid.walls[j.mower];
            var target = new Vector3(gridLeft + (ws.x + ws.w * 0.5f) * cellSize, gridBottom + (ws.y + ws.h * 0.5f) * cellSize, 0f);
            var from = j.t.position;
            var mid = new Vector3(target.x, from.y + 1f, 0f);
            var fx = new MowerFx { t = j.t, k = j.mower, from = from, mid = mid, ctrl = Vector3.Lerp(from, mid, 0.5f) + new Vector3(0.2f, 1.1f, 0f), target = target, end = target + (target - mid).normalized * 5f, t0 = Now };
            if (ws.wires)
            {
                // bolt cutter (original Key): flies in one curve straight onto the wires and snaps them
                fx.cutter = true; fx.mid = target; fx.ctrl = Vector3.Lerp(from, target, 0.5f) + new Vector3(0.6f, 1.6f, 0f);
            }
            else j.sr.sprite = S("Art/Blockers/Bushes_Lawn_Mower2");          // top view while it drives
            j.sr.sortingOrder = 46;
            mowers.Add(fx);
            Play("ClawIn", 0.6f);
            Haptics.Play(HapticType.Light, Now);
        }

        void UpdateMowers()
        {
            for (int i = mowers.Count - 1; i >= 0; i--)
            {
                var m = mowers[i];
                if (m.t == null) { mowers.RemoveAt(i); continue; }
                float t = Now - m.t0;
                if (m.cutter)
                {
                    float fl = 0.55f;
                    if (t < fl)
                    {
                        float u = t / fl; u = u * u * (3f - 2f * u);
                        var a = Vector3.Lerp(m.from, m.ctrl, u); var b = Vector3.Lerp(m.ctrl, m.target, u);
                        m.t.position = Vector3.Lerp(a, b, u);
                        continue;
                    }
                    if (!m.cut)
                    {
                        m.cut = true; grid.RemoveHedge(m.k); UpdateWall(m.k, true); Shake(0.06f, 0.2f); Play("Cutter", 0.7f);
                        Burst(m.target, new Color(0.85f, 0.15f, 0.12f), 18, 3f, 0.6f, 0.14f);   // Fence_Chain_Particles
                    }
                    float fu = (t - fl) / 0.3f;
                    var csr = m.t.GetComponent<SpriteRenderer>(); csr.color = new Color(1, 1, 1, Mathf.Clamp01(1f - fu));
                    m.t.rotation = Quaternion.Euler(0f, 0f, -25f * Mathf.Sin(Mathf.Clamp01(fu) * Mathf.PI));   // snip
                    if (fu >= 1f) { Kill(m.t.gameObject); mowers.RemoveAt(i); }
                    continue;
                }
                if (t < 0.4f)
                {
                    float u = t / 0.4f; u = u * u * (3f - 2f * u);
                    var a = Vector3.Lerp(m.from, m.ctrl, u); var b = Vector3.Lerp(m.ctrl, m.mid, u);
                    m.t.position = Vector3.Lerp(a, b, u);
                    continue;
                }
                if (m.driveT0 < 0f) m.driveT0 = Now;
                float d = (Now - m.driveT0) * 11f;                       // drive speed (u/s)
                float total = Vector3.Distance(m.mid, m.end), toTarget = Vector3.Distance(m.mid, m.target);
                var dir = (m.end - m.mid).normalized;
                m.t.position = m.mid + dir * Mathf.Min(d, total);
                m.t.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
                if (!m.cut && d >= toTarget)
                {
                    m.cut = true;
                    grid.RemoveHedge(m.k);
                    UpdateWall(m.k, true);
                    Shake(0.06f, 0.2f);
                }
                if (d >= total) { Kill(m.t.gameObject); mowers.RemoveAt(i); }
                else if (d > total - 1.5f) { var c = m.t.GetComponent<SpriteRenderer>(); c.color = new Color(1, 1, 1, (total - d) / 1.5f); }
            }
        }

        public int WiresCount { get { int n = 0; if (grid != null) for (int k = 0; k < grid.walls.Length; k++) if (grid.walls[k].wires && grid.wallHp[k] > 0) n++; return n; } }
        public int HedgeCount { get { int n = 0; if (grid != null) for (int k = 0; k < grid.walls.Length; k++) if (grid.walls[k].hedge && !grid.walls[k].wires && grid.walls[k].cupcakes == null && grid.wallHp[k] > 0) n++; return n; } }
        public int MowerCount { get { int n = 0; foreach (var j in jellies) if (j.mower >= 0) n++; return n + mowers.Count; } }
        public Vector3 MowerPos { get { foreach (var j in jellies) if (j.mower >= 0) return j.t.position; return Vector3.zero; } }

        // ---- crate (original BlockerType.Crate, PixelFightBlockerCrateController; unlocks at level 626 in the real game) ----
        // Original tutorial: "Clear jellies that match the Crate's color to break it!". A wooden crate sits in a queue slot with
        // a counter; every cleared jelly of its colour counts one off (a linked group counts when the whole group is cleared,
        // TryApplyConnectedClear); at 0 it breaks and frees the jelly inside. Art: Crate_Blocker_Color (grey planks, tinted
        // with the clear colour), Crate_Blocker_Static_Color (plank lines), Crate_Blocker_Outline; clips Crate_Blocker_Wiggle
        // and Crate_Blocker_Damage.
        Jelly NewCrate(int counter, int colour)
        {
            var j = new Jelly { color = 0, ammo = 0, group = -1, ice = counter, crate = true, crateColor = colour };
            var body = S("Art/Blockers/Crate_Blocker_Tint");
            j.tint = colour >= 0 && colour < Palette.Count ? CrateTint(Palette.Colors[colour]) : new Color(1f, 0.62f, 0.2f);
            var sr = MakeSprite(jellyRoot, body, Vector3.zero, 1.0f, 20, j.tint);
            j.sr = sr;
            j.t = sr.transform;
            j.sizeMul = 0.95f / (body.bounds.size.x * (160f / 256f) * JellyQueueScale);   // visible crate (160 of 256 px) ~0.95 u: tutorial crate 185 px vs jelly 202 px
            var ol = MakeSprite(j.t, S("Art/Blockers/Crate_Blocker_Outline"), Vector3.zero, 1f, 19, new Color(0.10f, 0.06f, 0.04f));
            ol.transform.localPosition = Vector3.zero; ol.transform.localScale = Vector3.one;
            var ln = MakeSprite(j.t, S("Art/Blockers/Crate_Blocker_Static_Color"), Vector3.zero, 1f, 21, new Color(0.25f, 0.14f, 0.08f, 0.85f));
            ln.transform.localPosition = Vector3.zero; ln.transform.localScale = Vector3.one;
            j.label = MakeOutlinedLabel(j.t, counter.ToString(), 0.085f / j.sizeMul, 22, new Vector3(0.03f / j.sizeMul, 0f, 0));
            jellies.Add(j);
            return j;
        }

        // ---- weight (original Weight; real intro level 517, endless levels) -------------------------------------------------
        // Its own queue slot, tinted with its colour, with a counter: -1 per jelly of that colour sent to the belt (from the
        // queue or the holder); it blocks the jellies behind it and goes at 0.
        Jelly NewWeight(int counter, int colour)
        {
            var j = new Jelly { color = 0, ammo = 0, group = -1, ice = counter, weight = colour };
            var body = S("Art/Blockers/Weight_Blocker_Tint");
            j.tint = colour >= 0 && colour < Palette.Count ? CrateTint(Palette.Colors[colour]) : Color.grey;
            var sr = MakeSprite(jellyRoot, body, Vector3.zero, 1f, 20, j.tint);
            j.sr = sr; j.t = sr.transform;
            j.sizeMul = 1.0f / (body.bounds.size.x * (175f / 256f) * JellyQueueScale);   // visible weight ~175 of 256 px
            var ol = MakeSprite(j.t, S("Art/Blockers/Weight_Blocker_Outline"), Vector3.zero, 1f, 19, new Color(0.08f, 0.05f, 0.05f));
            ol.transform.localPosition = Vector3.zero; ol.transform.localScale = Vector3.one;
            j.label = MakeOutlinedLabel(j.t, counter.ToString(), 0.085f / j.sizeMul, 22, new Vector3(0f, -0.08f / j.sizeMul, 0));
            jellies.Add(j);
            return j;
        }

        void WeightProgress(int colour)
        {
            if (columns == null) return;
            for (int c = 0; c < columns.Length; c++)
            {
                bool changed = false;
                for (int i = columns[c].Count - 1; i >= 0; i--)
                {
                    var j = columns[c][i];
                    if (j.weight != colour || j.ice <= 0) continue;
                    j.ice--;
                    if (j.ice > 0) { j.label.Set(j.ice.ToString()); scen.Play("Crate_Damage", j, Now); continue; }
                    Burst(j.t.position, j.tint, 14, 2.6f, 0.7f, 0.2f);   // Weight_Chunks
                    Play("Pop"); Haptics.Play(HapticType.Rigid, Now);
                    columns[c].RemoveAt(i); j.state = JState.Gone; jellies.Remove(j); Shrink(j.t, 0.3f);
                    changed = true;
                }
                if (changed) LayoutColumn(c, false);
            }
        }

        public int WeightCount { get { int n = 0; foreach (var j in jellies) if (j.weight >= 0 && j.ice > 0) n++; return n; } }

        // the grey crate art tinted like the tutorial's orange crate: light planks keep the colour, shaded edges go darker
        static Color CrateTint(Color c) { return Color.Lerp(c, Color.white, 0.12f); }

        public int CrateCount { get { int n = 0; foreach (var j in jellies) if (j.crate && j.ice > 0) n++; return n; } }
        public int CrateCounterSum { get { int n = 0; foreach (var j in jellies) if (j.crate && j.ice > 0) n += j.ice; return n; } }
        public Vector3 CratePos { get { foreach (var j in jellies) if (j.crate && j.ice > 0) return j.t.position; return Vector3.zero; } }
        public string CrateInfo { get { var sb = new System.Text.StringBuilder(); foreach (var j in jellies) if (j.crate && j.ice > 0) sb.Append("c" + j.col + "r" + j.row + " col" + j.crateColor + " n" + j.ice + " in" + j.iceColor + "/" + j.iceAmmo + "; "); return sb.ToString(); } }

        void CrateProgress(int colour)
        {
            if (columns == null) return;
            for (int c = 0; c < columns.Length; c++)
            {
                bool changed = false;
                for (int i = columns[c].Count - 1; i >= 0; i--)
                {
                    var j = columns[c][i];
                    if (!j.crate || j.ice <= 0 || (j.crateColor >= 0 && j.crateColor != colour)) continue;
                    j.ice--;
                    Burst(j.t.position, j.tint, 6, 1.8f, 0.5f, 0.14f);   // PS_Crate_Chunks_Damage
                    if (j.ice > 0) { j.label.Set(j.ice.ToString()); scen.Play("Crate_Damage", j, Now); continue; }
                    Burst(j.t.position, j.tint, 14, 2.6f, 0.7f, 0.2f);   // PS_Crate_Chunks_Destroy
                    Play("Pop");
                    Haptics.Play(HapticType.Rigid, Now);
                    if (j.iceAmmo > 0)
                    {
                        var nj = NewJelly(j.iceColor, j.iceAmmo, j.iceGroup, false);
                        nj.order = j.order; nj.state = JState.Queue; nj.col = c; nj.t.position = j.t.position;
                        nj.revealT = Now;
                        columns[c][i] = nj;
                        j.state = JState.Gone; jellies.Remove(j); Kill(j.t.gameObject);
                    }
                    else
                    {
                        columns[c].RemoveAt(i);
                        j.state = JState.Gone; jellies.Remove(j);
                        Shrink(j.t, 0.3f);
                    }
                    changed = true;
                }
                if (changed) LayoutColumn(c, false);
            }
        }

        /// <summary>Each jelly that leaves the queue counts 1 off every ice block; at 0 the ice melts away.</summary>
        void MeltIce(int n)
        {
            if (n <= 0) return;
            for (int c = 0; c < columns.Length; c++)
            {
                bool changed = false;
                for (int i = columns[c].Count - 1; i >= 0; i--)
                {
                    var j = columns[c][i];
                    if (j.ice <= 0 || j.crate || j.weight >= 0) continue;
                    j.ice -= n;
                    if (j.ice <= 0 && j.iceAmmo > 0)
                    {
                        // real levels: the ice breaks and frees the jelly inside, which takes its place in the queue
                        var nj = NewJelly(j.iceColor, j.iceAmmo, j.iceGroup, false);
                        nj.order = j.order; nj.state = JState.Queue; nj.col = c; nj.t.position = j.t.position;
                        columns[c][i] = nj;
                        j.state = JState.Gone;
                        jellies.Remove(j);
                        Burst(j.t.position, new Color(0.6f, 0.9f, 1f), 12, 2.4f, 0.7f, 0.2f);
                        Kill(j.t.gameObject);
                        Play("FrozenDestroy");
                        changed = true;
                        continue;
                    }
                    if (j.ice <= 0)
                    {
                        columns[c].RemoveAt(i);
                        j.state = JState.Gone;
                        jellies.Remove(j);
                        Burst(j.t.position, new Color(0.6f, 0.9f, 1f), 12, 2.4f, 0.7f, 0.2f);   // original PS_Ice_Chunks
                        Shrink(j.t, 0.3f);
                        Play("FrozenDestroy");
                        changed = true;
                    }
                    else j.label.Set(j.ice.ToString());
                }
                if (changed) LayoutColumn(c, false);
            }
        }

        /// <summary>Turns a hidden "?" jelly into its real colour and ammo, with a little pop.</summary>
        void Reveal(Jelly j)
        {
            if (!j.hidden) return;
            j.hidden = false;
            j.sr.sprite = S("Art/Jellies/Jelly_" + j.color);
            j.sr.color = Color.white;
            SetJellyColor(j);
            j.label.Set(j.ammo.ToString());
            j.revealT = Now;
            Play("HiddenDestroy");
        }

        // Claw view: the original shows the whole queue (5 rows x 3 columns); we pack the rows closer and over the holder.
        bool clawView;
        const float ClawY0 = -3.0f, ClawRowSpacing = 0.78f;
        // booster selection windows: the original PixelFight_Boosters_Selection_Windows in the HUD prefab (Propeller_In /
        // Picker_In scenarios: the window's GameObject on, Booster_Selection_In 0.32 s pop; Selection_Window_Out 0.25 s)
        Transform selWin; Animator selAnim; RectTransform[] selClose = new RectTransform[2]; int selShown = -1;
        void UpdateClawBanner()
        {
            if (selWin == null) return;
            int want = CurrentScreen != GameScreen.Game || gstate != GState.Playing ? -1 : mode == Mode.Propeller ? 0 : (clawView && clawBannerOn) ? 1 : -1;
            if (want == selShown) return;
            if (want >= 0)
            {
                selWin.Find("Boosters_Selection_Holder/Booster_Selection_Propeller").gameObject.SetActive(want == 0);
                selWin.Find("Boosters_Selection_Holder/Booster_Selection_Picker").gameObject.SetActive(want == 1);
                PlayAnim(selAnim, "Booster_Selection_In", 0.32f);
            }
            else PlayAnim(selAnim, "Booster_Selection_Out", 0.25f);
            selShown = want;
        }
        bool clawBannerOn = true;
        GameObject clawCloseGo;

        void SetClawView(bool on)
        {
            if (clawView == on) return;
            clawView = on;
            if (on) clawBannerOn = true;
            if (columns != null) for (int c = 0; c < columns.Length; c++) LayoutColumn(c, false);
        }

        void LayoutColumn(int c, bool snap)
        {
            int C = columns.Length;
            float x = (c - (C - 1) * 0.5f) * ColSpacing;
            for (int r = 0; r < columns[c].Count; r++)
            {
                var j = columns[c][r];
                if (!snap && j.row != r && j.state == JState.Queue) scen.Play("Shooter_Queue_Progress", j, Now);
                j.row = r;
                j.col = c;
                if (r == 0 && j.mower >= 0 && j.state == JState.Queue && !mowerPending.Contains(j)) { mowerPending.Add(j); Schedule(0.15f, () => LaunchMower(j)); }   // original _queueShiftDelayInSeconds
                j.home = new Vector3(x, QueueY0 - r * RowSpacing, 0);      // real Claw view keeps the normal spacing and scrolls the screen
                bool vis = clawView ? r < 6 : r < VisibleRows;
                j.t.gameObject.SetActive(vis);
                if (r == 0 && j.hidden) Reveal(j);
                float a = (r == 0 || clawView || j.ice > 0) ? 1f : 0.55f;   // real ice blocks stay solid in the back rows
                if (j.hidden) a = 1f; // mystery jellies stay bright so they stand out in the queue
                j.sr.color = j.hidden ? new Color(0.82f, 0.82f, 1f, a) : new Color(j.tint.r, j.tint.g, j.tint.b, a);
                if (j.ice > 0 && !j.crate && j.weight < 0) j.label.main.color = IceNumber;
                else if (j.crate || j.weight >= 0) j.label.SetInside(null);
                else if (a < 0.99f && !j.hidden && j.cone <= 0 && j.mower < 0 && j.color >= 0 && j.color < Palette.Count) j.label.SetInside(Palette.Colors[j.color]);
                else j.label.SetInside(null);
                if (snap) j.t.position = j.home;
            }
        }

        void BuildHolder()
        {
            holderRoot = new GameObject("Holder").transform;
            holderSlots.Clear();
            for (int i = 0; i < 7; i++)
            {
                var hs = S("Art/UI/Level_View_Holder_IMG");
                var sr = MakeSprite(holderRoot, hs, HolderPos(i), 1.66f / hs.bounds.size.x, 6, LevelLit);   // padding: visible slot ~0.93 u; original art untinted, lit like the level view
                holderSlots.Add(sr.gameObject);
                var ws = S("Art/UI/Level_View_Holder_Warning_IMG");
                if (ws != null) { var w = MakeSprite(sr.transform, ws, Vector3.zero, 1f, 7); w.transform.localPosition = Vector3.zero; w.transform.localScale = Vector3.one * (hs.bounds.size.x / ws.bounds.size.x); w.gameObject.SetActive(false); holderWarn.Add(w); }
                sr.gameObject.SetActive(i < holderCap);
            }
            LayoutHolderSlots();
        }

        Vector3 HolderPos(int i)
        {
            return new Vector3((i - (holderCap - 1) * 0.5f) * HolderSpacing, HolderY, 0);
        }

        // ---- super holder (original Super Booster holder slot, PixelFightHolderView.ApplySuperBoosterSlotAsync) --------------
        // A win-streak reward (design choice: a streak of 3 or more, from level 20, the lobby's Super Booster badge): the level
        // starts with a sixth, gold holder slot (Level_View_Holder_IMG_Super_Booster frame + wood) and the slots shift over.
        public const int SuperHolderLevel = 20, SuperHolderStreak = 3;
        bool superHolder;
        public bool SuperHolderActive { get { return levelNum >= SuperHolderLevel && Streak >= SuperHolderStreak; } }
        public bool SuperHolderOn { get { return superHolder; } }

        void MarkSuperSlot()
        {
            if (holderSlots.Count < 6) return;
            var slot = holderSlots[5].GetComponent<SpriteRenderer>();
            var wood = S("Art/Blockers/Level_View_Holder_IMG_Super_Booster_Wood");
            var frame = S("Art/Blockers/Level_View_Holder_IMG_Super_Booster_Frame");
            float w = slot.bounds.size.x;
            slot.sprite = wood; slot.color = Color.white;
            slot.transform.localScale = Vector3.one * (w * 0.82f / wood.bounds.size.x);
            var fr = MakeSprite(slot.transform, frame, Vector3.zero, 1f, 5, new Color(1f, 0.85f, 0.35f));   // gold frame
            fr.transform.localPosition = Vector3.zero;
            fr.transform.localScale = Vector3.one * (wood.bounds.size.x * 1.12f / frame.bounds.size.x);
            Burst(HolderPos(5), new Color(1f, 0.85f, 0.3f), 16, 2.4f, 0.6f, 0.14f);
            LayoutHolderSlots();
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
            if (hudCoins != null) hudCoins.text = coins.ToString();
            if (hudLevel != null) hudLevel.text = "Level " + levelNum;
            for (int i = 0; i < 4; i++)
                if (hudCounts[i] != null)
                {
                    hudCounts[i].text = stock[i].ToString();
                    var ctr = hudCounts[i].transform.parent;                       // real: empty booster shows the green "+" badge
                    ctr.gameObject.SetActive(stock[i] > 0);
                    var plus = ctr.parent.Find("Plus"); if (plus != null) plus.gameObject.SetActive(stock[i] <= 0);
                }
            propBtn.sr.color = Mode.Propeller == mode ? new Color(1f, 1f, 0.5f) : Color.white;
            clawBtn.sr.color = Mode.Claw == mode ? new Color(1f, 1f, 0.5f) : Color.white;
        }

        void Hint(string s) { hintLabel.Set(s); }

        float toastUntil;
        void Toast(string s) { Hint(s); toastUntil = Now + 1.6f; }

        // ---- input -----------------------------------------------------------------------------------------------
        float fpsT; int fpsN;
        void Update()
        {
            HandleInput();
            Tick(Time.deltaTime);
            // development builds log the frame rate every 5 s (read with adb logcat -s Unity)
            if (Debug.isDebugBuild && !Application.isEditor)
            {
                fpsN++; fpsT += Time.unscaledDeltaTime;
                if (fpsT >= 5f) { Debug.Log("JELLYFPS " + (fpsN / fpsT).ToString("0.0") + " screen=" + CurrentScreen + " jellies=" + jellies.Count + " cells=" + (grid != null ? grid.remaining : 0)); fpsN = 0; fpsT = 0f; }
            }
        }

        public void Tick(float dt)
        {
            Now += dt;
            lastDt = dt;
            RunScheduled();
            scen.Tick(Now);
            if (CurrentScreen == GameScreen.Lobby) UpdateLobby(dt);
            if (gstate == GState.Playing)
            {
                UpdateJellies(dt);
                if (auto) AutoStep(dt);
                UpdateFastLoop(dt);
            }
            UpdateBeltArrows(dt);
            SyncCubeCounters();
            UpdateBoards();
            RefreshSkateStack();
            UpdateLinks(dt);
            if (beltCounter != null)
            {
                beltCounter.Set((BeltCapacity - BeltUsed()) + "/" + BeltCapacity);
                // original Level_View_Warning (0.2 s): the counter pulses to 1.15, turns red and shakes
                float wt = Now - counterWarnT;
                var lr = beltCounter.main.transform.parent;
                if (wt < 0.2f)
                {
                    float k = Mathf.Sin(wt / 0.2f * Mathf.PI);
                    lr.localScale = Vector3.one * (1f + 0.15f * k);
                    lr.localPosition = counterBase + new Vector3(Mathf.Sin(wt * 90f) * 0.06f * k, 0f, 0f);
                    beltCounter.SetColor(Color.Lerp(Color.white, new Color(1f, 0.25f, 0.2f), k));
                }
                else { lr.localScale = Vector3.one; lr.localPosition = counterBase; beltCounter.SetColor(Color.white); }
            }
            UpdateBullets();
            UpdatePencils(dt);
            UpdateMowers();
            UpdateBlocks();
            UpdateMystery();
            UpdatePropeller();
            UpdateFireworks();
            UpdateDrivenAnimators(dt);
            FixNavAfterAnimators();
            UpdatePopupAnim();
            UpdatePresses();
            UpdateScrollers(dt);
            UpdateFloatTexts();
            UpdateTooltip();
            if (CurrentScreen == GameScreen.Lobby) { UpdateTabs(); RefreshMoreLives(); UpdateLobbyGlow(); UpdatePiggy(); }
            UpdateCelebration();
            UpdateBits(dt);
            UpdateTutorialCard();
            UpdateOosScene();
            UpdateClawBanner();
            UpdateClawFx();
            UpdateFtue();
            UpdateCellPops();
            UpdateDying();
            UpdateHolderWarning();
            UpdateLevelMove();
            UpdateShrinkers();
            UpdateParticles(dt);
            UpdateHint();
            if (Now > toastUntil && mode == Mode.None && hintLabel.main.text.Length > 0 && !hintHeld) Hint("");
            if (gstate == GState.Playing && grid != null && grid.remaining == 0 && bullets.Count == 0) Win();
            if (gstate == GState.Playing && CurrentScreen == GameScreen.Game && grid != null && Now >= cleanupAt)
            {
                cleanupAt = Now + 0.5f;
                CleanupObsolete();
            }
            if (gstate == GState.Playing && CurrentScreen == GameScreen.Game && grid != null && grid.remaining > 0 && Now >= deadlockCheckAt)
            {
                deadlockCheckAt = Now + 1f;
                if (BeltUsed() == 0 && bullets.Count == 0 && IsDeadlocked()) Deadlock();
            }
        }

        bool hintHeld;
        public float Now;
        public Camera Cam { get { return cam; } }
        class Timed { public float at; public Action a; }
        readonly List<Timed> scheduled = new List<Timed>();
        class Shrinker { public Transform t; public Vector3 s0; public float start, dur; }
        readonly List<Shrinker> shrinkers = new List<Shrinker>();
        public static float AspectOverride = 0f;

        // ---- lightweight particles (no ParticleSystem needed, so they also run in batch mode) ------------------------------
        class Particle
        {
            public Transform t;
            public SpriteRenderer sr;
            public Vector3 v;
            public float born, life, spin, gravity, size;
        }

        readonly List<Particle> particles = new List<Particle>();
        const int MaxParticles = 400;
        float shakeUntil, shakeMag;
        AudioSource popSource;
        public int ParticleCount { get { return particles.Count; } }
        public int ParticlesSpawned;

        void Burst(Vector3 pos, Color col, int n, float speed, float life, float size, float gravity = 3.5f)
        {
            if (fxRoot == null) return;
            for (int i = 0; i < n && particles.Count < MaxParticles; i++)
            {
                var go = new GameObject("p");
                go.transform.SetParent(fxRoot, false);
                go.transform.position = pos;
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = cellSprite;
                sr.sharedMaterial = cellMat;
                sr.sharedMaterial = spriteMat;
                sr.sortingOrder = 45;
                sr.color = col;
                float ang = UnityEngine.Random.value * Mathf.PI * 2f;
                float sp = speed * (0.4f + UnityEngine.Random.value * 0.8f);
                var p = new Particle { t = go.transform, sr = sr, v = new Vector3(Mathf.Cos(ang) * sp, Mathf.Sin(ang) * sp + speed * 0.3f, 0f),
                    born = Now, life = life * (0.6f + UnityEngine.Random.value * 0.6f), spin = (UnityEngine.Random.value - 0.5f) * 720f, gravity = gravity, size = size };
                go.transform.localScale = Vector3.one * size;
                particles.Add(p);
                ParticlesSpawned++;
            }
        }

        void Confetti()
        {
            for (int i = 0; i < 90 && particles.Count < MaxParticles; i++)
            {
                var col = Palette.Colors[UnityEngine.Random.Range(0, Palette.Count)];
                var pos = new Vector3(UnityEngine.Random.Range(-4.2f, 4.2f), 8.2f, 0f);
                Burst(pos, col, 1, 1.2f, 2.2f, 0.16f, 2.2f);
            }
        }

        void Shake(float mag, float dur) { shakeMag = mag; shakeUntil = Now + dur; }

        void UpdateParticles(float dt)
        {
            for (int i = particles.Count - 1; i >= 0; i--)
            {
                var p = particles[i];
                float age = Now - p.born;
                if (p.t == null || age >= p.life) { if (p.t != null) Kill(p.t.gameObject); particles.RemoveAt(i); continue; }
                p.v.y -= p.gravity * dt;
                p.t.position += p.v * dt;
                p.t.Rotate(0f, 0f, p.spin * dt);
                float k = age / p.life;
                p.t.localScale = Vector3.one * p.size * (1f - 0.6f * k);
                var c = p.sr.color; c.a = 1f - k * k; p.sr.color = c;
            }
            if (cam != null)
            {
                Vector3 basePos = camBase;            // level slide-in / Claw scroll position (UpdateLevelMove); shake around it
                if (Now < shakeUntil)
                {
                    float m = shakeMag * Mathf.Clamp01((shakeUntil - Now) / 0.25f);
                    cam.transform.position = basePos + new Vector3(UnityEngine.Random.Range(-m, m), UnityEngine.Random.Range(-m, m), 0f);
                }
                else cam.transform.position = basePos;
            }
        }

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
            if (ptr == null) return;
            Vector2 sp = ptr.position.ReadValue();
            Vector3 wp = cam.ScreenToWorldPoint(new Vector3(sp.x, sp.y, -cam.transform.position.z));
            if (ptr.press.wasPressedThisFrame)
            {
                var sc = ScrollerAt(wp);
                if (sc != null) { drag = sc; dragStart = wp; dragLast = wp; dragT0 = Time.unscaledTime; dragMoved = 0f; sc.vel = 0f; sc.target = float.NaN; return; }   // tap decided on release
                OnTap(wp);
                return;
            }
            if (drag != null)
            {
                if (ptr.press.isPressed) { DragTo(wp); return; }
                if (dragMoved < 0.12f) OnTap(dragStart);                     // barely moved: it was a tap
                drag = null;
            }
        }

        // ---- drag-to-scroll lists (leaderboard, avatar grid): a press inside a list scrolls it; a press that barely moves
        // is still a tap. Content moves in its parent's local units, with momentum and a soft clamp at both ends.
        class Scroller { public RectTransform view, content; public Vector2 basePos; public float pos, max, vel, target = float.NaN; public Action onMove; }
        readonly List<Scroller> scrollers = new List<Scroller>();
        Scroller drag; Vector3 dragStart, dragLast; float dragT0, dragMoved;

        Scroller AddScroller(RectTransform view, RectTransform content, float max, Action onMove = null)
        {
            scrollers.RemoveAll(x => x.view == null || x.view == view);
            var sc = new Scroller { view = view, content = content, basePos = content.anchoredPosition, max = Mathf.Max(0f, max), onMove = onMove };
            scrollers.Add(sc);
            sc.onMove?.Invoke();
            return sc;
        }
        Scroller ScrollerAt(Vector3 wp)
        {
            for (int i = scrollers.Count - 1; i >= 0; i--)
            {
                var sc = scrollers[i];
                if (sc.view == null || sc.content == null) { scrollers.RemoveAt(i); continue; }
                if (sc.view.gameObject.activeInHierarchy && sc.max > 0f && UiHit(sc.view, wp)) return sc;
            }
            return null;
        }
        float WorldToLocalY(Scroller sc, float dy) { return sc.content.parent.InverseTransformVector(new Vector3(0f, dy, 0f)).y; }
        void DragTo(Vector3 wp)
        {
            float dy = wp.y - dragLast.y; dragLast = wp;
            dragMoved += Mathf.Abs(dy);
            float d = WorldToLocalY(drag, dy);
            float over = drag.pos < 0f ? -drag.pos : drag.pos > drag.max ? drag.pos - drag.max : 0f;
            drag.pos += d * (over > 0f ? 0.4f : 1f);                     // rubber band past the ends
            drag.vel = Mathf.Lerp(drag.vel, d / Mathf.Max(0.001f, Time.unscaledDeltaTime), 0.5f);
            ApplyScroll(drag);
        }
        void ApplyScroll(Scroller sc)
        {
            sc.content.anchoredPosition = sc.basePos + new Vector2(0f, sc.pos);
            sc.onMove?.Invoke();
        }
        void UpdateScrollers(float dt)
        {
            for (int i = scrollers.Count - 1; i >= 0; i--)
            {
                var sc = scrollers[i];
                if (sc.view == null || sc.content == null) { scrollers.RemoveAt(i); continue; }
                if (sc == drag) continue;
                float before = sc.pos;
                if (!float.IsNaN(sc.target)) { sc.pos = Mathf.Lerp(sc.pos, sc.target, 1f - Mathf.Exp(-12f * dt)); if (Mathf.Abs(sc.pos - sc.target) < 0.5f) { sc.pos = sc.target; sc.target = float.NaN; } }
                else
                {
                    sc.pos += sc.vel * dt;
                    sc.vel *= Mathf.Exp(-4f * dt);
                    if (sc.pos < 0f) { sc.pos = Mathf.Lerp(sc.pos, 0f, 1f - Mathf.Exp(-14f * dt)); sc.vel = 0f; }
                    else if (sc.pos > sc.max) { sc.pos = Mathf.Lerp(sc.pos, sc.max, 1f - Mathf.Exp(-14f * dt)); sc.vel = 0f; }
                    if (Mathf.Abs(sc.vel) < 1f) sc.vel = 0f;
                }
                if (sc.pos != before) ApplyScroll(sc);
            }
        }

        /// <summary>Point-in-sprite test from the transform and sprite size (does not rely on cached renderer bounds).</summary>
        static bool Hit(SpriteRenderer sr, Vector3 wp)
        {
            if (sr == null || sr.sprite == null || !sr.gameObject.activeInHierarchy) return false;
            var t = sr.transform;
            Vector3 sc = t.lossyScale;
            Vector3 c = t.position + (sr.drawMode == SpriteDrawMode.Simple ? Vector3.Scale(sr.sprite.bounds.center, sc) : Vector3.zero);
            Vector3 e = sr.drawMode == SpriteDrawMode.Simple ? Vector3.Scale(sr.sprite.bounds.extents, sc) : Vector3.Scale((Vector3)(sr.size * 0.5f), sc);
            return Mathf.Abs(wp.x - c.x) <= Mathf.Abs(e.x) && Mathf.Abs(wp.y - c.y) <= Mathf.Abs(e.y);
        }

        void OnTap(Vector3 wp)
        {
            if (uiPopup != null)
            {
                for (int i = uiButtons.Count - 1; i >= 0; i--) if (VisibleHit(uiButtons[i].Key, wp)) { PressAnim(uiButtons[i].Key); Play("Tap"); uiButtons[i].Value(); return; }
                return;
            }
            if (popupButtons.Count > 0)
            {
                foreach (var b in popupButtons) if (Hit(b.sr, wp)) { Play("Tap"); b.act(); return; }
                return;
            }
            if (CurrentScreen == GameScreen.Lobby)
            {
                for (int i = lobbyUiButtons.Count - 1; i >= 0; i--)
                    if (lobbyUiButtons[i].Key.gameObject.activeInHierarchy && VisibleHit(lobbyUiButtons[i].Key, wp)) { PressAnim(lobbyUiButtons[i].Key); Play("Tap"); lobbyUiButtons[i].Value(); return; }
                if (activeTab != 2) return;
                if (uiLobbyPlay != null && UiHit(uiLobbyPlay, wp)) { PressAnim(uiLobbyPlay); Play("Tap"); OnPlayPressed(); return; }
                foreach (var b in lobbyButtons) if (Hit(b.sr, wp)) { Play("Tap"); b.act(); return; }
                return;
            }
            for (int k = 0; k < 2; k++)
                if (selShown == k && selClose[k] != null && UiHit(selClose[k], wp)) { PressAnim(selClose[k]); Play("Tap"); EndMode(); return; }   // regret: cancels the booster
            foreach (var b in hudButtons)
            {
                if (clawView && boosterRoot != null && b.go != null && b.go.transform.IsChildOf(boosterRoot)) continue;   // booster bar has slid away
                if (Hit(b.sr, wp)) { Play("Tap"); b.act(); return; }
            }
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
            if (j.firework) { UseFirework(j); return; }   // also from the queue
            if (j.crate && j.ice > 0) { Wiggle(j); Toast("Clear jellies that match the Crate's color to break it!"); return; }
            if (j.weight >= 0 && j.ice > 0) { Wiggle(j); Toast("Move matching color Jellies to the conveyor to clear the Weight!"); return; }
            if (j.ice > 0) { Wiggle(j); Toast("Frozen! It melts as jellies leave the queue"); return; }
            if (j.cone > 0) { Wiggle(j); Toast("Locked! Destroy more cells to open this column"); return; }
            if (j.half > 0 && j.state == JState.Holder) { Wiggle(j); Toast("Match Yin and Yang to remove them!"); return; }
            if (j.flip == 2 && j.state == JState.Queue) { Wiggle(j); Toast("Tap available jellies to release them and unlock new ones!"); return; }
            if (j.mower >= 0) { Wiggle(j); Toast(level.walls[j.mower].wires ? "Bring the Cutter to the top of the queue to remove the Wires!" : "Get the lawnmower to the front of the queue to trim the Hedge!"); return; }
            if (mode == Mode.Propeller) { UsePropeller(j); return; }
            if (mode == Mode.Claw) { UseClaw(j); return; }
            if (j.state == JState.Queue && j.row != 0)
            {
                Wiggle(j);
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
            u.Sort((a, b) => (a.state == JState.Holder ? a.slot : a.col).CompareTo(b.state == JState.Holder ? b.slot : b.col));
            return u;
        }

        int BeltUsed()
        {
            int n = 0;
            foreach (var j in jellies) if ((j.state == JState.Flying || j.state == JState.Belt) && !j.firework) n++;   // a launched rocket takes no skateboard
            return n;
        }

        bool TrySend(List<Jelly> unit, bool claw)
        {
            if (unit.Count == 1 && unit[0].half > 0) return SendHalf(unit[0]);
            foreach (var m in unit)
            {
                if (m.state == JState.Queue && !claw && m.row != 0) { Toast("Partner is not at the front yet"); foreach (var w in unit) Wiggle(w); return false; }
                if (m.state == JState.Flying || m.state == JState.Belt) return false;
            }
            if (BeltCapacity - BeltUsed() < unit.Count) { foreach (var w in unit) Wiggle(w); counterWarnT = Now; scen.Play("Level_Warning", this, Now); return false; }
            SendUnit(unit);
            return true;
        }

        void SendUnit(List<Jelly> unit)
        {
            ClearHint();
            Vector3 gate = path.Eval(0f);
            int leftQueue = 0;
            foreach (var j in unit)
            {
                if (j.state == JState.Queue)
                {
                    columns[j.col].Remove(j);
                    LayoutColumn(j.col, false);
                    leftQueue++;
                }
                else if (j.state == JState.Holder) { holder[j.slot] = null; }
                j.t.position -= j.idleOffset;
                j.idleOffset = Vector3.zero;
                j.state = JState.Flying;
                scen.Play("Shooter_To_Conveyor", j, Now);
                j.t.gameObject.SetActive(true);
                j.sr.color = Color.white;
                j.label.SetInside(null);
                j.sr.sortingOrder = 30;
                j.label.SetOrder(31);
                float entry = Mathf.Max(Now + (sendFlyOverride > 0f ? sendFlyOverride : 0.22f), nextEntry);      // real jump to the belt takes ~0.2 s (claw carry 0.5 s)
                nextEntry = entry + EntrySpacing;
                j.flyFrom = j.t.position;
                j.flyTo = new Vector3(gate.x, gate.y, 0);
                j.flyStart = Now;
                j.flyDur = entry - Now;
                j.onArrive = EnterBelt;
                { var jj = j; Schedule(Mathf.Max(0f, j.flyDur - BoardLead), () => { if (jj.state == JState.Flying) CreateBoard(jj); }); }
            }
            MeltIce(leftQueue);
            foreach (var m in unit) if (m.color >= 0) WeightProgress(m.color);
            foreach (var m in unit) if (m.flip != 0) { m.flip = 0; UpdateLockIcon(m); }
            FlipLocks();
            CompactHolder();
            takenStart = Now;
        }

        void EnterBelt(Jelly j)
        {
            j.state = JState.Belt;
            j.d = 0f;
            j.idleOffset = Vector3.zero;
            j.lapHits = 0;
            belt.Add(j);
            j.beltScale = JellyQueueScale * 0.84f;        // real belt jelly ~125 px across with its board (board_exit.mp4)
            j.t.rotation = Quaternion.identity;
            bool has = false; foreach (var bv in boards) if (bv.j == j) { bv.onBelt = true; has = true; }
            if (!has) { CreateBoard(j); boards[boards.Count - 1].onBelt = true; boards[boards.Count - 1].t0 = Now - 1f; }
        }

        // ---- skateboards: the original's jellies ride on a skateboard produced at the gate ------------------------------
        class BoardView { public Jelly j; public Transform t; public float t0; public bool onBelt, model3d; }
        readonly List<BoardView> boards = new List<BoardView>();

        // Board under a belt jelly, measured on the real game (fail_flow.mp4 at 6 s, 900 x 1600): a ~100 x 38 px deck
        // (1.0 x 0.40 u), dark with a light rim, mostly hidden under the jelly; orange wheels at the four corners.
        void CreateBoard(Jelly j)
        {
            var root = new GameObject("board").transform;
            root.SetParent(jellyRoot, false);
            Vector3 gate = path.Eval(0f);
            root.position = new Vector3(gate.x - 0.5f, gate.y, 0);
            if (BuildSkateModel(root) != null)
            {
                root.localScale = Vector3.one * JellyQueueScale * 0.84f;
                boards.Add(new BoardView { j = j, t = root, t0 = Now, model3d = true });
                skateStackShown = -1;
                return;
            }
            const float L = 1.0f, W = 0.40f;
            var off = new Vector3(0f, -0.04f, 0f);                         // toward the outer edge (board-local down)
            var wheel = new Color(0.98f, 0.55f, 0.12f);
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    var w = MakeSprite(root, circleSprite, off + new Vector3(sx * L * 0.36f, sy * (W * 0.5f + 0.015f), 0), 1f, 25, wheel);
                    w.transform.localScale = new Vector3(0.15f / circleSprite.bounds.size.x, 0.1f / circleSprite.bounds.size.y, 1f);
                }
            MakeRoundRect(root, off, L, W, 0.19f, new Color(0.78f, 0.82f, 0.9f), 26);       // light rim
            MakeRoundRect(root, off, L - 0.05f, W - 0.05f, 0.17f, new Color(0.17f, 0.19f, 0.23f), 27);   // real deck 44,48,58
            boards.Add(new BoardView { j = j, t = root, t0 = Now });
            skateStackShown = -1;
        }

        // ---- Jelly Buddies arms (original PixelFightPipeView + 2 GlueArms, Glue_Blocker.prefab) -------------------------------
        // Each link is two arms: one grows out of each jelly and they meet at a shared midpoint. They are rebuilt every frame
        // (the original does it in LateUpdate), so they stretch and follow the jellies everywhere. Thickness follows the
        // original _distanceScaleRanges (<=1 u: 1.0, <=1.5: 0.9, <=3: 0.8, <=5: 0.7). Each arm is shaded in its jelly's colour.
        // The midpoint rides on a soft spring so the arms wobble like jelly when the pair moves.
        class LinkView { public SpriteRenderer oa, fa, ob, fb; public MeshRenderer ma, mb; public MaterialPropertyBlock pa, pb; public Vector3 mid, midVel, wob, wobVel, lastTarget, lastVel; public bool init; }
        Mesh armMesh;
        readonly Dictionary<long, LinkView> links = new Dictionary<long, LinkView>();
        readonly List<long> linkSeen = new List<long>();
        Sprite armSprite, armOutlineSprite;

        // tapered arm: full height at the root (left), ~55 % at the tip (right), round ends, lit from the top with a gloss band
        static Sprite MakeArmSprite(bool outline)
        {
            const int W = 96, H = 48;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = (x + 0.5f) / W, v = (y + 0.5f) / H;
                    float half = 0.5f * Mathf.Lerp(0.45f, 1f, Mathf.SmoothStep(0.3f, 0.95f, u));   // real: thin at the jelly, flared 'hand' where the arms meet
                    float dy = Mathf.Abs(v - 0.5f);
                    float e = (half - dy) * H;                         // pixels inside the edge
                    float capL = u * W, capR = (1f - u) * W;
                    float a = Mathf.Clamp01(e + 0.5f) * Mathf.Clamp01(Mathf.Min(capL, capR) * 0.6f + 0.5f);
                    float shade = 1f;
                    if (!outline)
                    {
                        float n = Mathf.Clamp((v - 0.5f) / Mathf.Max(0.01f, half), -1f, 1f);   // -1 bottom .. 1 top
                        shade = 0.62f + 0.38f * (0.5f + 0.5f * n);
                        float gloss = Mathf.Exp(-Mathf.Pow((n - 0.45f) / 0.16f, 2f)) * Mathf.SmoothStep(0.05f, 0.3f, u) * Mathf.SmoothStep(1f, 0.75f, u);
                        shade = Mathf.Lerp(shade, 1.9f, gloss * 0.45f);
                    }
                    t.SetPixel(x, y, new Color(Mathf.Min(1f, shade), Mathf.Min(1f, shade), Mathf.Min(1f, shade), a));
                }
            t.Apply();
            t.filterMode = FilterMode.Bilinear;
            return Sprite.Create(t, new Rect(0, 0, W, H), new Vector2(0f, 0.5f), W);   // pivot at the root, 1 unit long, 0.5 high
        }

        // The original arm mesh is a trumpet along +x: thin end at x -0.69, flared end at x -0.09 (y centre 0.48).
        // Real game (pixel check): the FLARED end grows out of the jelly and the THIN ends meet in the middle,
        // so the mesh's +x points from the midpoint back to the jelly.
        void PlaceArmMesh(MeshRenderer mr, MaterialPropertyBlock mpb, Jelly j, Vector3 root, Vector3 tip, float thick, int order, float depthBias)
        {
            Vector3 d = tip - root;
            float len = Mathf.Max(0.05f, d.magnitude);
            Vector3 dir = d.sqrMagnitude > 1e-8f ? d / len : Vector3.right;
            float k = JellyMeshScale * thick * 1.45f;                      // real: flared end ~half the jelly's side height
            float sx = (len + 0.06f * thick) / 0.6f;                       // thin ends overlap a little in the middle
            var t = mr.transform;
            t.rotation = Quaternion.FromToRotation(Vector3.right, -dir) * Quaternion.Euler(-38f, 0f, 0f);
            t.localScale = new Vector3(sx, k, k);
            t.position = root - t.rotation * Vector3.Scale(new Vector3(-0.09f, 0.48f, 0f), t.localScale);
            mr.sortingOrder = order;
            Color c = j.hidden ? new Color(0.85f, 0.86f, 0.95f) : Palette.Colors[j.color];
            mpb.SetColor("_Color", c);
            mpb.SetFloat("_Dim", j.sr.color.a < 0.99f ? 0.5f : 1f);
            mpb.SetFloat("_DepthBias", depthBias);           // arms sit behind the jellies, each arm on its own layer (no z-fighting)
            mr.SetPropertyBlock(mpb, 0);
            mpb.SetColor("_Color", new Color(0.02f, 0.02f, 0.03f));
            mpb.SetFloat("_DepthBias", depthBias + 0.002f);
            mr.SetPropertyBlock(mpb, 1);
        }

        float JellyMeshScale
        {
            get
            {
                if (jellyMeshScale > 0f || jellyMesh == null) return jellyMeshScale > 0f ? jellyMeshScale : 0.5f;
                Vector3 mn = Vector3.one * 1e9f, mx = -Vector3.one * 1e9f;
                foreach (var vv in jellyMesh.vertices) { var w = MeshTilt * vv; mn = Vector3.Min(mn, w); mx = Vector3.Max(mx, w); }
                var ext = (mx - mn) * 0.5f;
                jellyMeshScale = BakeSize / (2f * Mathf.Max(ext.x, ext.y) * BakePad) * JellyQueueScale;
                return jellyMeshScale;
            }
        }
        float jellyMeshScale = -1f;

        static float ArmThickness(float dist)
        {
            if (dist <= 1f) return 1f;
            if (dist <= 1.5f) return Mathf.Lerp(1f, 0.9f, (dist - 1f) / 0.5f);
            if (dist <= 3f) return Mathf.Lerp(0.9f, 0.8f, (dist - 1.5f) / 1.5f);
            if (dist <= 5f) return Mathf.Lerp(0.8f, 0.7f, (dist - 3f) / 2f);
            return 0.7f;
        }

        MeshRenderer MakeArmMesh()
        {
            var go = new GameObject("arm");
            go.transform.SetParent(jellyRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = armMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { jellyMat, jellyOutlineMat };
            return mr;
        }

        LinkView MakeLink()
        {
            if (armMesh == null) armMesh = Resources.Load<Mesh>("Meshes/ConnectionArmMesh");
            if (armMesh != null && jellyMat != null && Use3DJellies)
            {
                var mv = new LinkView { ma = MakeArmMesh(), mb = MakeArmMesh(), pa = new MaterialPropertyBlock(), pb = new MaterialPropertyBlock() };
                return mv;
            }
            if (armSprite == null) { armSprite = MakeArmSprite(false); armOutlineSprite = MakeArmSprite(true); }
            var v = new LinkView();
            v.oa = MakeSprite(jellyRoot, armOutlineSprite, Vector3.zero, 1f, 18, new Color(0.03f, 0.03f, 0.05f, 0.22f));
            v.ob = MakeSprite(jellyRoot, armOutlineSprite, Vector3.zero, 1f, 18, new Color(0.03f, 0.03f, 0.05f, 0.22f));
            v.fa = MakeSprite(jellyRoot, armSprite, Vector3.zero, 1f, 19);
            v.fb = MakeSprite(jellyRoot, armSprite, Vector3.zero, 1f, 19);
            return v;
        }

        static void PlaceArm(SpriteRenderer r, Vector3 root, Vector3 tip, float height, float extra, int order)
        {
            Vector3 d = tip - root;
            float len = Mathf.Max(0.02f, d.magnitude + extra);
            Vector3 dir = d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.right;
            r.transform.position = root;
            r.transform.rotation = Quaternion.FromToRotation(Vector3.right, dir);
            r.transform.localScale = new Vector3(len, height / 0.5f, 1f);
            r.sortingOrder = order;
        }

        void UpdateLinks(float dt)
        {
            if (jellyRoot == null) return;
            dt = Mathf.Clamp(dt, 0.0001f, 0.05f);
            linkSeen.Clear();
            var byGroup = new Dictionary<int, List<Jelly>>();
            foreach (var j in jellies)
            {
                if (j.group < 0 || j.state == JState.Gone || j.firework) continue;
                List<Jelly> l;
                if (!byGroup.TryGetValue(j.group, out l)) byGroup[j.group] = l = new List<Jelly>();
                l.Add(j);
            }
            foreach (var kv in byGroup)
            {
                var m = kv.Value;
                if (m.Count < 2) continue;
                m.Sort((x, y) => x.order.CompareTo(y.order));
                for (int k = 0; k + 1 < m.Count; k++)
                {
                    var a = m[k]; var b = m[k + 1];
                    long key = ((long)kv.Key << 8) | (long)k;
                    LinkView v;
                    if (!links.TryGetValue(key, out v) || (v.fa == null && v.ma == null)) links[key] = v = MakeLink();
                    linkSeen.Add(key);
                    bool visible = a.t.gameObject.activeInHierarchy && b.t.gameObject.activeInHierarchy;
                    if (v.ma != null) { v.ma.gameObject.SetActive(visible); v.mb.gameObject.SetActive(visible); }
                    else foreach (var r in new[] { v.oa, v.ob, v.fa, v.fb }) r.gameObject.SetActive(visible);
                    if (!visible) { v.init = false; continue; }
                    float sa = a.t.localScale.y / JellyQueueScale, sb = b.t.localScale.y / JellyQueueScale;
                    // anchor on the jelly's resting position (idle breathing must not shake the arms)
                    Vector3 pa = a.t.position - a.idleOffset + new Vector3(0, -0.06f * sa, 0), pb = b.t.position - b.idleOffset + new Vector3(0, -0.06f * sb, 0);
                    Vector3 target = (pa + pb) * 0.5f;
                    // midpoint = exact middle plus a small jelly wobble driven only by changes in velocity: at any constant speed
                    // (including the fast end-of-level loop) the arms stay perfectly straight and smooth, like the real game
                    if (!v.init) { v.lastTarget = target; v.lastVel = Vector3.zero; v.wob = Vector3.zero; v.wobVel = Vector3.zero; v.init = true; }
                    Vector3 vel = (target - v.lastTarget) / dt;
                    Vector3 accel = (vel - v.lastVel) / dt;
                    if (accel.sqrMagnitude > 1e6f || accel.sqrMagnitude < 400f) accel = Vector3.zero;   // teleports and tiny moves do not wobble
                    v.lastTarget = target; v.lastVel = vel;
                    Vector3 wa = -v.wob * 600f - v.wobVel * 30f - accel * 0.6f;
                    v.wobVel += wa * dt;
                    v.wob += v.wobVel * dt;
                    v.wob = Vector3.ClampMagnitude(v.wob, 0.12f);
                    v.mid = target + v.wob;
                    float dist = Vector3.Distance(pa, pb);
                    float s = Mathf.Min(sa, sb);
                    if (v.ma != null)
                    {
                        int ord = Mathf.Min(a.sr.sortingOrder, b.sr.sortingOrder) - 1;
                        // the flare starts at the side of each jelly's body (real game), not at its centre
                        Vector3 da = (v.mid - pa), db = (v.mid - pb);
                        float side = 0.34f * s;
                        Vector3 ra = pa + (da.sqrMagnitude > 1e-6f ? da.normalized : Vector3.right) * Mathf.Min(side, da.magnitude * 0.8f);
                        Vector3 rb = pb + (db.sqrMagnitude > 1e-6f ? db.normalized : Vector3.left) * Mathf.Min(side, db.magnitude * 0.8f);
                        PlaceArmMesh(v.ma, v.pa, a, ra, v.mid, s * ArmThickness(dist), ord, 0.02f);
                        PlaceArmMesh(v.mb, v.pb, b, rb, v.mid, s * ArmThickness(dist), ord, 0.03f);
                        continue;
                    }
                    float hgt = 0.5f * s * ArmThickness(dist);
                    int order = Mathf.Min(a.sr.sortingOrder, b.sr.sortingOrder) - 2;
                    PlaceArm(v.oa, pa, v.mid, hgt + 0.05f * s, 0.18f * s, order);
                    PlaceArm(v.ob, pb, v.mid, hgt + 0.05f * s, 0.18f * s, order);
                    PlaceArm(v.fa, pa, v.mid, hgt, 0.16f * s, order + 1);
                    PlaceArm(v.fb, pb, v.mid, hgt, 0.16f * s, order + 1);
                    float dimA = a.sr.color.a < 0.99f ? 0.5f : 1f, dimB = b.sr.color.a < 0.99f ? 0.5f : 1f;
                    Color ca = a.hidden ? new Color(0.85f, 0.86f, 0.95f) : Palette.Colors[a.color];
                    Color cb = b.hidden ? new Color(0.85f, 0.86f, 0.95f) : Palette.Colors[b.color];
                    v.fa.color = Color.Lerp(Color.black, ca, dimA);
                    v.fb.color = Color.Lerp(Color.black, cb, dimB);
                    // whichever arm is in front at the seam: the one of the jelly further down the screen
                    v.fa.sortingOrder = order + (pa.y < pb.y ? 2 : 1);
                    v.fb.sortingOrder = order + (pa.y < pb.y ? 1 : 2);
                }
            }
            if (links.Count > 0)
            {
                var dead = new List<long>();
                foreach (var key in links.Keys) if (!linkSeen.Contains(key)) dead.Add(key);
                foreach (var key in dead)
                {
                    var v = links[key];
                    foreach (var r in new[] { v.oa, v.ob, v.fa, v.fb }) if (r != null) Kill(r.gameObject);
                    if (v.ma != null) Kill(v.ma.gameObject);
                    if (v.mb != null) Kill(v.mb.gameObject);
                    links.Remove(key);
                }
            }
        }

        // skateboard leaving the producer (board_exit.mp4): the front board, leaning ~55 deg in the box, flips forward to flat
        // while it slides out onto the belt, lifted a little (0.22 s); it waits flat at the gate and the jelly lands on it
        // ~0.08 s later. Then it rides under its jelly.
        const float BoardFlip = 0.22f, BoardLead = 0.3f;
        void UpdateBoards()
        {
            for (int i = boards.Count - 1; i >= 0; i--)
            {
                var b = boards[i];
                if (b.t == null) { boards.RemoveAt(i); continue; }
                if (b.j.state != JState.Belt && !(b.j.state == JState.Flying && !b.onBelt))
                {
                    Shrink(b.t, 0.15f);
                    boards.RemoveAt(i);
                    continue;
                }
                Vector2 gate = path.Eval(0f);
                if (!b.onBelt || Now - b.t0 < BoardFlip)
                {
                    float k = Mathf.Clamp01((Now - b.t0) / BoardFlip);
                    float e = 1f - (1f - k) * (1f - k);
                    // the front (rightmost) board of the tray tips up and swings out to the right onto the belt (gate_exit.png)
                    Vector3 from = new Vector3(gate.x - 0.3f, gate.y + 0.12f, 0f), to = new Vector3(gate.x + 0.15f, gate.y, 0f);
                    b.t.position = Vector3.Lerp(from, to, e) + new Vector3(0f, 0.22f * Mathf.Sin(Mathf.PI * k), 0f);
                    b.t.rotation = Quaternion.Euler(0f, 0f, 55f * (1f - e));
                    float bs = b.model3d ? JellyQueueScale * 0.84f : 1f;
                    b.t.localScale = new Vector3(Mathf.Lerp(0.5f, 1f, e), 1f, 1f) * bs;          // standing board seen end-on -> full length
                    if (!b.onBelt) continue;
                }
                if (b.model3d)
                {
                    // rides under the jelly in its own space: same position, turn and squash as the jelly
                    b.t.position = new Vector3(b.j.t.position.x, b.j.t.position.y, 0f);
                    b.t.rotation = b.j.t.rotation;
                    b.t.localScale = b.j.t.localScale;
                    continue;
                }
                b.t.localScale = Vector3.one;
                Vector2 p = path.Eval(b.j.d);
                Vector2 q = path.Eval(Mathf.Min(path.Length, b.j.d + 0.06f));
                Vector2 dir = q - p;
                if (dir.sqrMagnitude < 1e-8f) dir = p - path.Eval(Mathf.Max(0f, b.j.d - 0.06f));
                b.t.position = new Vector3(p.x, p.y, 0);
                b.t.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            }
        }

        // ---- per-frame jelly update -----------------------------------------------------------------------------
        void UpdateJellies(float dt)
        {
            for (int i = jellies.Count - 1; i >= 0; i--)
            {
                if (i >= jellies.Count) continue;   // an update can remove several jellies (a linked group vanishing together)
                var j = jellies[i];
                if (j.prop) continue;
                switch (j.state)
                {
                    case JState.Queue:
                    case JState.Holder:
                        {
                            // idle = the original's Shooter_Idle clip (1.733 s loop), plus any scenario playing on this jelly (wiggle ...)
                            Vector3 cur = j.t.position - j.idleOffset;
                            cur = Vector3.Lerp(cur, j.home, 1f - Mathf.Exp(-22f * dt));     // real queue refills in ~0.1 s
                            float punch = Mathf.Max(0f, 1f - (Now - j.revealT) / 0.35f);
                            float baseScale = (j.state == JState.Holder ? JellyHolderScale : JellyQueueScale) * j.sizeMul;
                            var pose = scen.Sample(j, Now);
                            if (idleClip != null && idleClip.length > 0f) pose.Add(AnimLib.Sample(idleClip, Mathf.Repeat(Now + j.phase * idleClip.length, idleClip.length)));
                            float sc = baseScale * (1f + 0.4f * punch * punch);
                            ApplyPose2D(j, pose, sc, cur);
                            var lp = j.label.main.transform.parent;          // undo the belt's keep-upright counter-rotation
                            if (lp.localRotation != Quaternion.identity) lp.localRotation = Quaternion.identity;
                        }
                        break;
                    case JState.Flying:
                        {
                            float k = j.flyDur <= 0.001f ? 1f : (Now - j.flyStart) / j.flyDur;
                            if (j.flyBase <= 0f) j.flyBase = j.t.localScale.x;
                            if (k >= 1f)
                            {
                                j.t.position = j.flyTo;
                                j.t.localScale = Vector3.one * j.flyBase;
                                j.flyBase = 0f;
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
                                if (scen.IsPlaying(j, "Shooter_To_Conveyor"))
                                {
                                    ApplyPose2D(j, scen.Sample(j, Now), j.flyBase, p);
                                    j.idleOffset = Vector3.zero;
                                }
                                else
                                {
                                    // returning to the holder: stretch in the air, squash on landing
                                    float air = Mathf.Sin(k * Mathf.PI);
                                    float land = k > 0.82f ? Mathf.Sin((k - 0.82f) / 0.18f * Mathf.PI) : 0f;
                                    j.t.localScale = new Vector3(j.flyBase * (1f - 0.07f * air + 0.12f * land), j.flyBase * (1f + 0.12f * air - 0.14f * land), 1f);
                                }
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

        AnimClipData idleClip;

        /// <summary>
        /// Maps a pose from the original's 3D clips onto our 2D jelly. The original camera looks straight down and the jelly is
        /// seen tilted, so: scale.y (height) stretches vertically, a tilt about X nods the head (foreshortening + lift),
        /// a turn about Y narrows it, a roll about Z rotates it on screen; height/depth offsets move it up the screen.
        /// The pivot is the jelly's bottom, like the original's.
        /// </summary>
        void ApplyPose2D(Jelly j, Pose p, float baseScale, Vector3 basePos)
        {
            float d2r = Mathf.Deg2Rad;
            float sx = p.scale.x * Mathf.Abs(Mathf.Cos(p.euler.y * d2r));
            float sy = p.scale.y * Mathf.Cos(p.euler.x * d2r);
            j.t.localScale = new Vector3(baseScale * sx, baseScale * sy, 1f);
            j.t.rotation = Quaternion.Euler(0f, 0f, -p.euler.z);
            float halfH = j.sr.sprite != null ? j.sr.sprite.bounds.size.y * 0.5f * baseScale : 0.5f;
            j.idleOffset = new Vector3(p.pos.x, (sy - 1f) * halfH + p.pos.y * 0.62f + p.pos.z * 0.79f - Mathf.Sin(p.euler.x * d2r) * halfH * 0.6f, 0f);
            j.t.position = basePos + j.idleOffset;
            SyncJellyMesh(j, p);
        }

        void UpdateBeltJelly(Jelly j, float dt)
        {
            float pk = Mathf.Clamp01((Now - j.popT) / 0.16f);
            float inv = (1f - pk) * (1f - pk);
            var bp = scen.Sample(j, Now);
            float sh = bp.shoot / 100f;                    // original Shooter_Shoot blendshape: squash on every shot
            float sxs = bp.scale.x * (1f + 0.08f * sh), sys = bp.scale.y * Mathf.Cos(bp.euler.x * Mathf.Deg2Rad) * (1f - 0.1f * sh);
            j.t.localScale = new Vector3(j.beltScale * sxs, j.beltScale * sys * 1.2f, 1f);   // the top-down BeltTilt foreshortens it: real belt jelly ~95 x 95 px
            SyncJellyMesh(j, bp);
            j.label.main.transform.parent.localScale = Vector3.one * (1f + 0.35f * inv);       // ammo number pops on every shot
            float prev = j.d;
            j.d += BeltSpeed * BeltSpeedMul * dt;
            if (j.ammo > 0) FireBetween(j, prev, j.d);
            if (j.state != JState.Belt) return;
            if (j.d >= path.Length) { OnLapEnd(j); return; }
            Vector2 p = path.Eval(j.d);
            // real: the jelly rides on the inner half of the lane (its body overlaps the inner rail, toward the board)
            Vector2 tn = path.Eval(Mathf.Min(path.Length, j.d + 0.08f)) - path.Eval(Mathf.Max(0f, j.d - 0.08f));
            Vector2 inward = tn.sqrMagnitude > 1e-8f ? new Vector2(-tn.y, tn.x).normalized : Vector2.up;
            p += inward * BeltInset;
            j.t.position = new Vector3(p.x, p.y, 0);
            Vector2 tq = path.Eval(Mathf.Min(path.Length, j.d + 0.08f)) - path.Eval(Mathf.Max(0f, j.d - 0.08f));
            float want = Mathf.Atan2(tq.y, tq.x) * Mathf.Rad2Deg;
            float cur = j.t.eulerAngles.z;
            j.t.rotation = Quaternion.Euler(0, 0, Mathf.LerpAngle(cur, want, 1f - Mathf.Exp(-18f * dt)));
            j.label.main.transform.parent.rotation = Quaternion.identity;   // the ammo number stays upright
        }

        const float BeltInset = 0f;   // real: jelly and board ride the middle of the track
        void FireBetween(Jelly j, float a, float b)
        {
            if (j.layerPause) return;
            for (int i = 0; i < laneDist.Length; i++)
            {
                float dl = laneDist[i];
                if (dl <= a || dl > b) continue;
                int tx, ty;
                if (grid.TryHit(lapLanes[2 * i], lapLanes[2 * i + 1], j.color, out tx, out ty))
                {
                    j.ammo--;
                    j.lapHits++;
                    Shoot(j, tx, ty, 0f, grid.lastPencil >= 0 || grid.lastBlock >= 0);   // pencil / cube block hits pop no single cube
                    j.label.Set(j.ammo.ToString());
                    j.popT = Now;
                    if (!scen.IsPlaying(j, "Shooter_Shoot")) scen.Play("Shooter_Shoot", j, Now);
                    if (j.ammo <= 0)
                    {
                        j.ammo = 0;
                        OnSpent(j);
                        return;
                    }
                }
            }
        }

        void UpdateWall(int k, bool died)
        {
            WallView v;
            if (!wallViews.TryGetValue(k, out v)) return;
            if (died)
            {
                wallViews.Remove(k);
                Burst(v.t.position, v.cups != null ? new Color(0.2f, 0.75f, 0.7f) : v.wires ? new Color(0.85f, 0.15f, 0.12f) : v.hedge ? new Color(0.35f, 0.75f, 0.25f) : new Color(0.8f, 0.3f, 0.25f), 22, 3.2f, 0.8f, 0.22f);   // hedge: PS_Leafs
                if (v.hedge && !v.wires && v.cups == null) Burst(v.t.position, new Color(0.2f, 0.55f, 0.15f), 14, 2.4f, 0.9f, 0.16f);
                Shake(0.09f, 0.25f);
                Shrink(v.t, 0.3f);
                if (v.label != null) Shrink(v.label.main.transform.parent, 0.3f);
                Play("Pop", 0.7f);
            }
            else if (v.label != null) v.label.Set(grid.wallHp[k].ToString());
        }

        // the original spawns bullets at the shooter's Bullet_Initial_Pos (0.003, 0.298, 0.402): on the front of the mesh at mouth
        // height, i.e. right where the Shoot blendshape pouch bulges
        static readonly Vector3 BulletLocal = new Vector3(0.003f, 0.298f, 0.402f);
        Vector3 MouthPos(Jelly j)
        {
            if (j.mesh == null || !j.mesh.gameObject.activeInHierarchy) return j.t.position;
            var w = j.mesh.transform.TransformPoint(BulletLocal);
            return new Vector3(w.x, w.y, 0f);
        }

        void Shoot(Jelly j, int tx, int ty, float delay, bool wallHit = false)
        {
            if (Now - lastShoot > 0.09f) { Play("Shoot", 0.22f); lastShoot = Now; }
            int idx = ty * level.w + tx;
            GameObject cell = null;
            if (!wallHit) { cell = cellObjs[idx]; cellObjs[idx] = null; }
            var go = new GameObject("bullet");
            go.transform.SetParent(fxRoot, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = circleSprite;
            sr.sharedMaterial = spriteMat;
            sr.sortingOrder = 41;
            Color bc = j.color == BoardGrid.JOKER ? new Color(1f, 0.92f, 0.45f) : Color.Lerp(Palette.Colors[j.color], Color.white, 0.25f);
            sr.color = bc;
            go.transform.localScale = Vector3.one * (0.2f / circleSprite.bounds.size.x);   // original bullet: a small ball (scale 0.2)
            var tgo = new GameObject("trail");
            tgo.transform.SetParent(fxRoot, false);
            var tsr = tgo.AddComponent<SpriteRenderer>();
            tsr.sprite = whiteSprite;
            tsr.sharedMaterial = spriteMat;
            tsr.sortingOrder = 40;
            tsr.color = new Color(bc.r, bc.g, bc.b, 0.75f);
            tsr.sprite = trailSprite;
            Vector3 from = MouthPos(j), to = CellPos(tx, ty);
            float dur = Mathf.Clamp(Vector3.Distance(from, to) / GameConfig.BulletSpeed, 0.03f, GameConfig.BulletTravelTime);   // original: 18 u/s, capped at 0.5 s
            var b = new Bullet { t = go.transform, trail = tgo.transform, from = from, to = to, start = Now + delay, dur = dur, cell = cell };
            go.SetActive(delay <= 0f);
            tgo.SetActive(false);
            bullets.Add(b);
        }

        const float BulletSpeed = 18f;   // original _bulletFlySpeed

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
                    if (b.trail != null) Kill(b.trail.gameObject);
                    bullets.RemoveAt(i);
                }
                else
                {
                    Vector3 p = Vector3.Lerp(b.from, b.to, k);
                    b.t.position = p;
                    if (b.trail != null)
                    {
                        // trail: a tapered streak behind the ball, up to ~1.2 u (seen on the real game; TrailRenderer width 0.2)
                        float back01 = Mathf.Max(0f, k - 0.6f / Mathf.Max(0.01f, Vector3.Distance(b.from, b.to)));   // real: ~60 px streak (pb_p4.png)
                        Vector3 back = Vector3.Lerp(b.from, b.to, back01);
                        Vector3 d = p - back;
                        if (d.sqrMagnitude > 1e-6f)
                        {
                            if (!b.trail.gameObject.activeSelf) b.trail.gameObject.SetActive(true);
                            b.trail.position = (p + back) * 0.5f;
                            b.trail.rotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
                            b.trail.localScale = new Vector3(0.13f / trailSprite.bounds.size.x, d.magnitude / trailSprite.bounds.size.y, 1f);
                        }
                    }
                }
            }
        }

        const float CellFrontH = 0.65f;     // measured: bottom-row front face ~12 px under an 18 px cube

        // a cube left the board: the cube above it now shows its front face
        void ExposeAbove(GameObject cell)
        {
            if (cell == null || cellViews == null || !cell.name.StartsWith("c")) return;
            int idx;
            if (!int.TryParse(cell.name.Substring(1), out idx) || idx < 0 || idx >= cellViews.Length) return;
            cellViews[idx] = null;
            if (cellFronts[idx] != null) cellFronts[idx].SetActive(false);
            int up = idx + level.w;
            if (up < cellViews.Length && cellViews[up] != null && cellFronts[up] != null) cellFronts[up].SetActive(true);
        }

        void PopCell(GameObject cell)
        {
            mysteryDirty = true;
            ExposeAbove(cell);
            // original Cell_Destroy_Animation: scale out to (1.5, 1.2) in 0.033 s, then to 0 by 0.217 s; no particles
            cellPops.Add(new CellPop { t = cell.transform, s0 = cell.transform.localScale, start = Now });
            CellPopsPlayed++;
            Play("Pop", 0.35f);
            Haptics.Play(HapticType.Selection, Now);      // the original vibrates on bullet hits (PixelFightBulletsView)
        }

        class CellPop { public Transform t; public Vector3 s0; public float start; }
        readonly List<CellPop> cellPops = new List<CellPop>();
        public int CellPopsPlayed;
        AnimClipData cellClip;

        void UpdateCellPops()
        {
            for (int i = cellPops.Count - 1; i >= 0; i--)
            {
                var c = cellPops[i];
                float t = Now - c.start;
                if (c.t == null || t >= GameConfig.CellDestroyDuration) { if (c.t != null) Kill(c.t.gameObject); cellPops.RemoveAt(i); continue; }
                var pose = AnimLib.Sample(cellClip, t);
                c.t.localScale = new Vector3(c.s0.x * pose.scale.x, c.s0.y * pose.scale.z, 1f);
            }
        }

        // ---- spent / lap end -------------------------------------------------------------------------------------
        class Dying { public Jelly j; public float start; public Vector3 basePos; public float baseScale; }
        readonly List<Dying> dying = new List<Dying>();
        bool holderCompactPending;

        void UpdateDying()
        {
            for (int i = dying.Count - 1; i >= 0; i--)
            {
                var d = dying[i];
                if (d.j.t == null) { dying.RemoveAt(i); continue; }
                if (Now - d.start >= 0.4f) { Kill(d.j.t.gameObject); dying.RemoveAt(i); continue; }
                ApplyPose2D(d.j, scen.Sample(d.j, Now), d.baseScale, d.basePos);
            }
        }

        // the real holder closes gaps: jellies slide left when a slot frees (linked pairs keep their order)
        void CompactHolder()
        {
            int w = 0;
            for (int i = 0; i < holder.Length; i++)
            {
                var j = holder[i];
                if (j == null) continue;
                if (w != i) { holder[w] = j; holder[i] = null; j.slot = w; j.home = HolderPos(w); }
                w++;
            }
        }

        // holder-full warning: the slots pulse red (original Holder_Warning_On, 0.667 s)
        readonly List<SpriteRenderer> holderWarn = new List<SpriteRenderer>();
        void UpdateHolderWarning()
        {
            if (holderWarn.Count == 0) return;
            int used = 0;
            for (int i = 0; i < holderCap; i++) if (holder[i] != null) used++;
            bool full = gstate == GState.Playing && used >= holderCap;
            float a = full ? 0.55f + 0.45f * Mathf.Sin(Now * 2f * Mathf.PI / 0.667f) : 0f;
            for (int i = 0; i < holderWarn.Count; i++)
            {
                if (holderWarn[i] == null) continue;
                holderWarn[i].gameObject.SetActive(i < holderCap && full);
                holderWarn[i].color = new Color(1f, 1f, 1f, a);
            }
        }

        // level slides in (original Level_View_Move_In, 0.333 s): the camera moves, the HUD stays put
        AnimClipData moveInClip, takenClip;
        float moveInStart = -10f, takenStart = -10f;
        Transform producerT;
        Vector3 producerBase;
        const float ClawScroll = 2.13f;
        Vector3 camBase = new Vector3(0f, 0f, -10f);
        Transform barStrip, barStripLine;
        float barY = -7.47f;     // the bar's dark backing: slides away with the booster bar in the Claw view
        float clawScrollNow, lastDt = 1f / 60f;

        void UpdateLevelMove()
        {
            float t = Now - moveInStart;
            float x = 0f;
            if (moveInClip != null && t < moveInClip.length) x = AnimLib.SampleTrack(moveInClip, "LevelGrid", "pos", 0, t);
            // Claw view (real game): the level scrolls up 205 px (2.13 u) in ~0.3 s; HUD stays, booster bar slides away
            float want = clawView ? ClawScroll : 0f;
            clawScrollNow = Mathf.MoveTowards(clawScrollNow, want, lastDt * ClawScroll / 0.3f);
            float ease = Mathf.SmoothStep(0f, 1f, clawScrollNow / ClawScroll) * ClawScroll;
            if (cam != null && CurrentScreen == GameScreen.Game)
            {
                var cp = cam.transform.position;
                cam.transform.position = new Vector3(-x, -ease, cp.z);
                camBase = cam.transform.position;
                uiRoot.position = new Vector3(-x, -ease, 0f);
                popupRoot.position = new Vector3(-x, -ease, 0f);
                float slide = -ease - 2.6f * (ease / ClawScroll);
                if (boosterRoot != null) boosterRoot.position = new Vector3(-x, slide, 0f);   // slides off the bottom
                if (barStrip != null) barStrip.position = new Vector3(barStrip.position.x, barY + slide, 0f);
                if (barStripLine != null) barStripLine.position = new Vector3(barStripLine.position.x, barY + 0.83f + slide, 0f);
            }
            // skateboard producer nudge when a board is taken (original Skateboard_Queue_Taken, 0.267 s)
            if (producerT != null)
            {
                float tt = Now - takenStart;
                float nx = takenClip != null && tt < takenClip.length ? AnimLib.SampleTrack(takenClip, "", "pos", 0, tt) - AnimLib.SampleTrack(takenClip, "", "pos", 0, 0f) : 0f;
                producerT.position = producerBase + new Vector3(nx * 1.5f, 0f, 0f);
            }
        }

        // ---- nesting doll (original NestingJelly / Matryoshka; design choice: from level 380, it is not in the real unlock list) --
        // "The Nesting Doll has multiple color layers, clear all of them!": small pips under the number show the colours still
        // inside. When a layer's ammo runs out, the next colour pops out (Shooter_Matryoshka_Color_Change) with its ammo; it
        // stops firing for the rest of that lap and goes back to the holder (as the solver plans it).
        void MakePips(Jelly j)
        {
            j.pips = new List<SpriteRenderer>();
            for (int i = j.layer * 2; i < j.layers.Length; i += 2)
            {
                var p = MakeSprite(j.t, circleSprite, Vector3.zero, 1f, 22, CellFace(j.layers[i]));
                p.transform.localScale = Vector3.one * (0.2f / circleSprite.bounds.size.x);
                j.pips.Add(p);
            }
            int n = j.pips.Count;
            for (int i = 0; i < n; i++) j.pips[i].transform.localPosition = new Vector3((i - (n - 1) * 0.5f) * 0.24f, -0.42f, 0f);
        }

        bool NextLayer(Jelly j)
        {
            if (j.layers == null || j.layer * 2 >= j.layers.Length) return false;
            j.color = j.layers[j.layer * 2]; j.ammo = j.layers[j.layer * 2 + 1]; j.layer++;
            j.sr.sprite = S("Art/Jellies/Jelly_" + j.color);
            SetJellyColor(j);
            j.label.Set(j.ammo.ToString());
            if (j.pips != null) { foreach (var p in j.pips) if (p != null) Kill(p.gameObject); }
            if (j.layer * 2 < j.layers.Length) MakePips(j); else j.pips = null;
            j.layerPause = true;
            scen.Play("Nesting_Change", j, Now);
            Burst(j.t.position, CellFace(j.color), 12, 2.2f, 0.5f, 0.14f);   // Matryoshka_Blocker_PS
            return true;
        }

        // ---- locked jellies (original FlippingJelly; real intro level 252) ---------------------------------------------------
        // A padlock on the jelly (tutorial "Flipped Jellies" lock / unlock icons). Every jelly sent swaps every lock in the queue:
        // locked ones can't be tapped.
        void UpdateLockIcon(Jelly j)
        {
            if (j.flip == 0) { if (j.lockIcon != null) { Kill(j.lockIcon.gameObject); j.lockIcon = null; } return; }
            var sp = S(j.flip == 2 ? "Art/Blockers/Flipped_Jellies_1" : "Art/Blockers/Flipped_Jellies_2");
            if (j.lockIcon == null) j.lockIcon = MakeSprite(j.t, sp, Vector3.zero, 1f, 23, Color.white);
            j.lockIcon.sprite = sp;
            j.lockIcon.transform.localPosition = new Vector3(0.36f, 0.3f, 0f);
            j.lockIcon.transform.localScale = Vector3.one * (0.42f / sp.bounds.size.y);
        }

        void FlipLocks()
        {
            bool any = false;
            if (columns == null) return;
            foreach (var col in columns)
                foreach (var j in col)
                    if (j.flip != 0) { j.flip = 3 - j.flip; UpdateLockIcon(j); scen.Play("Shooter_Queue_Progress", j, Now); any = true; }
            if (any) Play("Tap", 0.5f);
        }

        // ---- yin & yang (original PairShooter / half jelly; real intro level 347) ---------------------------------------------
        // "Match Yin and Yang to remove them!": white and black half jellies wait in the queue. Tapped at the front, a half goes
        // straight to a holder slot (it doesn't shoot); when the other half is there too, the two meet and vanish.
        Jelly NewHalf(int half)
        {
            var j = new Jelly { color = -5, ammo = 0, group = -1, half = half };
            var sp = S(half == 1 ? "Art/Blockers/Half_Jelly_White_Back" : "Art/Blockers/Half_Jelly_Black_Back");
            var sr = MakeSprite(jellyRoot, sp, Vector3.zero, 1f, 20, Color.white);
            j.sr = sr; j.t = sr.transform;
            j.sizeMul = 1.05f / (sp.bounds.size.x * JellyQueueScale);
            j.label = MakeLabel(j.t, "", 0.05f, Color.white, 21, Vector3.zero);
            jellies.Add(j);
            return j;
        }

        bool SendHalf(Jelly j)
        {
            if (j.state != JState.Queue || j.row != 0) { Wiggle(j); return false; }
            int slot = -1;
            for (int i = 0; i < holderCap; i++) if (holder[i] == null) { slot = i; break; }
            Jelly partner = null;
            for (int i = 0; i < holderCap; i++) if (holder[i] != null && holder[i].half > 0 && holder[i].half != j.half) { partner = holder[i]; break; }
            if (slot < 0 && partner == null) { Wiggle(j); counterWarnT = Now; scen.Play("Level_Warning", this, Now); return false; }
            ClearHint();
            int c = j.col;
            if (partner != null)
            {
                // its other half is in the holder: it flies straight onto it and both vanish (no slot needed)
                columns[c].Remove(j); LayoutColumn(c, false); MeltIce(1); FlipLocks();
                j.state = JState.Gone; jellies.Remove(j);
                var pa = partner; var from = j.t;
                holder[pa.slot] = null; pa.state = JState.Gone; jellies.Remove(pa);
                Burst(pa.home, Color.white, 14, 2.6f, 0.6f, 0.16f); Burst(pa.home, new Color(0.08f, 0.08f, 0.1f), 14, 2.6f, 0.6f, 0.16f);
                Shrink(from, 0.3f); Shrink(pa.t, 0.3f);
                Play("Merger"); Haptics.Play(HapticType.Hard, Now);
                holderCompactPending = true; CompactHolder();
                return true;
            }
            columns[c].Remove(j);
            LayoutColumn(c, false);
            MeltIce(1);
            FlipLocks();
            holder[slot] = j; j.slot = slot; j.state = JState.Holder; j.home = HolderPos(slot);
            j.sr.sprite = S(j.half == 1 ? "Art/Blockers/Half_Jelly_White" : "Art/Blockers/Half_Jelly_Black");
            j.sizeMul = 1.05f / (j.sr.sprite.bounds.size.x * JellyHolderScale);
            scen.Play("Shooter_To_Conveyor", j, Now);
            for (int i = 0; i < holderCap; i++)
            {
                var o = holder[i];
                if (o == null || o == j || o.half == 0 || o.half == j.half) continue;
                var a = j; var b = o;                                   // yin meets yang
                Schedule(0.3f, () =>
                {
                    var mid = (a.home + b.home) * 0.5f;
                    foreach (var h in new[] { a, b })
                    {
                        if (h.state != JState.Holder) continue;
                        holder[h.slot] = null; h.state = JState.Gone; jellies.Remove(h);
                        Shrink(h.t, 0.3f);
                    }
                    Burst(mid, Color.white, 14, 2.6f, 0.6f, 0.16f); Burst(mid, new Color(0.08f, 0.08f, 0.1f), 14, 2.6f, 0.6f, 0.16f);   // Half_Jelly_PS_YinYang
                    Play("Merger"); Haptics.Play(HapticType.Hard, Now);
                    holderCompactPending = true; CompactHolder();
                });
                break;
            }
            return true;
        }

        public int HalfCount { get { int n = 0; foreach (var j in jellies) if (j.half > 0) n++; return n; } }

        public int LockedCount { get { int n = 0; foreach (var j in jellies) if (j.flip == 2 && j.state == JState.Queue) n++; return n; } }
        public int FlipCount { get { int n = 0; foreach (var j in jellies) if (j.flip != 0) n++; return n; } }

        public int NestingCount { get { int n = 0; foreach (var j in jellies) if (j.layers != null && j.layer * 2 < j.layers.Length) n++; return n; } }

        void OnSpent(Jelly j)
        {
            if (j.group < 0 && NextLayer(j)) return;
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
            bool wasQueue = j.state == JState.Queue;
            if (j.state == JState.Queue) { columns[j.col].Remove(j); LayoutColumn(j.col, false); }
            else if (j.state == JState.Holder) { holder[j.slot] = null; holderCompactPending = true; }
            else if (j.state == JState.Belt) belt.Remove(j);
            j.state = JState.Gone;
            jellies.Remove(j);
            // original Shooter_Destroy: 0.4 s, scale 1 -> 0.64 -> 0, rises and spins (sound + haptic from the scenario)
            scen.Stop(j);
            scen.Play("Shooter_Destroy", j, Now);
            dying.Add(new Dying { j = j, start = Now, basePos = j.t.position - j.idleOffset, baseScale = j.t.localScale.x });
            if (j.state == JState.Gone && holderCompactPending) { holderCompactPending = false; CompactHolder(); }
            if (wasQueue) MeltIce(1);
            if (!j.firework && !j.Blocker && j.color >= 0) { CrateProgress(j.color); EatCupcake(j.color); }
        }

        // ---- fast loop (original TreadmillController.UpdateFastLoopAnimation / MoveAllMachinesToTreadmillAsync) ----------
        // Seen on the real game: when every jelly that is left fits on the belt, the game sends them all by itself and the
        // belt runs a 2 s lap (_treadmillFastAnimationLoopDuration) instead of 5.1 s until the picture is done.
        // Not while locked blockers (ice, cones) are left, as in the original (HasLockedMachines).
        bool fastLoop;
        float fastBlend;
        public bool FastLoopActive { get { return fastLoop; } }
        float BeltSpeedMul { get { return Mathf.Lerp(1f, GameConfig.BeltLoopSeconds / GameConfig.BeltFastLoopSeconds, fastBlend); } }

        void UpdateFastLoop(float dt)
        {
            fastBlend = Mathf.MoveTowards(fastBlend, fastLoop ? 1f : 0f, dt / 0.4f);
            if (fastLoop || gstate != GState.Playing || mode != Mode.None || CurrentScreen != GameScreen.Game) return;
            if (AnyPopup || grid == null || grid.remaining == 0) return;
            int left = 0;
            foreach (var j in jellies)
            {
                if (j.state == JState.Gone || j.firework) continue;
                if (j.Blocker || (j.flip == 2 && j.state == JState.Queue) || j.half > 0) return;
                if (j.state == JState.Queue || j.state == JState.Holder) left++;
            }
            if (left == 0 || left > BeltCapacity - BeltUsed()) return;
            fastLoop = true;
            // send everything: holder first, then the queues front to back (linked groups go together)
            var order = new List<Jelly>();
            for (int i = 0; i < holder.Length; i++) if (holder[i] != null && !holder[i].firework) order.Add(holder[i]);
            for (int r = 0; r < 40; r++)
                for (int c = 0; c < columns.Length; c++)
                    if (r < columns[c].Count) order.Add(columns[c][r]);
            foreach (var j in order)
            {
                if (j.state != JState.Queue && j.state != JState.Holder) continue;
                Reveal(j);
                TrySend(UnitOf(j), true);
            }
            Haptics.Play(HapticType.Soft, Now);
        }

        // original: the ice block (Ice_Blocker_Wiggle) or the hidden cloth (Hidden_Blocker_Wiggle) shakes instead of the jelly
        void Wiggle(Jelly j) { scen.Play(j.mower >= 0 ? "Ice_Wiggle" : (j.crate || j.weight >= 0) && j.ice > 0 ? "Crate_Wiggle" : j.ice > 0 ? "Ice_Wiggle" : j.hidden ? "Hidden_Wiggle" : "Shooter_Wiggle", j, Now); }

        void OnLapEnd(Jelly j)
        {
            // fast loop: jellies with ammo keep riding instead of returning to the holder, while laps still hit something
            if (fastLoop && j.ammo > 0 && j.lapHits > 0 && !j.layerPause) { j.d -= path.Length; j.lapHits = 0; return; }
            j.layerPause = false;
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
            j.t.localScale = Vector3.one * JellyHolderScale;
            j.sr.sortingOrder = 20;
            j.label.SetOrder(21);
            j.sr.color = j.ammo > 0 ? Color.white : new Color(1, 1, 1, 0.75f);
            scen.Play("Conveyor_To_Shooter", j, Now);   // original landing wobble back in the holder
        }

        // ---- boosters ------------------------------------------------------------------------------------------
        void OnBooster(int which)
        {
            if (gstate != GState.Playing) return;
            if (which == 2) { UseMerger(); return; }
            if (which == 3)
            {
                if (stock[3] <= 0) { Toast("No extra slots left"); return; }
                if (holderCap >= (superHolder ? 7 : 6)) return;   // real game: silently ignored at 6 slots (7 with the super holder)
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
            SetClawView(m == Mode.Claw);
            RefreshHud();                         // the selection window explains it (UpdateClawBanner)
        }

        void EndMode() { mode = Mode.None; SetClawView(false); hintHeld = false; Hint(""); RefreshHud(); }

        // ---- Merger: merges same-coloured jellies in the holder (original: ActivateHolderMerge / MergeMachinesByColor) ----
        bool HasMergeOptions()
        {
            var seen = new HashSet<int>();
            for (int i = 0; i < holderCap; i++)
            {
                var j = holder[i];
                if (j == null || j.firework) continue;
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
                if (j == null || j.firework) continue;
                j.group = -1;
            }
            for (int i = 0; i < holderCap; i++)
            {
                var j = holder[i];
                if (j == null || j.firework || j.ammo > 0) continue;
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
                if (j == null || j.firework) continue;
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
                    m.flyDur = 0.25f;                       // real: lifts and arcs over in ~0.25 s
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

        // ---- Propeller (original PixelFightPropellerBoosterController): the picked jelly gets propeller blades, lifts out
        // of its slot, flies to the board edge next to its first target and then circles the board counter-clockwise just
        // outside the cells, firing at its colour as it passes. Targets are peeled from the outside in, round-robin over the
        // bottom, right, top and left edges (FindBottomEdge / FindRightEdge / FindTopEdge / FindLeftEdge). Ammo left over:
        // it flies back to its slot; spent: it is destroyed like any empty jelly.
        class PropFlight { public Jelly j; public Vector3 home; public List<Vector3> path; public List<float> at; public List<Vector2Int> shots; public float t0, total; public int next; public Transform blades; public bool spent; }
        PropFlight prop;
        static Sprite bladeSprite;

        List<Vector2Int> PropellerTargets(int color, int max)
        {
            var left = new HashSet<int>();
            for (int i = 0; i < level.w * level.h; i++) if (grid.c[i] == color || (color == BoardGrid.JOKER && grid.c[i] >= 0)) left.Add(i);
            var res = new List<Vector2Int>();
            int W = level.w, H = level.h;
            while (res.Count < max && left.Count > 0)
            {
                int before = res.Count;
                // bottom edge: per column the lowest cell, left to right
                for (int x = 0; x < W && res.Count < max; x++) for (int y = 0; y < H; y++) { int i = y * W + x; if (left.Contains(i)) { left.Remove(i); res.Add(new Vector2Int(x, y)); break; } }
                // right edge: per row the rightmost, bottom to top
                for (int y = 0; y < H && res.Count < max; y++) for (int x = W - 1; x >= 0; x--) { int i = y * W + x; if (left.Contains(i)) { left.Remove(i); res.Add(new Vector2Int(x, y)); break; } }
                // top edge: per column the highest, right to left
                for (int x = W - 1; x >= 0 && res.Count < max; x--) for (int y = H - 1; y >= 0; y--) { int i = y * W + x; if (left.Contains(i)) { left.Remove(i); res.Add(new Vector2Int(x, y)); break; } }
                // left edge: per row the leftmost, top to bottom
                for (int y = H - 1; y >= 0 && res.Count < max; y--) for (int x = 0; x < W; x++) { int i = y * W + x; if (left.Contains(i)) { left.Remove(i); res.Add(new Vector2Int(x, y)); break; } }
                if (res.Count == before) break;
            }
            return res;
        }

        void UsePropeller(Jelly j)
        {
            if (j.Blocker || j.firework || prop != null) { Wiggle(j); return; }
            Reveal(j);
            var targets = PropellerTargets(j.color, j.ammo);
            if (targets.Count == 0) { Wiggle(j); Toast("Nothing of this colour is left"); return; }
            foreach (var t in targets) grid.DestroyCell(t.y * level.w + t.x);    // resolved now, shown as the jelly flies past
            int shown = j.ammo;                   // the counter ticks down shot by shot as it flies
            j.ammo -= targets.Count;
            stock[0]--;
            EndMode();
            Play("ClawIn");
            // perimeter just outside the cells; each target is fired from the point beside it on its edge
            float m = cellSize * 1.4f;
            float L = gridLeft - cellSize * 0.5f - m, R = gridLeft + (level.w - 0.5f) * cellSize + m;
            float B = gridBottom - cellSize * 0.5f - m, T = gridBottom + (level.h - 0.5f) * cellSize + m;
            float P = 2f * (R - L) + 2f * (T - B);
            Func<Vector3, float> param = q =>
            {
                // nearest perimeter position, counter-clockwise from the bottom-left corner (bottom, right, top, left)
                float db = Mathf.Abs(q.y - B), dr = Mathf.Abs(q.x - R), dt = Mathf.Abs(q.y - T), dl = Mathf.Abs(q.x - L);
                float mn = Mathf.Min(Mathf.Min(db, dr), Mathf.Min(dt, dl));
                if (mn == db) return Mathf.Clamp(q.x, L, R) - L;
                if (mn == dr) return (R - L) + Mathf.Clamp(q.y, B, T) - B;
                if (mn == dt) return (R - L) + (T - B) + (R - Mathf.Clamp(q.x, L, R));
                return 2f * (R - L) + (T - B) + (T - Mathf.Clamp(q.y, B, T));
            };
            Func<float, Vector3> point = s2 =>
            {
                s2 = Mathf.Repeat(s2, P);
                if (s2 < R - L) return new Vector3(L + s2, B, 0f); s2 -= R - L;
                if (s2 < T - B) return new Vector3(R, B + s2, 0f); s2 -= T - B;
                if (s2 < R - L) return new Vector3(R - s2, T, 0f); s2 -= R - L;
                return new Vector3(L, T - s2, 0f);
            };
            var f = new PropFlight { j = j, home = j.t.position, path = new List<Vector3>(), at = new List<float>(), shots = targets, t0 = Now, spent = j.ammo <= 0 };
            const float Lift = 0.45f, Speed = 16f, MinGap = 0.06f;
            float s0 = param(CellPos(targets[0].x, targets[0].y));
            Vector3 start = point(s0);
            float tcur = Lift + Vector3.Distance(f.home, start) / Speed;
            f.path.Add(f.home); f.at.Add(0f);
            f.path.Add(f.home + new Vector3(0f, 0.6f, 0f)); f.at.Add(Lift);
            f.path.Add(start); f.at.Add(tcur);
            var shotAt = new List<float>();
            float sPrev = s0;
            foreach (var tg in targets)
            {
                float sp = param(CellPos(tg.x, tg.y));
                float ds = Mathf.Repeat(sp - sPrev, P);
                // walk the perimeter (corner by corner) to this target
                int steps = Mathf.Max(1, Mathf.CeilToInt(ds / (cellSize * 2f)));
                for (int k = 1; k <= steps; k++) { tcur += ds / steps / Speed; f.path.Add(point(sPrev + ds * k / steps)); f.at.Add(tcur); }
                tcur += MinGap;
                f.path.Add(point(sp)); f.at.Add(tcur);
                shotAt.Add(tcur);
                sPrev = sp;
            }
            tcur += 0.25f;
            f.path.Add(f.spent ? point(sPrev) + new Vector3(0f, 0.4f, 0f) : f.home); f.at.Add(tcur + (f.spent ? 0.2f : Vector3.Distance(point(sPrev), f.home) / Speed));
            f.total = f.at[f.at.Count - 1];
            f.at.TrimExcess();
            for (int i = 0; i < targets.Count; i++) { var tg = targets[i]; int left = shown - i - 1; Schedule(shotAt[i], () => { if (j.t != null) { Shoot(j, tg.x, tg.y, 0f, grid.blockId[tg.y * level.w + tg.x] >= 0); j.label.Set(left.ToString()); } }); }
            // blades: the top of the original Propeller booster icon, spinning (scale-x flip) above the jelly
            if (bladeSprite == null) { var ic = S("Art/UI/Booster_Icon_Propeller"); if (ic != null) { var r = ic.rect; bladeSprite = Sprite.Create(ic.texture, new Rect(r.x, r.y + r.height * 0.58f, r.width, r.height * 0.42f), new Vector2(0.5f, 0.15f), ic.pixelsPerUnit); } }
            if (bladeSprite != null)
            {
                var bs = MakeSprite(fxRoot, bladeSprite, j.t.position, 1f, 120);
                bs.transform.localScale = Vector3.one * (0.9f / bladeSprite.bounds.size.x);
                f.blades = bs.transform;
            }
            j.prop = true;
            prop = f;
            RefreshHud();
        }

        void UpdatePropeller()
        {
            if (prop == null) return;
            var f = prop; var j = f.j;
            float t = Now - f.t0;
            if (j.t == null) { if (f.blades != null) Kill(f.blades.gameObject); prop = null; return; }
            int i = 1; while (i < f.at.Count - 1 && f.at[i] < t) i++;
            float a = f.at[i - 1], b = f.at[i];
            float k = b <= a ? 1f : Mathf.Clamp01((t - a) / (b - a));
            if (i <= 2) k = Mathf.SmoothStep(0f, 1f, k);
            j.t.position = Vector3.Lerp(f.path[i - 1], f.path[i], k);
            float baseScale = j.state == JState.Holder ? JellyHolderScale : JellyQueueScale;
            float lift = Mathf.Clamp01(t / 0.3f) * Mathf.Clamp01((f.total - t) / 0.3f);
            j.t.localScale = Vector3.one * baseScale * (1f + 0.15f * lift);
            if (f.blades != null)
            {
                f.blades.position = j.t.position + new Vector3(0f, 0.55f + 0.1f * lift, -3f);   // in front of the 3D body (depth-tested)
                float spin = Mathf.Cos(t * 40f);
                f.blades.localScale = new Vector3(Mathf.Abs(spin) * 0.85f + 0.15f, 1f, 1f) * (0.9f / bladeSprite.bounds.size.x) * Mathf.Clamp01(t / 0.25f + 0.01f);
            }
            if (t >= f.total)
            {
                if (f.blades != null) Kill(f.blades.gameObject);
                j.prop = false;
                prop = null;
                if (f.spent) OnSpent(j); else j.t.position = f.home;
            }
        }

        float sendFlyOverride;
        class ClawFx { public Transform t; public Vector3 from; public float start; public Jelly target; }
        ClawFx clawFx;

        void UpdateClawFx()
        {
            if (clawFx == null || clawFx.t == null) return;
            float t = Now - clawFx.start;
            var j = clawFx.target;
            Vector3 jp = j.t.position + new Vector3(0, 0.45f, 0);
            if (t < 0.3f) clawFx.t.position = Vector3.Lerp(clawFx.from, jp, Mathf.SmoothStep(0f, 1f, t / 0.3f));
            else if (j.state == JState.Flying) clawFx.t.position = jp;
            else
            {
                float k = Mathf.Clamp01((t - 0.8f) / 0.25f);
                clawFx.t.position = Vector3.Lerp(jp, jp + new Vector3(2.5f, 4f, 0), k);
                if (k >= 1f) { Kill(clawFx.t.gameObject); clawFx = null; }
            }
        }

        void UseClaw(Jelly j)
        {
            if (j.Blocker) { Toast("Blockers cannot be picked"); return; }
            if (BeltCapacity - BeltUsed() < UnitOf(j).Count) { Wiggle(j); counterWarnT = Now; return; }
            Reveal(j);
            stock[1]--;
            mode = Mode.None; hintHeld = false; Hint(""); RefreshHud();
            clawBannerOn = false;
            Play("ClawIn");
            var grab = j;
            var claw = MakeSprite(fxRoot, S("Art/UI/Booster_Icon_Claw"), cam.transform.position + new Vector3(4.2f, 6.5f, 10f), 1f, 60);
            claw.transform.localScale = Vector3.one * (1.3f / Mathf.Max(claw.sprite.bounds.size.x, claw.sprite.bounds.size.y));
            clawFx = new ClawFx { t = claw.transform, from = claw.transform.position, start = Now, target = grab };
            Schedule(0.3f, () =>
            {
                SetClawView(false);                      // screen scrolls back while the claw carries the jelly
                if (grab.state != JState.Queue && grab.state != JState.Holder) return;
                sendFlyOverride = 0.5f;
                TrySend(UnitOf(grab), true);
                sendFlyOverride = 0f;
                Play("ClawOut");
            });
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
                foreach (var j in columns[c]) cols[c].Add(Snap(j));
            }
            var hl = new List<Jelly>();
            var hv = new List<int[]>();
            for (int i = 0; i < holderCap; i++)
                if (holder[i] != null && !holder[i].firework) hl.Add(holder[i]);
            // same canonical order as the solver's holder (order, colour, ammo)
            hl.Sort((x, y) => { int k = (x.order * 64 + x.color).CompareTo(y.order * 64 + y.color); return k != 0 ? k : x.ammo.CompareTo(y.ammo); });
            foreach (var h in hl) hv.Add(SnapHolder(h));

            LevelGenerator.Move mv;
            if (!LevelGenerator.PlanNext(grid, cols, hv, holderCap, out mv, budget, fallbackBest)) return false;
            foreach (int c in mv.queueCols) unit.Add(columns[c][0]);
            foreach (int i in mv.holderIdx) unit.Add(hl[i]);
            return unit.Count > 0;
        }

        int predictRemaining = -1;
        string predictedSumm;
        string LiveSumm()
        {
            var cols = new List<int[]>[columns.Length];
            for (int c = 0; c < columns.Length; c++) { cols[c] = new List<int[]>(); foreach (var j in columns[c]) cols[c].Add(Snap(j)); }
            var hv = new List<int[]>();
            for (int i = 0; i < holderCap; i++) if (holder[i] != null && !holder[i].firework) hv.Add(SnapHolder(holder[i]));
            return LevelGenerator.Summ(grid, cols, hv);
        }
        string predictMove;

        public static int AutoBudgetMul = 1;   // tools: deeper search when solving a hard level offline
        public readonly List<string> autoMoves = new List<string>();   // what the auto player tapped (q<col> / h<slot>)
        void AutoStep(float dt)
        {
            autoTimer -= dt;
            if (autoTimer > 0f) return;
            autoTimer = 0.25f;
            if (BeltUsed() > 0) return;     // play one move at a time, exactly like the solver assumes
            if (mowers.Count > 0 || mowerPending.Count > 0) return;   // the solver assumes a hedge / wires are gone once its key moves
            if (predictRemaining >= 0)
            {
                string live = LiveSumm();
                if (predictedSumm != null && live != predictedSumm) Debug.Log("DIVERGE level=" + levelNum + " move=" + predictMove + " | predicted " + predictedSumm + " | live " + live);
                predictRemaining = -1;
            }

            List<Jelly> unit;
            bool planned = PlanLive(out unit, 12000 * AutoBudgetMul, true);
            if (planned && LevelGenerator.LastUsedFallback) planned = PlanLive(out unit, 80000 * AutoBudgetMul, true);   // search deeper before guessing
            if (planned)
            {
                if (LevelGenerator.LastUsedFallback) Debug.Log("AUTOFALLBACK " + DebugState() + " wallHp=" + (grid.walls.Length > 0 ? WallHpTotal : 0) + " unit=" + unit.Count + " nodes=" + LevelGenerator.LastNodes);
                // record what the solver model predicts for this move, to catch live/solver divergence
                var sim = grid.Clone();
                var cs = new int[unit.Count]; var am = new int[unit.Count];
                for (int u = 0; u < unit.Count; u++) { cs[u] = unit[u].color; am[u] = unit[u].ammo; }
                if (unit.Count == 1) sim.SimLap(cs[0], am[0]); else sim.SimGroupLap(cs, am);
                predictRemaining = fastLoop ? -1 : sim.remaining;
                predictedSumm = LevelGenerator.LastUsedFallback ? null : LevelGenerator.LastPredicted;
                predictMove = string.Join(",", System.Array.ConvertAll(cs, x => x.ToString())) + " ammo " + string.Join(",", System.Array.ConvertAll(am, x => x.ToString()));
                autoMoves.Add(unit[0].state == JState.Queue ? "q" + unit[0].col : "h" + unit[0].slot);
                TrySend(unit, false);
                return;
            }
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

        Sprite popupArt;          // optional illustration shown in the next popup (e.g. Out of Space)
        float popupOpenT = -10f;

        SpriteRenderer MakeSliced(Transform parent, Sprite s, Vector3 pos, float w, float h, int order, Color? col = null)
        {
            var sr = MakeSprite(parent, s, pos, 1f, order, col);
            if (s != null && s.border.sqrMagnitude > 0f) { sr.drawMode = SpriteDrawMode.Sliced; sr.size = new Vector2(w, h); }
            else if (s != null) sr.transform.localScale = new Vector3(w / s.bounds.size.x, h / s.bounds.size.y, 1f);
            return sr;
        }

        // the original's popup: blue-framed beige panel, blue ribbon header with the title, green buttons
        void PopupPanel(Vector3 centre, float w, float h, string title, bool dim = true)
        {
            if (dim)
            {
                var d = MakeSprite(popupRoot, whiteSprite, Vector3.zero, 1f, 200, new Color(0, 0, 0, 0.98f));
                d.transform.localScale = new Vector3(60f, 60f, 1f);
            }
            MakeSliced(popupRoot, S("Art/Popup/GenericPopups_Base_Generic_BG"), centre, w, h, 201);
            float top = centre.y + h * 0.5f;
            if (!string.IsNullOrEmpty(title))
            {
                var hs = S("Art/Popup/GenericPopups_Base_Generic_Header");
                float hw = Mathf.Min(w * 0.92f, 6.6f);
                MakeSliced(popupRoot, hs, new Vector3(centre.x, top + 0.05f, 0), hw, hw * 0.38f, 203);
                var tl = MakeLabel(popupRoot, title, title.Length > 12 ? 0.075f : 0.09f, Color.white, 205, new Vector3(centre.x, top + 0.2f, 0));
            }
        }

        SpriteRenderer GreenButton(Vector3 pos, float w, float h, string text, Action act, Sprite custom = null)
        {
            SpriteRenderer bs = custom != null ? MakeSprite(popupRoot, custom, pos, 0.7f, 202) : MakeSliced(popupRoot, S("Art/Popup/Green_Button"), pos, w, h, 202);
            MakeOutlinedLabel(popupRoot, text, text.Length > 12 ? 0.075f : 0.1f, 205, pos + new Vector3(0, 0.02f, 0), Color.white, 0.3f);
            popupButtons.Add(new Btn { sr = bs, act = act, go = bs.gameObject });
            return bs;
        }

        void CloseButton(Vector3 pos, Action onClose, float px = 90)
        {
            lastClosePos = pos;
            var cs = S("Art/Popup/Close_ButtonRevamp") ?? S("Art/UI/Button_Close");
            var x = MakeSprite(popupRoot, cs, pos, (px * 0.010375f) / cs.bounds.size.x, 206);
            popupButtons.Add(new Btn { sr = x, act = onClose, go = x.gameObject });
        }

        // ---- popup open animation: the original PopUp tween (gameitems/animation/animationcurvedata/0.asset) ---------------
        // Backdrop at 0.98 alpha at once; the panel (the popup's PopUpContainer) scales along PopUpEntranceCurve over
        // PopUpPanelEnterDuration 0.15 s (0.81 -> 1.01 -> 0.99 -> 1). Closing has no animation (Popup_Out is empty; the
        // BlueStacks recording shows popup and dim gone in one frame). Pause, level card: no open animation in the real game.
        static AnimationCurve popCurve;
        static AnimationCurve PopCurve()
        {
            if (popCurve != null) return popCurve;
            popCurve = new AnimationCurve(
                new Keyframe(0.023357391f, 0.80944824f, 0.73627496f, 0.73627496f),
                new Keyframe(0.2922908f, 0.980096f, 0.5038375f, 0.5038375f),
                new Keyframe(0.4158972f, 1.009709f, 0.030896194f, 0.030896194f),
                new Keyframe(0.6740567f, 0.9935844f, 0.0329071f, 0.0329071f),
                new Keyframe(0.8836934f, 1.0068251f, -0.0019572305f, -0.0019572305f),
                new Keyframe(1f, 1f, 0f, 0f));
            return popCurve;
        }
        const float PopEnter = 0.15f;
        Transform popAnimT; int popAnimKind; Vector2 popAnimBase;     // kind 0: PopUp tween, 1: HamburgerPopupIn

        /// <summary>Starts the open animation of an original popup on its container (PopUpContainer in the original).</summary>
        void AnimatePopupOpen(Transform root, string container, int kind = 0)
        {
            popAnimT = FindDeep(root, container);
            popAnimKind = kind;
            if (popAnimT is RectTransform r) popAnimBase = r.anchoredPosition;
            popupOpenT = Now;
            UpdatePopupAnim();
        }

        static float Smooth01(float a, float b, float t) { float k = Mathf.Clamp01((t - a) / (b - a)); return k * k * (3f - 2f * k); }

        void UpdatePopupAnim()
        {
            if (popupRoot == null) return;
            float t = Now - popupOpenT;
            if (uiPopup != null)
            {
                if (popAnimT == null) return;
                if (popAnimKind == 1)
                {
                    // HamburgerPopupIn (popupstyle): PopupHolder slides in from x +458.8 in 0.083 s, then its width swells
                    // 1069 -> 1088.6 (0.117 s) and back (0.267 s); keys have flat tangents
                    float x = Mathf.Lerp(458.8f, 0f, Smooth01(0f, 0.0833f, t));
                    float wv = t < 0.1167f ? Smooth01(0.0833f, 0.1167f, t) : 1f - Smooth01(0.1167f, 0.2667f, t);
                    ((RectTransform)popAnimT).anchoredPosition = popAnimBase + new Vector2(x, 0f);
                    popAnimT.localScale = new Vector3(1f + (1088.5862f / 1069f - 1f) * wv, 1f, 1f);
                }
                else
                {
                    float sc = t >= PopEnter ? 1f : PopCurve().Evaluate(t / PopEnter);
                    popAnimT.localScale = new Vector3(sc, sc, 1f);
                }
                return;
            }
            // our own sprite popups: same tween on the whole popup
            float s2 = t >= PopEnter ? 1f : PopCurve().Evaluate(Mathf.Max(0f, t) / PopEnter);
            popupRoot.localScale = new Vector3(s2, s2, 1f);
        }

        // ---- original Animators, stepped from our clock: clips play in real time in the game, tests that call Tick see the
        // same frames, and batch runs (no frames to watch) jump opening clips to their end.
        readonly List<Animator> drivenAnims = new List<Animator>();
        void DriveAnimator(Animator a)
        {
            if (a == null || a.runtimeAnimatorController == null || drivenAnims.Contains(a)) return;
            a.enabled = false;
            drivenAnims.Add(a);
        }
        void DriveAnimators(Transform root) { if (root != null) foreach (var a in root.GetComponentsInChildren<Animator>(true)) DriveAnimator(a); }
        void UpdateDrivenAnimators(float dt)
        {
            for (int i = drivenAnims.Count - 1; i >= 0; i--)
            {
                var a = drivenAnims[i];
                if (a == null) { drivenAnims.RemoveAt(i); continue; }
                if (a.gameObject.activeInHierarchy) a.Update(dt);
            }
        }

        // ---- deadlock: nothing can reach the remaining cells ----------------------------------------------------------
        /// <summary>
        /// Design choice: a jelly in the queue or holder whose colour has no cells left anywhere can never fire again, so it dissolves
        /// (otherwise Firework / Joker / Propeller could leave useless jellies that clog the holder). Generated levels never trigger this
        /// on their own, because every generated jelly is used up.
        /// </summary>
        public static bool DisableObsoleteCleanup;   // tests that place debug jellies of arbitrary colours switch this off

        void CleanupObsolete()
        {
            if (DisableObsoleteCleanup) return;
            var alive = new bool[Palette.Count];
            foreach (int v in grid.c) if (v >= 0) alive[v] = true;
            for (int c2 = 0; c2 < alive.Length; c2++) if (!alive[c2] && grid.PencilColourAlive(c2)) alive[c2] = true;
            for (int i = jellies.Count - 1; i >= 0; i--)
            {
                var j = jellies[i];
                if (j.Blocker || j.firework || j.group >= 0 || j.color < 0) continue;
                if (j.state != JState.Queue && j.state != JState.Holder) continue;
                if (!alive[j.color]) Vanish(j);
            }
        }

        // planner snapshot of one jelly: {colour, ammo, group, ice, order, cone, crate, mower + 1, weight + 1, nesting layers left...}
        static int[] Snap(Jelly j)
        {
            var b = new List<int> { j.iceAmmo > 0 ? j.iceColor : j.color, j.iceAmmo > 0 ? j.iceAmmo : j.ammo, j.iceAmmo > 0 ? j.iceGroup : j.group, j.ice, j.order, j.cone, j.crate && j.ice > 0 ? j.crateColor + 2 : 0, j.mower + 1, j.weight + 1, j.flip, j.half };
            if (j.layers != null) for (int i = j.layer * 2; i < j.layers.Length; i++) b.Add(j.layers[i]);
            return b.ToArray();
        }
        static int[] SnapHolder(Jelly h)
        {
            var b = new List<int> { h.color, h.ammo, h.group, 0, h.order, 0, 0, 0, 0, 0, h.half };
            if (h.layers != null) for (int i = h.layer * 2; i < h.layers.Length; i++) b.Add(h.layers[i]);
            return b.ToArray();
        }

        bool Available(Jelly m) { return (m.state == JState.Queue && m.row == 0 && !m.Blocker && m.flip != 2) || m.state == JState.Holder; }

        bool UnitHits(List<Jelly> unit)
        {
            var g = grid.Clone();
            int hits = 0;
            foreach (var m in unit) hits += g.SimLap(m.color, m.ammo);
            return hits > 0;
        }

        bool IsDeadlocked()
        {
            foreach (var f in jellies) if (f.firework && f.state == JState.Holder) return false;
            // a half jelly at the front can still go to a free holder slot
            { int free = 0; for (int i = 0; i < holderCap; i++) if (holder[i] == null) free++; bool hasW = false, hasB = false; foreach (var hh in jellies) if (hh.state == JState.Holder) { if (hh.half == 1) hasW = true; if (hh.half == 2) hasB = true; }
              foreach (var hj in jellies) if (hj.half > 0 && hj.state == JState.Queue && hj.row == 0 && (free > 0 || (hj.half == 1 ? hasB : hasW))) return false; }
            // 1. any jelly (or linked group) that can be tapped now and would hit something
            foreach (var j in jellies)
            {
                if (j.Blocker || !Available(j)) continue;
                var u = UnitOf(j);
                bool ok = true;
                foreach (var m in u) if (!Available(m)) ok = false;
                if (ok && u.Count <= BeltCapacity && UnitHits(u)) return false;
            }
            // 2. boosters that could still help
            if (stock[1] > 0)
                foreach (var j in jellies)
                    if (j.state == JState.Queue && j.ice <= 0 && UnitHits(UnitOf(j))) return false;
            if (stock[0] > 0)
                foreach (var j in jellies)
                {
                    if (j.Blocker || j.ammo <= 0 || (j.state != JState.Queue && j.state != JState.Holder)) continue;
                    for (int y = 0; y < level.h; y++)
                        for (int x = 0; x < level.w; x++)
                            if (grid.c[y * level.w + x] == j.color && !grid.Covered(x, y)) return false;
                }
            if (stock[2] > 0 && HasMergeOptions()) return false;
            return true;
        }

        void Deadlock()
        {
            gstate = GState.Failed;
            scen.Play("Level_Fail", this, Now);
            Schedule(0.5f, ShowDeadlock);
        }

        // not in the real game (its levels never dead-lock); shown on the original Are You Sure popup with the lose-a-life
        // picture instead of a hand-built panel
        void ShowDeadlock()
        {
            Action lose = () => { LoseLife(); ShowLevelCard(); };
            ShowAysPopup("No Moves Left!", "UI/LoseALifeImage", true, lose, lose, "Continue");
        }

        // ---- pre-boosters (unlock at levels 17 / 20 / 23; effects INFERRED from the original's code names) ----------------
        static readonly int[] PreUnlock = { 17, 20, 23 };
        static readonly string[] PreName = { "Firework", "Joker", "Extra Slot" };
        static readonly string[] PreSprite = { "Art/UI/Pre_Firework", "Art/UI/Pre_Joker", "Art/UI/Pre_Skateboard" };
        readonly bool[] preSel = new bool[3];
        int preLevel;

        int PreStock(int i) { return PlayerPrefs.GetInt("pre" + i, 3); }
        void SetPreStock(int i, int v) { PlayerPrefs.SetInt("pre" + i, Mathf.Max(0, v)); }

        /// <summary>Opens the level card with pre-booster slots when any are unlocked, otherwise starts the level.</summary>
        void GoToLevel(int n)
        {
            for (int i = 0; i < 3; i++) preSel[i] = false;
            if (n >= PreUnlock[0]) ShowPreCard(n);
            else if (CurrentScreen == GameScreen.Game) LoadLevel(n);
            else StartLevel(n);
        }

        static readonly string[] PreArt = { "Art/Popup/Prebooster_Firework", "Art/Popup/Prebooster_Joker", "Art/Popup/Prebooster_ExtraSkateboard" };
        void ShowPreCard(int n)
        {
            preLevel = n;
            ClearPopup();
            BuildLevelCard(n, "Play", () =>
            {
                ClearPopup();
                if (CurrentScreen == GameScreen.Game) LoadLevel(n); else StartLevel(n);
                ApplyPreBoosters();
            }, () => { ClearPopup(); if (CurrentScreen == GameScreen.Game) ShowLobby(); }, true);
        }

        void ApplyPreBoosters()
        {
            if (preSel[2] && PreStock(2) > 0)
            {
                // original PreBoosterTutorial_ExtraSkateboard: "Add an extra skateboard to your conveyor to carry more jellies
                // at once!" - the belt counter goes 5/5 -> 6/6 with a "+1" pop (ExtraSkateboardPreboosterAnim), holder unchanged
                SetPreStock(2, PreStock(2) - 1);
                BeltCapacity = 6;
                skateStackShown = -1;
                if (beltCounter != null) { var lr = beltCounter.main.transform.parent; FloatText("+1", lr.position + new Vector3(0.1f, 0.4f, 0f)); }
            }
            if (preSel[1] && PreStock(1) > 0)
            {
                SetPreStock(1, PreStock(1) - 1);
                var j = NewJelly(BoardGrid.JOKER, 30, -1);
                PlaceInHolder(j);
            }
            if (preSel[0] && PreStock(0) > 0)
            {
                SetPreStock(0, PreStock(0) - 1);
                var j = NewJelly(0, 0, -1);
                j.firework = true;
                if (j.mesh != null) { Kill(j.mesh.gameObject); j.mesh = null; j.sr.enabled = true; }
                j.sr.sprite = S("Art/UI/Pre_Firework");
                j.sizeMul = 1.15f / (j.sr.sprite.bounds.size.y * JellyQueueScale);   // real: ~118 px tall in the queue (pb_ingame.png)
                j.t.localScale = Vector3.one * JellyQueueScale * j.sizeMul;
                j.label.Set("");
                // real (pb_ingame.png, PixelFightFireworkPreBoosterController TopRowMin/Max 0..2): it waits in the queue at a
                // random column, rows 0-2, and launches when it reaches the front and is tapped
                int col = UnityEngine.Random.Range(0, columns.Length);
                int row = Mathf.Min(UnityEngine.Random.Range(0, 3), columns[col].Count);
                j.state = JState.Queue; j.col = col;
                columns[col].Insert(row, j);
                LayoutColumn(col, true);
                if (PlayerPrefs.GetInt("tut_fw", 0) == 0) Schedule(0.3f, ShowFireworkTutorial);
            }
            for (int i = 0; i < 3; i++) preSel[i] = false;
        }

        // ---- first-use booster card (real: level 17 after Play with the free Firework; firework_tutorial.png) -------------
        // Card: beige panel with blue rim x 117-783 y 290-1265, blue ribbon x 172-728 y 192-380 ("Firework" at y 272),
        // animated picture in a blue frame x 238-662 y 420-872, two brown lines at y 918 / 966, button holder from y 1015,
        // framed green Continue 350 x 150 at (450, 1112). It pops in: the backdrop fades in over 0.3 s while the card
        // scales from 0.1 to 1.08 and settles at 1 (about 0.35 s in all).
        Transform tutCard, tutScene;
        SpriteRenderer tutDim;
        float tutT = -10f;
        SpriteRenderer tutYellow, tutFw, tutHand, tutBoom;
        readonly List<GameObject> tutHole = new List<GameObject>();
        bool tutOpen;

        void ShowFireworkTutorial()
        {
            if (gstate != GState.Playing || CurrentScreen != GameScreen.Game) return;
            ClearPopup();
            // the original PreBoosterTutorial_Firework popup (animated demo), like the blocker intros
            if (Resources.Load<GameObject>("UI/Tut_Firework") != null)
            {
                var root = ShowOriginalPopup("UI/Tut_Firework").transform;
                var cg = root.GetComponent<CanvasGroup>(); if (cg != null) cg.alpha = 1f;
                DimBackdrop(root);
                UiButtonT(FindDeep(root, "ContinueButton"), () => { PlayerPrefs.SetInt("tut_fw", 1); ClearPopup(); });
                PlayAnim(root.GetComponent<Animator>(), "Popup_In", 0.84f);
                return;
            }
            float k = 0.010375f;
            tutDim = MakeSprite(popupRoot, whiteSprite, Vector3.zero, 1f, 200, new Color(0f, 0.008f, 0.06f, 0f));
            tutDim.transform.localScale = new Vector3(60f, 60f, 1f);
            tutCard = new GameObject("TutCard").transform;
            tutCard.SetParent(popupRoot, false);
            tutCard.position = P9(450, 780);
            var cr = tutCard;
            Vector3 L(float px, float py) { return P9(px, py) - P9(450, 780); }
            var bg = MakeSliced(cr, S("Art/Popup/GenericPopups_Base_Generic_BG"), Vector3.zero, 1f, 1f, 201);
            bg.transform.localPosition = L(450, 785); bg.size = new Vector2(694 * k, 1003 * k);
            var hold = S("Art/Popup/GenericPopups_Base_ButtonHolderRevamp");
            if (hold != null) { var hr = MakeSprite(cr, hold, Vector3.zero, 1f, 202); hr.transform.localPosition = L(450, 1128); hr.transform.localScale = new Vector3((626 * k) / hold.bounds.size.x, (232 * k) / hold.bounds.size.y, 1f); }
            var hs = MakeSliced(cr, S("Art/Popup/GenericPopups_Base_Generic_Header"), Vector3.zero, 595 * k, 215 * k, 203);
            hs.transform.localPosition = L(450, 288);
            var title = MakeOutlinedLabel(cr, "Firework", 0.105f, 205, Vector3.zero, Color.white, 0.3f);
            title.main.transform.parent.localPosition = L(450, 272);
            // picture frame + background
            MakeRoundRect(cr, Vector3.zero, 426 * k, 454 * k, 0.34f, new Color(20 / 255f, 60 / 255f, 150 / 255f), 203);
            MakeRoundRect(cr, Vector3.zero, 418 * k, 446 * k, 0.3f, new Color(40 / 255f, 110 / 255f, 240 / 255f), 203);
            for (int i = cr.childCount - 2; i < cr.childCount; i++) cr.GetChild(i).localPosition = L(450, 646);
            var fbg = S("Art/Popup/Firework_BG");
            var fb = MakeSprite(cr, fbg, Vector3.zero, (404 * k) / fbg.bounds.size.x, 204);
            fb.transform.localPosition = L(450, 646);
            tutScene = new GameObject("Scene").transform;
            tutScene.SetParent(cr, false);
            tutHole.Clear();
            int[] rowCol = { 0, 3, 12, 12, 12 };
            for (int y = 0; y < 5; y++)
                for (int x = 0; x < 7; x++)
                {
                    var c = MakeSprite(tutScene, cellSprite, Vector3.zero, 22.5f * k, 205, Palette.Colors[rowCol[y]] * (0.95f + 0.08f * ((x * 7 + y * 3) % 5) / 4f));
                    c.sharedMaterial = cellMat;
                    c.transform.localPosition = L(386 + x * 23.4f, 469 + y * 23f);
                    if (y < 2 && x >= 2 && x <= 4) tutHole.Add(c.gameObject);
                }
            var sk = S("Art/Belt/Skate_single");
            SpriteRenderer J(int col, float px, float py)
            {
                var js = S("Art/Jellies/Jelly_" + col);
                var r = MakeSprite(tutScene, js, Vector3.zero, (66 * k) / js.bounds.size.x, 207);
                r.transform.localPosition = L(px, py);
                return r;
            }
            J(0, 405, 712); J(12, 405, 790);
            tutYellow = J(3, 497, 712);
            if (sk != null)
            {
                // deck lies along the belt under the jelly (real: 78 px long at the jelly's feet)
                var b = MakeSprite(tutYellow.transform, sk, new Vector3(0, -0.26f / tutYellow.transform.localScale.y, 0), 1f, 206);
                b.transform.localRotation = Quaternion.Euler(0, 0, 90f);
                b.transform.localScale = Vector3.one * ((78 * k) / Mathf.Max(sk.bounds.size.x, sk.bounds.size.y) / tutYellow.transform.localScale.x);
                b.gameObject.name = "deck"; b.gameObject.SetActive(false);
            }
            var fs = S("Art/UI/Pre_Firework");
            tutFw = MakeSprite(tutScene, fs, Vector3.zero, (60 * k) / fs.bounds.size.x, 208);
            tutBoom = MakeSprite(tutScene, circleSprite, Vector3.zero, 1f, 209, new Color(1f, 0.6f, 0.15f, 0f));
            var hand = S("Art/Popup/hand_normal");
            tutHand = MakeSprite(tutScene, hand, Vector3.zero, (88 * k) / hand.bounds.size.x, 210);
            var brown = new Color(112 / 255f, 22 / 255f, 0f).linear;
            var l1 = MakeLabel(cr, "Tap it to launch and blast cubes", 0.059f, brown, 205, Vector3.zero); l1.main.transform.parent.localPosition = L(450, 918);
            var l2 = MakeLabel(cr, "from the board!", 0.059f, brown, 205, Vector3.zero); l2.main.transform.parent.localPosition = L(450, 966);
            // framed Continue (built at the card origin, then moved)
            int before = cr.childCount;
            MakeRoundRect(cr, Vector3.zero, 350 * k, 150 * k, 0.32f, new Color(190 / 255f, 136 / 255f, 87 / 255f), 203);
            var bs = MakeSliced(cr, S("Art/Popup/Popup_Tall_PlayOn_Button_GreenRevamp"), Vector3.zero, 338 * k, 138 * k, 204);
            var ct = MakeOutlinedLabel(cr, "Continue", 0.08f, 206, Vector3.zero, Color.white, 0.3f);
            for (int i = before; i < cr.childCount; i++) cr.GetChild(i).localPosition = L(450, 1112) + (i == cr.childCount - 1 ? new Vector3(0, 0.03f, 0) : Vector3.zero);
            popupButtons.Add(new Btn { sr = bs, go = bs.gameObject, act = () => { PlayerPrefs.SetInt("tut_fw", 1); tutOpen = false; ClearPopup(); } });
            popupOpenT = -10f;
            tutT = Now;
            tutOpen = true;
            UpdateTutorialCard();
        }

        void UpdateTutorialCard()
        {
            if (!tutOpen || tutCard == null) { tutOpen = false; return; }
            float k = 0.010375f;
            float t = Now - tutT;
            // pop-in measured at 30 fps: backdrop fades 0-0.3 s; card 0.1 -> 1.08 by 0.27 s, back to 1 by 0.37 s
            tutDim.color = new Color(0f, 0f, 0f, 0.975f * Mathf.Clamp01(t / 0.3f));        // real 15,12,13
            float s = t < 0.27f ? Mathf.Lerp(0.1f, 1.08f, Mathf.SmoothStep(0f, 1f, t / 0.27f)) : t < 0.37f ? Mathf.Lerp(1.08f, 1f, (t - 0.27f) / 0.1f) : 1f;
            tutCard.localScale = new Vector3(s, s, 1f);
            Vector3 L(float px, float py) { return P9(px, py) - P9(450, 780); }
            // picture loop, 2.75 s (recorded): tap yellow -> it hops onto the belt and rides off; Firework steps up;
            // tap Firework -> it flies into the block and blasts a 3 x 2 hole; reset
            float tt = Mathf.Repeat(t, 2.75f);
            Vector3 slotTop = L(497, 712), slotBot = L(497, 790), beltIn = L(300, 603);
            var deck = tutYellow.transform.Find("deck");
            if (tt < 0.15f) { tutYellow.transform.localPosition = slotTop; if (deck) deck.gameObject.SetActive(false); }
            else if (tt < 0.35f)
            {
                float u = (tt - 0.15f) / 0.2f;
                tutYellow.transform.localPosition = Vector3.Lerp(slotTop, beltIn, u) + new Vector3(0, Mathf.Sin(u * Mathf.PI) * 0.45f, 0);
            }
            else
            {
                if (deck) deck.gameObject.SetActive(true);
                tutYellow.transform.localPosition = beltIn + new Vector3((tt - 0.35f) * 175f * k, 0, 0);
            }
            tutYellow.enabled = tutYellow.transform.localPosition.x < L(640, 0).x;
            if (deck) deck.GetComponent<SpriteRenderer>().enabled = tutYellow.enabled;
            Vector3 hit = L(457, 492);
            if (tt < 0.35f) { tutFw.transform.localPosition = slotBot; tutFw.enabled = true; }
            else if (tt < 0.55f) tutFw.transform.localPosition = Vector3.Lerp(slotBot, slotTop, (tt - 0.35f) / 0.2f);
            else if (tt < 0.95f) tutFw.transform.localPosition = slotTop;
            else if (tt < 1.25f) tutFw.transform.localPosition = Vector3.Lerp(slotTop, hit, Mathf.Pow((tt - 0.95f) / 0.3f, 1.6f));
            else tutFw.enabled = false;
            bool holeOpen = tt >= 1.25f && tt < 2.6f;
            foreach (var g in tutHole) g.SetActive(!holeOpen);
            float bt = (tt - 1.25f) / 0.3f;
            tutBoom.transform.localPosition = hit;
            tutBoom.transform.localScale = Vector3.one * ((40f + 90f * Mathf.Clamp01(bt)) * k / circleSprite.bounds.size.x);
            tutBoom.color = new Color(1f, 0.6f, 0.15f, bt >= 0f && bt < 1f ? 0.9f * (1f - bt) : 0f);
            // hand rests just right of the slot and dips on each tap (0.05 s and 0.9 s)
            float press = Mathf.Max(Mathf.Clamp01(1f - Mathf.Abs(tt - 0.08f) / 0.08f), Mathf.Clamp01(1f - Mathf.Abs(tt - 0.9f) / 0.08f));
            tutHand.transform.localPosition = L(540, 735) + new Vector3(-0.05f * press, -0.05f * press, 0);
            tutHand.sprite = S(press > 0.4f ? "Art/Popup/hand_press" : "Art/Popup/hand_normal");
            tutHand.transform.localScale = new Vector3(-1f, 1f, 1f) * ((88 * k) / tutHand.sprite.bounds.size.x) * (1f - 0.1f * press);   // glove points up-left
        }

        void PlaceInHolder(Jelly j)
        {
            for (int i = 0; i < holderCap; i++)
            {
                if (holder[i] != null) continue;
                holder[i] = j;
                j.state = JState.Holder;
                j.slot = i;
                j.home = HolderPos(i);
                j.t.position = j.home;
                if (!j.firework) j.t.localScale = Vector3.one * JellyHolderScale;
                return;
            }
        }

        // Firework (rocket_use.mp4 + PixelFightFireworkAnimationsConfiguration): from the front of its column it lifts out
        // (queue unlock 0.1 s), then flies an arc (launch 0.433 s, peak 1.1 u) to the board with a sparkling trail and bursts,
        // clearing a 3x3 block of any colour. Target: the first cube the belt reaches from the gate (the recording hit the
        // board's left edge where the belt starts). The column closes up and ice counts down as for any jelly leaving.
        const int FireworkArea = 3;
        class FireworkFx { public Jelly j; public Vector3 from, to; public float t0; public int x0, y0; public List<Transform> trail = new List<Transform>(); }
        readonly List<FireworkFx> fireworks = new List<FireworkFx>();

        void UseFirework(Jelly fw)
        {
            if (fw.state == JState.Queue && fw.row != 0) { Wiggle(fw); return; }
            int tx = -1, ty = -1;
            for (int i = 0; i < laneDist.Length && tx < 0; i++)
            {
                int lx = lapLanes[2 * i], ly = lapLanes[2 * i + 1];
                if (grid.FirstInLine(lx, ly, out int hx, out int hy) && grid.c[hy * level.w + hx] >= 0) { tx = hx; ty = hy; }
            }
            if (tx < 0) { Toast("Nothing to blast"); return; }
            int x0 = Mathf.Clamp(tx - 1, 0, Mathf.Max(0, level.w - FireworkArea)), y0 = Mathf.Clamp(ty - 1, 0, Mathf.Max(0, level.h - FireworkArea));
            if (fw.state == JState.Queue) { columns[fw.col].Remove(fw); LayoutColumn(fw.col, false); MeltIce(1); }
            else for (int i = 0; i < holder.Length; i++) if (holder[i] == fw) holder[i] = null;
            fw.state = JState.Flying; fw.flyDur = 1e9f; fw.onArrive = null; fw.prop = true;   // moved by UpdateFireworks only
            fireworks.Add(new FireworkFx { j = fw, from = fw.t.position, to = CellPos(x0 + 1, y0 + 1), t0 = Now, x0 = x0, y0 = y0 });
            Play("ClawIn");
        }

        void UpdateFireworks()
        {
            for (int i = fireworks.Count - 1; i >= 0; i--)
            {
                var f = fireworks[i]; var j = f.j;
                float t = Now - f.t0;
                if (j.t == null) { fireworks.RemoveAt(i); continue; }
                const float Unlock = 0.1f, Launch = 0.433f;
                if (t < Unlock) { j.t.position = f.from + new Vector3(0f, 0.35f * (t / Unlock), 0f); continue; }
                float k = Mathf.Clamp01((t - Unlock) / Launch);
                Vector3 a = f.from + new Vector3(0f, 0.35f, 0f);
                Vector3 p = Vector3.Lerp(a, f.to, k) + new Vector3(0f, 1.1f * 4f * k * (1f - k), 0f);
                Vector3 prev = j.t.position;
                j.t.position = p;
                var d = p - prev; if (d.sqrMagnitude > 1e-6f) j.t.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f);
                if (Time.frameCount % 2 == 0)
                {
                    var sp = MakeSprite(fxRoot, circleSprite, p - d.normalized * 0.15f, 1f, 44, new Color(1f, 0.85f, 0.3f, 0.9f));
                    sp.transform.localScale = Vector3.one * (0.14f / circleSprite.bounds.size.x);
                    Shrink(sp.transform, 0.35f);
                }
                if (k < 1f) continue;
                // burst: 3x3 any colour (walls still protect what is under them)
                int kk = 0;
                for (int y = f.y0; y < f.y0 + FireworkArea && y < level.h; y++)
                    for (int x = f.x0; x < f.x0 + FireworkArea && x < level.w; x++)
                    {
                        int ci = y * level.w + x;
                        if (grid.c[ci] < 0 || grid.Covered(x, y)) continue;
                        grid.DestroyCell(ci);
                        if (grid.blockId[ci] >= 0) continue;          // a cube block takes the hit as a whole (UpdateBlocks)
                        var cell = cellObjs[ci]; cellObjs[ci] = null;
                        if (cell != null) { ExposeAbove(cell); Shrink(cell.transform, 0.18f + 0.02f * (kk++ % 9)); }
                    }
                var boom = MakeSprite(fxRoot, circleSprite, f.to, 1f, 45, new Color(1f, 0.7f, 0.25f, 0.85f));
                boom.transform.localScale = Vector3.one * (cellSize * 3.4f / circleSprite.bounds.size.x);
                Shrink(boom.transform, 0.25f);
                shakeUntil = Now + 0.2f; shakeMag = 0.06f;
                fireworks.RemoveAt(i);
                j.state = JState.Gone; jellies.Remove(j); Kill(j.t.gameObject);   // it is spent in the burst (no destroy animation)
            }
        }

        // ---- meta: Bubble Streak (from level 27) and Level Chest (design choices built on the original's skeleton) ----------
        public const int StreakUnlock = 27;      // [V] level card says "Bubble Streak unlocks at level 27"
        public const int ChestEvery = 5;         // [I] the original has GetCurrentProgressRatio(); the ratio is unknown

        public int Streak { get { return PlayerPrefs.GetInt("streak", 0); } }
        public int ChestProgress { get { return PlayerPrefs.GetInt("chest", 0); } }

        class WinReward { public int coins, streakBonus, streak; public bool chest; }

        /// <summary>Updates streak / chest state for a won level and returns what to show.</summary>
        WinReward ApplyWinMeta(int level)
        {
            var r = new WinReward { coins = 30 };
            if (level >= StreakUnlock)
            {
                int st = Streak + 1;
                PlayerPrefs.SetInt("streak", st);
                r.streak = st;
                r.streakBonus = Mathf.Min(st, 5) * 10;
                r.coins += r.streakBonus;
                Play("StreakBurst", 0.6f);
            }
            int ch = ChestProgress + 1;
            if (ch >= ChestEvery)
            {
                ch = 0;
                r.chest = true;
                r.coins += 100;
                for (int i = 0; i < 4; i++) if (i != 2 || true) stock[i] += 1;   // one of every booster
                Play("Chest", 0.7f);
            }
            PlayerPrefs.SetInt("chest", ch);
            return r;
        }

        /// <summary>Losing a life (failed or quit level) also breaks the win streak.</summary>
        void LoseLife()
        {
            Lives.Lose();
            if (Streak > 0) { PlayerPrefs.SetInt("streak", 0); Play("StreakReset", 0.6f); }
        }

        string WinSummary(WinReward r)
        {
            string t = "Level " + levelNum + " cleared!";
            if (r.streak > 0) t += "   Streak x" + r.streak + " (+" + r.streakBonus + ")";
            if (r.chest) t += "   CHEST OPENED! +100 and a booster of each";
            else t += "   Chest " + ChestProgress + "/" + ChestEvery;
            return t;
        }


        public static bool ForceFtue;
        bool FtueOn { get { return ForceFtue || !Application.isBatchMode; } }
        Transform ftueRoot;
        Jelly ftueTarget;
        float ftueT;

        static readonly int[] FeatureLevel = { 6, 24, 109, 14, 64, 626, 84, 134, 159, 189, 221, 240, 252, 289, 347, 380, 462, 517 };   // real game AdminConfig levelCompleteFeatureUnlock
        static readonly string[] FeatureKey = { "pairs", "hidden", "walls", "ice", "cones", "crate", "pencil", "mystery", "cubeblock", "hedge", "hydrant", "wires", "lockedjellies", "cupcake", "yinyang", "nesting", "accordion", "weight" };
        static readonly string[] FeatureTitle = { "Jelly Buddies", "Mystery Jelly", "Brick Wall", "Ice", "Locked Column", "Crate", "Pencil", "Mystery Cubes", "Cube Block", "Hedge", "Color Hydrant", "Wires and Cutter", "Locked Jellies", "Cupcake Box", "Yin and Yang", "Nesting Doll", "Accordion", "Weight" };
        static readonly string[] FeatureText = { "These Jellies always move together!", "Its colour is revealed at the front!", "Any colour can break bricks!", "It melts as Jellies leave the queue!", "Clear cubes to unlock this column!", "Clear jellies that match the Crate's color to break it!", "Hit the Pencil with a matching color to shorten it!", "Clear the way to the Mystery Cubes to reveal their colors!", "More hits needed to bust it!", "Get the lawnmower to the front of the queue to trim the Hedge!", "Hit it with a matching Jelly to wind up the hose and clear the path!", "Bring the Cutter to the top of the queue to remove the Wires!", "Tap available jellies to release them and unlock new ones!", "Remove the Cupcake Box by clearing jellies that match the cupcake colors!", "Match Yin and Yang to remove them!", "The Nesting Doll has multiple color layers, clear all of them!", "Hit the Accordion with a matching color to shorten it!", "Move matching color Jellies to the conveyor to clear the Weight!" };
        static readonly string[] FeatureIcon = { "Unlock_icon_Connected", "Unlock_icon_Hidden", "Unlock_icon_Brick_Wall", "Unlock_icon_Ice", "Unlock_icon_Locked", "Unlock_icon_Crate", "Unlock_icon_Pencil", "Unlock_icon_Mystery", "Unlock_icon_CubeBlock", "Unlock_icon_Hedge", "Unlock_icon_Hydrant", "Unlock_icon_Wires", "Unlock_icon_LockedJellies", "Unlock_icon_Cupcake", "Unlock_icon_YinYang", "Unlock_icon_Nesting", "Unlock_icon_Accordion", "Unlock_icon_Weight" };

        void StartFtue()
        {
            if (!FtueOn || gstate != GState.Playing) return;
            for (int i = 0; i < FeatureLevel.Length; i++)
            {
                bool due = FeatureKey[i] == "crate" ? levelNum >= FeatureLevel[i] && CrateCount > 0
                    : FeatureKey[i] == "pencil" ? levelNum >= FeatureLevel[i] && PencilCount > 0
                    : FeatureKey[i] == "mystery" ? levelNum >= FeatureLevel[i] && MysteryHidden > 0
                    : FeatureKey[i] == "cubeblock" ? levelNum >= FeatureLevel[i] && BlockCount > 0
                    : FeatureKey[i] == "hedge" ? levelNum >= FeatureLevel[i] && HedgeCount > 0
                    : FeatureKey[i] == "hydrant" ? levelNum >= FeatureLevel[i] && HydrantCount > 0
                    : FeatureKey[i] == "wires" ? levelNum >= FeatureLevel[i] && WiresCount > 0
                    : FeatureKey[i] == "lockedjellies" ? levelNum >= FeatureLevel[i] && FlipCount > 0
                    : FeatureKey[i] == "cupcake" ? levelNum >= FeatureLevel[i] && CupcakeBoxCount > 0
                    : FeatureKey[i] == "yinyang" ? levelNum >= FeatureLevel[i] && HalfCount > 0
                    : FeatureKey[i] == "nesting" ? levelNum >= FeatureLevel[i] && NestingCount > 0
                    : FeatureKey[i] == "accordion" ? levelNum >= FeatureLevel[i] && AccordionCount > 0
                    : FeatureKey[i] == "weight" ? levelNum >= FeatureLevel[i] && WeightCount > 0
                    : levelNum == FeatureLevel[i];   // crate / pencil: the first level that has one
                if (!due || PlayerPrefs.GetInt("ftue_" + FeatureKey[i], 0) == 1) continue;
                PlayerPrefs.SetInt("ftue_" + FeatureKey[i], 1);
                ShowFeatureUnlock(i);
                return;
            }
            if (levelNum == 1 && PlayerPrefs.GetInt("ftue_first", 0) == 0 && columns != null && columns.Length > 0 && columns[0].Count > 0)
            {
                // the original JB_Tutorial_Main_Flow_Phase_1: tooltip window 01 ("Pick a Jelly...", TooltipFrame with the jelly
                // avatar) opening with CTRL_BoosterTutorialFrame Open -> Idle, and the V2 hand (In -> Idle) on the jelly
                ftueTarget = columns[0][0];
                ftueRoot = InstantiateUi("UI/Ftue1", uiRoot, 85).transform;
                foreach (var t in ftueRoot.GetComponentsInChildren<Transform>(true))
                    if (t.name == "RaycastBlocker" || t.name == "Background_001" || t.name == "Background _002" || t.name == "Tutorial_Test_Window_02" ||
                        t.name == "Tutorial_Test_Window_03" || t.name == "ArrowHolder" || t.name == "TapToContinue_Text" || (t.name == "Image" && t.parent != null && t.parent.name == "TutorialCanvas"))
                        t.gameObject.SetActive(false);
                DriveAnimators(ftueRoot);
                var win = FindDeep(ftueRoot, "Tutorial_Text_Window_01"); win.gameObject.SetActive(true);
                var wa = win.GetComponent<Animator>(); PlayAnim(wa, "Open", 1f); Schedule(0.6f, () => { if (wa != null) PlayAnim(wa, "Idle", 0f); });
                var hh = FindDeep(ftueRoot, "HandHolder"); hh.gameObject.SetActive(true);
                var ha = hh.GetComponent<Animator>(); PlayAnim(ha, "FTUE_Hand_V2_In", 1f); Schedule(0.5f, () => { if (ha != null) PlayAnim(ha, "FTUE_Hand_V2_Idle", 0f); });
                ftueT = Now;
                UpdateFtue();
            }
        }

        void UpdateFtue()
        {
            if (ftueRoot == null) return;
            if (ftueTarget == null || ftueTarget.state != JState.Queue || CurrentScreen != GameScreen.Game)
            {
                PlayerPrefs.SetInt("ftue_first", 1);
                Kill(ftueRoot.gameObject); ftueRoot = null; ftueTarget = null; return;
            }
            var hp = FindDeep(ftueRoot, "HandParent");
            if (hp != null) hp.position = ftueTarget.home + new Vector3(0.35f, -0.45f, 0f);   // fingertip on the jelly (the clip moves the hand)
        }

        // the original blocker intro popups (TechArt-Static/_PF_Project/UI/Game_Blockers_Popups_FTUE, BlockerTutorial_*):
        // ribbon title, animated demo, description, framed Continue
        static readonly string[] FeatureTut = { "UI/Tut_Connected", "UI/Tut_Hidden", "UI/Tut_BrickWall", "UI/Tut_Ice", "UI/Tut_Locked", "UI/Tut_Crate", "UI/Tut_Pencil", "UI/Tut_Mystery", "UI/Tut_CubeBlock", "UI/Tut_Hedge", "UI/Tut_Hydrant", "UI/Tut_Wires", "UI/Tut_LockedJellies", "UI/Tut_Cupcake", "UI/Tut_YinYang", "UI/Tut_Nesting", "UI/Tut_Accordion", "UI/Tut_Weight" };
        void ShowFeatureUnlock(int i)
        {
            ClearPopup();
            var root = ShowOriginalPopup(FeatureTut[i]).transform;
            var cg = root.GetComponent<CanvasGroup>(); if (cg != null) cg.alpha = 1f;   // its Scenario_Show (stripped) faded it in
            DimBackdrop(root);
            UiButtonT(FindDeep(root, "ContinueButton"), ClearPopup);
            PlayAnim(root.GetComponent<Animator>(), "Popup_In", 0.84f);   // original Popup_In_VisualFrame: 0.83 s bounce, Continue pops in last
            Play("JourneyItem");
        }

        void Win()
        {
            gstate = GState.Won;
            Play("Win");
            scen.Play("Level_Win", this, Now);
            Schedule(0.45f, ShowCelebration);
            Schedule(1.9f, (levelNum == LevelParams.MaxLevel && PlayerPrefs.GetInt("allclear", 0) == 0) ? (Action)ShowAllClear : ShowWin);
        }

        // win celebration (seen in the real game): screen goes dark, a big golden word, the jelly pops up riding its skateboard
        Transform celebRoot, celebJelly, celebWord, celebGlow;
        float celebT = -10f;
        SpinePlayer celebSpine; SpriteRenderer celebGlowSr; bool celebBurst, celebConfetti;

        // ---- win confetti and sparkles (level 20 video): as the jelly lands, warm sparkles burst out around it; then
        // multicoloured confetti strips rain over the whole screen, tumbling, and keep falling over the win screen.
        // They live under fxRoot, drawn above the win canvas, so the win screen replacing the celebration keeps them.
        class Bit { public Transform t; public SpriteRenderer sr; public Vector3 v; public float spin, life, t0, size, flutter; public bool confetti; }
        readonly List<Bit> bits = new List<Bit>();
        static readonly Color[] ConfettiCols = { new Color(1f, 0.25f, 0.5f), new Color(0.3f, 0.85f, 1f), new Color(1f, 0.85f, 0.2f), new Color(0.45f, 1f, 0.35f), new Color(0.75f, 0.4f, 1f), new Color(1f, 0.55f, 0.15f) };

        void SpawnWinSparkles(Vector3 c)
        {
            for (int i = 0; i < 36; i++)
            {
                float a = UnityEngine.Random.value * Mathf.PI * 2f, sp = UnityEngine.Random.Range(3f, 6.5f);
                var col = UnityEngine.Random.value < 0.6f ? new Color(1f, 0.75f, 0.3f) : new Color(1f, 0.97f, 0.85f);
                var sr = MakeSprite(fxRoot, softGlow != null ? softGlow : SoftGlowSprite(), c, 1f, 212, col);   // behind the jelly (213), in front of the glow (211)
                float size = UnityEngine.Random.Range(0.3f, 0.6f);
                bits.Add(new Bit { t = sr.transform, sr = sr, v = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * sp, life = UnityEngine.Random.Range(0.5f, 0.9f), t0 = Now, size = size });
            }
        }

        void SpawnConfetti()
        {
            float halfW = cam.orthographicSize * cam.aspect, top = cam.orthographicSize;
            for (int i = 0; i < 70; i++)
            {
                var sr = MakeSprite(fxRoot, whiteSprite, new Vector3(UnityEngine.Random.Range(-halfW, halfW), top + UnityEngine.Random.Range(-1.5f, 2.5f), 0f), 1f, 1105, ConfettiCols[i % ConfettiCols.Length]);
                bits.Add(new Bit { t = sr.transform, sr = sr, v = new Vector3(UnityEngine.Random.Range(-0.6f, 0.6f), -UnityEngine.Random.Range(2.2f, 4.2f), 0f), spin = UnityEngine.Random.Range(-500f, 500f), life = UnityEngine.Random.Range(2.6f, 3.6f), t0 = Now + UnityEngine.Random.Range(0f, 0.6f), size = UnityEngine.Random.Range(0.08f, 0.13f), flutter = UnityEngine.Random.value * 6f, confetti = true });
            }
        }

        void UpdateBits(float dt)
        {
            for (int i = bits.Count - 1; i >= 0; i--)
            {
                var b = bits[i];
                if (b.t == null) { bits.RemoveAt(i); continue; }
                float age = Now - b.t0;
                if (age < 0f) { b.sr.enabled = false; continue; }
                b.sr.enabled = true;
                if (age > b.life) { Kill(b.t.gameObject); bits.RemoveAt(i); continue; }
                float k = age / b.life;
                if (b.confetti)
                {
                    b.t.position += (b.v + new Vector3(Mathf.Sin(age * 4f + b.flutter) * 0.8f, 0f, 0f)) * dt;
                    b.t.rotation = Quaternion.Euler(0f, 0f, b.spin * age);
                    b.t.localScale = new Vector3(b.size * Mathf.Abs(Mathf.Cos(age * 5f + b.flutter)) + 0.02f, b.size * 2.2f, 1f);   // tumbling strip
                    var c = b.sr.color; c.a = k > 0.85f ? (1f - k) / 0.15f : 1f; b.sr.color = c;
                }
                else
                {
                    b.v *= Mathf.Exp(-3f * dt);
                    b.t.position += b.v * dt;
                    float s = b.size * (k < 0.2f ? k / 0.2f : 1f - (k - 0.2f) / 0.8f);
                    b.t.localScale = Vector3.one * (s / b.sr.sprite.bounds.size.x) * 2f;
                    var c = b.sr.color; c.a = 1f - k * k; b.sr.color = c;
                }
            }
        }
        static Sprite softGlow;
        static Sprite SoftGlowSprite()
        {
            if (softGlow != null) return softGlow;
            const int N = 128; var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(N / 2f, N / 2f)) / (N / 2f);
                    float a = Mathf.Clamp01(1f - d); a = a * a * (3f - 2f * a);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            t.Apply();
            return softGlow = Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
        }
        static readonly string[] CelebWords = { "SUPERB!", "AMAZING!", "WONDERFUL!", "FANTASTIC!", "AWESOME!" };
        void ShowCelebration()
        {
            ClearPopup();
            celebRoot = new GameObject("Celebration").transform;
            celebRoot.SetParent(popupRoot, false);
            var d = MakeSprite(celebRoot, whiteSprite, Vector3.zero, 1f, 210, new Color(0, 0, 0, 0.995f));   // real 4,3,6
            d.transform.localScale = new Vector3(60f, 60f, 1f);
            // real (level 20 video): a big soft radial glow behind the jelly, magenta as it lands, then blue
            var glow = MakeSprite(celebRoot, SoftGlowSprite(), new Vector3(0, 0.3f, 0), 1f, 211, new Color(0f, 0f, 0f, 0f));
            glow.transform.localScale = Vector3.one * (9f / glow.sprite.bounds.size.x);
            celebGlow = glow.transform; celebGlowSr = glow;
            celebJelly = new GameObject("jelly").transform;
            celebJelly.SetParent(celebRoot, false);
            // the original's Spine jelly (Jelly_Win_Animation): jumps in from the bottom-left on its skateboard, hovers, then
            // flies at the camera and off to the bottom-right (1.27 s); starts ~0.1 s after the title (video, level 20)
            celebSpine = SpinePlayer.Create(celebJelly, "Jelly_Win_Animation", 213, spriteMat);
            if (celebSpine == null)
            {
                var deck = S("Art/Popup/Win_Deck");
                if (deck != null) { var ds = MakeSprite(celebJelly, deck, new Vector3(0.1f, -1.25f, 0), 1f, 212); ds.transform.localScale = Vector3.one * (2.6f / deck.bounds.size.y); ds.transform.localRotation = Quaternion.Euler(0, 0, 84f); }
                var js = S("Art/Popup/Win_Jelly");
                if (js != null) { var jr = MakeSprite(celebJelly, js, Vector3.zero, 1f, 213); jr.transform.localScale = Vector3.one * (2.7f / js.bounds.size.x); }
            }
            // real "SUPERB!": gold (255,248,113 top to 244,201,57) with an orange-brown outline, 322 px wide at y 145
            celebWord = MakeOutlinedLabel(celebRoot, CelebWords[UnityEngine.Random.Range(0, CelebWords.Length)], 0.128f, 214, new Vector3(0, 3.4f, 0), new Color(1f, 0.89f, 0.33f).linear, 0.3f).main.transform.parent;
            celebT = Now; celebBurst = false; celebConfetti = false;
            Confetti();
            Haptics.Play(HapticType.Hard, Now);
        }

        void UpdateCelebration()
        {
            if (celebRoot == null) return;
            float t = Now - celebT;
            float pop = Mathf.Clamp01(t / 0.35f);
            float e = 1f + 2.4f * Mathf.Pow(pop - 1f, 3) + 1.4f * Mathf.Pow(pop - 1f, 2);
            celebWord.localScale = Vector3.one * Mathf.LerpUnclamped(0.2f, 1f, e);
            if (celebSpine != null)
            {
                celebJelly.localPosition = new Vector3(0f, -1.7f, 0f);
                celebJelly.localRotation = Quaternion.identity;
                float st = Mathf.Max(0f, t - 0.1f);
                celebSpine.SetTime(st);
                if (!celebBurst && st >= 0.3f) { celebBurst = true; SpawnWinSparkles(celebJelly.position + new Vector3(0f, 1.6f, 0f)); }
                if (!celebConfetti && st >= 0.45f) { celebConfetti = true; SpawnConfetti(); }
                if (celebGlowSr != null)
                {
                    // fades in as the jelly lands (0.2-0.35 s), magenta -> blue by 0.6 s, stays after the jelly leaves
                    float a = Mathf.Clamp01((st - 0.2f) / 0.15f);
                    var c = Color.Lerp(new Color(0.85f, 0.25f, 0.85f), new Color(0.15f, 0.42f, 1f), Mathf.Clamp01((st - 0.35f) / 0.3f));
                    c.a = 0.85f * a; celebGlowSr.color = c;
                    celebGlow.localScale = Vector3.one * (9f / celebGlowSr.sprite.bounds.size.x) * (0.85f + 0.15f * a);
                }
                return;
            }
            celebJelly.localPosition = new Vector3(0, -3.5f + 4.0f * Mathf.LerpUnclamped(0f, 1f, Mathf.Clamp01(t / 0.45f) < 1f ? 1f + 2.4f * Mathf.Pow(Mathf.Clamp01(t / 0.45f) - 1f, 3) + 1.4f * Mathf.Pow(Mathf.Clamp01(t / 0.45f) - 1f, 2) : 1f) + Mathf.Sin(t * 3.2f) * 0.12f, 0);
            celebJelly.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * 2.4f) * 6f);
        }

        // Real win screen (video): the celebration stays; a progress bar to the next unlock slides in (booster icon at each
        // end, "n/m"), then a green "Claim (coin) 30" button. No separate popup panel.
        static readonly int[] UnlockAt = { 5, 7, 9, 11, 13, 17, 20, 23, 27 };
        // Real win screen (BlueStacks, 900 x 1600): gold "SUPERB!" at y 145, the Jelly Busters logo (428 x 212 at y 328),
        // an "Up Next" panel (664 x 205 at y 1133) with a progress bar to the next unlock and its icon, then two buttons:
        // green "Claim (coin) 30" at (272, 1365) and blue "Claim x2 (coin) 60" at (627, 1365), each 318 x 160.
        static readonly string[] UnlockIcon = { "Art/UI/Booster_Icon_Propeller", "Art/UI/Booster_Icon_Claw", "Art/UI/Booster_Icon_Claw", "Art/UI/Booster_Icon_Merger", "Art/UI/Booster_Icon_Add_Slot", "Art/Popup/Prebooster_Firework", "Art/Popup/Prebooster_Joker", "Art/Popup/Prebooster_ExtraSkateboard", "Art/Popup/Streak_Bubble_Locked" };
        // Win screen: the original WinScreenHole prefab. This build shows the title word, the letter-by-letter Jelly Busters
        // logo with its glow, the "Up Next" unlock bar and Claim / Claim x2 (rewarded-ad buttons). Stars, timer, social
        // proof and the single Home button stay off, as on BlueStacks.
        const string WinBase = "PopupHolder/";
        void ShowWin()
        {
            var r = ApplyWinMeta(levelNum);
            ClearPopup();
            uiRoot.gameObject.SetActive(false);      // real win screen: no HUD
            var go = ShowOriginalPopup("UI/WinScreenHole");
            var root = go.transform;
            Action<string, bool> on = (path, v) => { var t = root.Find(path); if (t != null) t.gameObject.SetActive(v); else Debug.LogWarning("win: missing " + path); };
            on(WinBase + "Top_Section/Stars", false);
            on(WinBase + "JellyLogo/Social_Proof_Text", false);
            on(WinBase + "Bottom_Section/HomeButtonEntrance", false);
            on(WinBase + "Bottom_Section/ProgressBar", true);
            // this build has no bottom ad banner: the original then uses its "Without Bottom Banner" layout, 270 lower
            var bsec = root.Find(WinBase + "Bottom_Section") as RectTransform;
            if (bsec != null) bsec.anchoredPosition += new Vector2(0f, -270f);
            SetText(root, WinBase + "Top_Section/Header/TextHolder/HeaderText", CelebWords[UnityEngine.Random.Range(0, CelebWords.Length)]);
            var title = root.Find(WinBase + "Top_Section/Header/TextHolder/HeaderText");
            if (title != null && title.GetComponent<TmpWarp>() == null) title.gameObject.AddComponent<TmpWarp>().Warp();   // original arched title
            // unlock progress
            int prev = 1, next = UnlockAt[UnlockAt.Length - 1], ni = UnlockAt.Length - 1;
            for (int i = 0; i < UnlockAt.Length; i++) { if (UnlockAt[i] > levelNum) { next = UnlockAt[i]; ni = i; break; } prev = UnlockAt[i]; }
            int span = Mathf.Max(1, next - prev), done = Mathf.Clamp(levelNum + 1 - prev, 0, span);
            string pb = WinBase + "Bottom_Section/ProgressBar/";
            SetText(root, pb + "UnlockText", "Up Next");
            string bar = pb + "WinScreenProgressBar/ArtHolder/";
            SetText(root, bar + "BarHolder/BarNumberText", done + "/" + span);
            var fill = root.Find(bar + "BarHolder/BarFill/FillImage") as RectTransform;
            if (fill != null) { fill.anchorMax = new Vector2((float)done / span, 1f); fill.offsetMax = Vector2.zero; }
            on(bar + "PrevFeatureIcon", false);
            var iconHolder = root.Find(bar + "CurrentFeatureIcon/IconBG/IconHolder");
            var ic = S(UnlockIcon[ni]);
            if (iconHolder != null && ic != null)
            {
                var ig = new GameObject("UnlockIcon", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                ig.transform.SetParent(iconHolder, false);
                var im = ig.GetComponent<UnityEngine.UI.Image>(); im.sprite = ic; im.preserveAspect = true; im.raycastTarget = false;
                ((RectTransform)ig.transform).sizeDelta = new Vector2(170, 170);
            }
            Action claim = () =>
            {
                coins += r.coins;
                PlayerPrefs.SetInt("coins", coins);
                Play("Coin");
                if (levelNum >= PreUnlock[0] && levelNum % 3 == 0) SetPreStock(levelNum / 3 % 3, PreStock(levelNum / 3 % 3) + 1);
                GoToLevel(levelNum + 1);
            };
            Action claim2 = () => { coins += r.coins; claim(); };      // clone: double without an ad
            string ads = WinBase + "Bottom_Section/AdsWinPopupHolder/";
            SetText(root, ads + "HomeButtonEntrance/HomeButton/Green_BTN_Ads_CoinAmount", "<sprite=0>" + r.coins);
            SetText(root, ads + "Watch_Ad_ButtonEntrance/Watch_Ad_Button/CoinHolder/Ads_BTN_CoinAmountCoinAmount", "<sprite=0>" + r.coins * 2);
            UiButton(root, ads + "HomeButtonEntrance/HomeButton", claim);
            UiButton(root, ads + "Watch_Ad_ButtonEntrance/Watch_Ad_Button", claim2);
            // the original screen script plays these entrances; run each to its end (batch runs have no Unity time)
            PlayAnim(root.GetComponent<Animator>(), "Popup_In", 0.3f);
            PlayAnim(root.Find(WinBase + "JellyLogo")?.GetComponent<Animator>(), "AppearJelly", 1.05f);
            PlayAnim(root.Find(ads.TrimEnd('/'))?.GetComponent<Animator>(), "Win_Screen_Rewarded_ads_Appear", 0.45f);
            Canvas.ForceUpdateCanvases();
            uiMainButton = (RectTransform)root.Find(ads + "HomeButtonEntrance/HomeButton");
            Confetti();
            Play("BarAppear");
        }

        void WinButton(Vector3 pos, string art, string text, int amount, Action act, bool video)
        {
            float k = 0.010375f;
            MakeRoundRect(popupRoot, pos, 328 * k, 168 * k, 0.36f, new Color(0f, 0f, 0f, 0.9f), 220);     // real thin black outline
            var bs = MakeSliced(popupRoot, S(art), pos, 320 * k, 160 * k, 221);
            MakeOutlinedLabel(popupRoot, text, 0.068f, 223, pos + new Vector3(0, 0.34f, 0), Color.white, 0.3f);
            var coin = S("Art/UI/Coin_1");
            MakeSprite(popupRoot, coin, pos + new Vector3(-0.35f, -0.2f, 0), (50 * k) / coin.bounds.size.x, 223);
            MakeOutlinedLabel(popupRoot, amount.ToString(), 0.072f, 223, pos + new Vector3(0.22f, -0.18f, 0), Color.white, 0.3f);
            if (video)
            {
                var vi = S("Art/Popup/Rewarded_Ads_Revamp_Ad_Icon");
                if (vi != null) MakeSprite(popupRoot, vi, P9(490, 1305), (64 * k) / vi.bounds.size.x, 224);
            }
            popupButtons.Add(new Btn { sr = bs, go = bs.gameObject, act = act });
        }

        void ShowAllClear()
        {
            OpenPopup("ALL CLEAR!", "You finished all " + LevelParams.MaxLevel + " levels!\nThe game now continues endlessly.", null,
                new PopBtn
                {
                    text = "Claim 500",
                    act = () =>
                    {
                        coins += 500;
                        PlayerPrefs.SetInt("coins", coins);
                        PlayerPrefs.SetInt("allclear", 1);
                        Play("Coin");
                        LoadLevel(levelNum + 1);
                    }
                });
        }

        void Fail()
        {
            if (gstate != GState.Playing) return;
            gstate = GState.Failed;
            scen.Play("Level_Fail", this, Now);
            Schedule(0.5f, ShowFail);
        }

        // Fail flow observed in the original: "Out of Space!" -> (close) "Are You Sure? You will lose a life!" -> (close) level card.
        // real Out of Space (900 x 1600): blue card y 210-1060, inset 400-780 with the conveyor illustration (355 x 235 at
        // y 540) and the two-line message at y 717; green "Play On (coin) 800" 455 x 160 at y 890; "Hold to see the board" y 1522
        void ShowFail()
        {
            ShowAysPopup("Out of Space!", "UI/JBPlayOnImage_Revamp", false, ShowAreYouSure);
            outOfSpaceOpen = true;
        }
        bool outOfSpaceOpen;

        // Out of Space picture (original Icon_Play On_BG + Play On_Shooter sprites), animated like the recording
        // (fail_flow.mp4, 2.2 s loop): full holder with red-glowing slots and a cyan jelly on the belt; the red jelly in the
        // last slot hops up to the belt next to the cyan one; both shrink into the conveyor entrance; reset.
        // Picture x 272-627, y 423-660; slots at x 320/385/449/514/580, y 591; cyan rider at (405, 462).
        Transform oosScene;
        SpriteRenderer oosRed, oosCyan;
        readonly List<SpriteRenderer> oosGlow = new List<SpriteRenderer>();
        float oosT;

        void BuildOosScene()
        {
            float k = 0.010375f;
            oosScene = new GameObject("OosScene").transform;
            oosScene.SetParent(popupRoot, false);
            var bg = S("Art/Popup/PlayOn_BG");
            MakeSprite(oosScene, bg, P9(450, 541), (355 * k) / bg.bounds.size.x, 204);
            oosGlow.Clear();
            string[] cols = { "Red", "Blue", "Blue", "Orange", "Red" };
            float[] sx = { 320, 385, 449, 514, 580 };
            SpriteRenderer Jel(string c, float px, float py)
            {
                var sp = S("Art/Popup/PlayOn_" + c);
                return MakeSprite(oosScene, sp, P9(px, py), (50 * k) / sp.bounds.size.x, 207);
            }
            for (int i = 0; i < 5; i++)
            {
                var g = MakeSprite(oosScene, RoundSprite(), P9(sx[i], 591), 1f, 205, new Color(1f, 0.15f, 0.1f, 0.5f));
                g.drawMode = SpriteDrawMode.Sliced; float sc = 0.16f / 0.6f; g.size = new Vector2(62 * k / sc + 0.08f, 58 * k / sc + 0.08f); g.transform.localScale = new Vector3(sc, sc, 1f);
                oosGlow.Add(g);
                if (i < 4) Jel(cols[i], sx[i], 583);
            }
            oosRed = Jel("Red", 580, 583);
            oosCyan = Jel("Turquoise", 405, 456);
            var sk = S("Art/Popup/PlayOn_Skates");
            if (sk != null) { var b = MakeSprite(oosCyan.transform, sk, Vector3.zero, 1f, 206); b.transform.position = P9(405, 476); b.transform.localScale = Vector3.one * ((50 * k) / sk.bounds.size.x / oosCyan.transform.localScale.x); }
            oosT = Now;
        }

        void UpdateOosScene()
        {
            if (!outOfSpaceOpen || oosScene == null) return;
            float k = 0.010375f;
            float tt = Mathf.Repeat(Now - oosT, 2.2f);
            float s0 = (50 * k) / oosRed.sprite.bounds.size.x;
            Vector3 slot = P9(580, 583), up = P9(420, 505), rest = P9(340, 534), cyanBelt = P9(405, 456), cyanRest = P9(394, 532);
            bool full = tt < 0.45f;
            float pulse = 0.35f + 0.25f * Mathf.Sin((Now - oosT) * 9f);
            foreach (var g in oosGlow) g.color = new Color(1f, 0.15f, 0.1f, full ? pulse : 0f);
            if (tt < 0.45f) { oosRed.transform.position = slot; oosRed.transform.localScale = Vector3.one * s0; }
            else if (tt < 0.7f)
            {
                float u = (tt - 0.45f) / 0.25f;
                oosRed.transform.position = Vector3.Lerp(slot, up, u) + new Vector3(0, Mathf.Sin(u * Mathf.PI) * 0.35f, 0);
                oosRed.transform.localRotation = Quaternion.Euler(0, 0, 25f * Mathf.Sin(u * Mathf.PI));
            }
            else if (tt < 0.95f)
            {
                float u = (tt - 0.7f) / 0.25f;
                oosRed.transform.position = Vector3.Lerp(up, rest, u);
                oosRed.transform.localScale = Vector3.one * s0 * Mathf.Lerp(1f, 0.62f, u);
                oosRed.transform.localRotation = Quaternion.identity;
            }
            else { oosRed.transform.position = rest; oosRed.transform.localScale = Vector3.one * s0 * 0.62f; }
            if (tt < 0.7f) { oosCyan.transform.position = cyanBelt + new Vector3(-0.1f * tt, 0, 0); oosCyan.transform.localScale = Vector3.one * s0; }
            else if (tt < 0.95f)
            {
                float u = (tt - 0.7f) / 0.25f;
                oosCyan.transform.position = Vector3.Lerp(cyanBelt + new Vector3(-0.07f, 0, 0), cyanRest, u);
                oosCyan.transform.localScale = Vector3.one * s0 * Mathf.Lerp(1f, 0.7f, u);
            }
            else { oosCyan.transform.position = cyanRest; oosCyan.transform.localScale = Vector3.one * s0 * 0.7f; }
        }

        // Blue card measured on the real game (900 x 1600): body x 130-768, y 302-1242; beige inset x 180-720;
        // ribbon title at y 370; red X 86 px at (753, 420); green button 350 x 106 at y 1071.
        // Built from the original revamp art (areyousure/uirevamp): blue body GenericPopups_Base_NormalRevamp (9-slice),
        // beige inset PrelevelPopup_CentralBGRevamp, ribbon Header_Normal_GenericRevamp, Close_ButtonRevamp, tall green
        // Popup_Tall_PlayOn_Button_GreenRevamp. Sizes from the real 900 x 1600 screenshots.
        // top = top of the ribbon, bottom = bottom of the blue body (both measured on real 900 x 1600 captures):
        // body starts 95 px under the ribbon top, 672 px wide; ribbon 500 px wide centred 86 px down; title 66 px down;
        // red X 96 px at (753, top + 119). Inset is the beige box (centre x 450), measured per card.
        void BlueCard(float top, float bottom, float insetTop, float insetBottom, float insetW, string title, Action onClose, float dimA = -1f)
        {
            // real backdrops: in-level popups 1,2,15; level card after a fail pure black; card over the lobby lets it show through
            var d = MakeSprite(popupRoot, whiteSprite, Vector3.zero, 1f, 200, dimA < 0f ? new Color(0f, 0.008f, 0.06f, 0.995f) : dimA >= 1f ? Color.black : new Color(0f, 0.04f, 0.12f, dimA));
            d.transform.localScale = new Vector3(60f, 60f, 1f);
            float k = 0.010375f;
            float bTop = top + 95;
            MakeSliced(popupRoot, S("Art/Popup/GenericPopups_Base_NormalRevamp"), P9(450, (bTop + bottom) * 0.5f), 686 * k, (bottom - bTop + 53) * k, 201);
            MakeSliced(popupRoot, S("Art/Popup/PrelevelPopup_CentralBGRevamp"), P9(450, (insetTop + insetBottom) * 0.5f), insetW * k, (insetBottom - insetTop) * k, 202);
            var hs = S("Art/Popup/Header_Normal_GenericRevamp");
            MakeSprite(popupRoot, hs, P9(450, top + 86), (500 * k) / hs.bounds.size.x, 203);
            MakeOutlinedLabel(popupRoot, title, title.Length > 12 ? 0.098f : 0.107f, 205, P9(450, top + 66), Color.white, 0.32f);
            if (onClose != null) CloseButton(P9(753, top + 119), onClose, 96);
        }

        // real framed button (pause): tan ring 190,136,87 about 6 px wide around the green / red face
        void FramedButton(Vector3 pos, float w, float h, string text, Action act, bool red)
        {
            float k = 0.010375f;
            MakeRoundRect(popupRoot, pos, w, h, 30 * k, new Color(190 / 255f, 136 / 255f, 87 / 255f), 202);
            var bs = MakeSliced(popupRoot, S(red ? "Art/Popup/Red_Button" : "Art/Popup/Popup_Tall_PlayOn_Button_GreenRevamp"), pos, w - 12 * k, h - 12 * k, 203);
            MakeOutlinedLabel(popupRoot, text, 0.088f, 205, pos + new Vector3(0, 0.02f, 0), Color.white, 0.3f);
            popupButtons.Add(new Btn { sr = bs, act = act, go = bs.gameObject });
        }

        void BigButton(Vector3 pos, float w, float h, string text, Action act, bool red = false)
        {
            var spr = S(red ? "Art/Popup/Red_Button" : "Art/Popup/Popup_Tall_PlayOn_Button_GreenRevamp");
            var bs = MakeSliced(popupRoot, spr, pos, w, h, 203);
            MakeOutlinedLabel(popupRoot, text, 0.14f, 205, pos + new Vector3(0, 0.04f, 0), Color.white, 0.3f);
            popupButtons.Add(new Btn { sr = bs, act = act, go = bs.gameObject });
        }

        // real: on the fail path the button stays "Play On (coin) 800" and the X loses the life; from Pause it is "Quit"
        void ShowAreYouSure() { ShowAreYouSureFor(false); }

        void ShowAreYouSureFor(bool fromPause)
        {
            ShowAysPopup("Are You Sure?", "UI/LoseALifeImage", fromPause, fromPause ? (Action)ClearPopup : () => { LoseLife(); ShowLevelCard(); });
            areYouSureOpen = true;
        }

        // Out of Space / Are You Sure: the original AreYouSurePopup prefab (Resources/areyousure), with the original picture
        // prefab put in AreYouSureContentHolder (JBPlayOnImage_Revamp animates the conveyor; LoseALifeImage is the
        // broken heart). Button: green "Play On (coin) 800" (Offer_Text_BG (2)) on the fail path, red QuitButton from Pause.
        // The paid offer banner and coin counter stay off (real-money offers are not cloned).
        const string AysBase = "PopUp_Holder/Popup_Art/PopupElements/AYSWindowHolder/";
        RectTransform uiMainButton;
        void ShowAysPopup(string title, string content, bool quit, Action onClose, Action mainAct = null, string mainText = null)
        {
            ClearPopup();
            var go = ShowOriginalPopup("UI/AreYouSurePopup");
            var root = go.transform;
            root.Find("PopUp_Holder/Popup_Art/PopupElements").gameObject.SetActive(true);
            // the original script plays MainPopupAC's AYSPopupEnter (0.13 s: switches the panel pieces on); its idle state
            // would otherwise keep them off. Step it to the end so batch runs (no Unity time) see the finished popup.
            var anim = root.Find("PopUp_Holder/Popup_Art").GetComponent<Animator>();
            if (anim != null)
            {
                PlayAnim(anim, "AYSPopupEnter", 0.2f);
                if (Application.isBatchMode) PlayAnim(anim, "TextPopIn", 0.25f);   // fades in "Hold to see the board" (no write-defaults)
                else Schedule(0.1334f, () => { if (anim != null) PlayAnim(anim, "TextPopIn", 0.25f); });
            }
            var header = root.Find(AysBase + "Background/BackgroundImageHolder/Background_Regular/HeaderBGRegular/HeaderTextRegular");
            if (header != null) header.GetComponent<TMPro.TextMeshProUGUI>().text = title;
            var holder = root.Find(AysBase + "AreYouSureContentHolder");
            var pic = Instantiate(Resources.Load<GameObject>(content), holder, false);
            if (content.EndsWith("JBPlayOnImage_Revamp"))
            {
                var t = pic.transform.Find("TextHolder/Button_Text");
                if (t != null) t.GetComponent<TMPro.TextMeshProUGUI>().text = "Clear the conveyor and free up a slot to<#E5253C> keep playing!</color>";
            }
            string btn = quit ? "PopupComponent/ButtonComponent/QuitButton" : "PopupComponent/ButtonComponent/Offer_Text_BG (2)";
            var b = root.Find(AysBase + btn);
            b.gameObject.SetActive(true);
            if (!quit)
            {
                var ot = b.Find("Image/Offer Text");
                if (ot != null) ot.GetComponent<TMPro.TextMeshProUGUI>().text = "Play On <sprite=0>" + PlayOnCost;
            }
            if (mainText != null) { var bt = b.GetComponentInChildren<TMPro.TextMeshProUGUI>(true); if (bt != null) bt.text = mainText; }
            UiButton(root, AysBase + btn, mainAct ?? (quit ? (Action)(() => { LoseLife(); ShowLobby(); }) : PlayOn));
            UiButton(root, AysBase + "PopupComponent/CloseButtonClickingArea", onClose);
            uiMainButton = (RectTransform)b;
            Canvas.ForceUpdateCanvases();
            lastClosePos = UiCenter((RectTransform)root.Find(AysBase + "PopupComponent/CloseButtonClickingArea"));
            popupOpenT = -10f;
        }
        bool areYouSureOpen;

        void ShowLevelCard()
        {
            ClearPopup();
            BuildLevelCard(levelNum, Lives.Count > 0 ? "Restart" : "Get Lives", () => { if (Lives.Count > 0) GoToLevel(levelNum); else ShowNoLives(); }, ShowLobby, false);
        }

        // Level card: the original PreBoosterPopUp prefab. This build of the real game (BlueStacks, level 16/17) shows the
        // revamp card with the Bubble Streak row and three pre-booster slots; the prefab's newer extras (Expert banner,
        // Super Booster badge, streak info popups, race container) stay off. Slot states use the prefab's own pieces:
        // locked = blue + "Lvl n" pill + lock; selected = green + check; free = FREE banner; otherwise the red counter.
        const string CardBase = "Content_Container/PopUpContainer/Revamp_Holder/";
        static readonly string[] CardSlots = { "PreBoosterIconBomb", "PreBoosterIconJoker", "PreBoosterIconExtraSkateboard" };
        readonly RectTransform[] uiSlots = new RectTransform[3];
        RectTransform uiPlayButton;

        void BuildLevelCard(int n, string button, Action act, Action onClose, bool selectable)
        {
            var go = ShowOriginalPopup("UI/PreBoosterPopUp");
            var root = go.transform;
            Action<string, bool> on = (path, v) => { var t = root.Find(path); if (t != null) t.gameObject.SetActive(v); else Debug.LogWarning("card: missing " + path); };
            foreach (var x in new[] { "Content_Container/PopUpContainer/Expert_Levels_Prefab", "Content_Container/PopUpContainer/SuperBooster_Prefab",
                                      "LevelWinStreakInfoPopup_3_Steps", "LevelWinStreakInfoPopup_5_StepsVariant", "RacePrelevelBottomContainer",
                                      CardBase + "Top_Holder/LabelController" })
                on(x, false);
            // backdrop: black after a fail (Restart), the lobby shows through when opened from Play
            var bg = root.Find("BackGround").GetComponent<UnityEngine.UI.Image>();
            bg.color = selectable ? new Color(0f, 0.04f, 0.12f, 0.9f) : Color.black;   // real over the lobby: 0,11,32
            SetText(root, CardBase + "Top_Holder/Header_Holder/Level_Number_Text", "Level " + n);
            // streak row
            string sh = CardBase + "Middle_Holder/Level_Win_Streak_Holder/";
            on(sh + "LevelWinStreakPreLevelHolder_3_Steps", false);
            string st = sh + "LevelWinStreakPreLevelHolder_5_Steps/";
            bool streakOn = n >= StreakUnlock;
            on(st + "Container/Locked_Holder", !streakOn);
            on(st + "Container/Info_Image", false);          // this build shows no info badge on the bubble
            SetText(root, st + "Container/Locked_Holder/Text_Holder/LevelStreakText", "Bubble Streak");
            SetText(root, st + "Container/Locked_Holder/Text_Holder/Level_Streak_Description", "Unlocks at level " + StreakUnlock);
            SetText(root, st + "Container/LevelStreakText", "Bubble Streak");
            SetText(root, CardBase + "Middle_Holder/PreBoosterSelectionV2/BoostersText", "Select pre-boosters");
            // slots in the real order: Firework, Joker, Extra Skateboard
            string ih = CardBase + "Middle_Holder/PreBoosterSelectionV2/PreBoosterIconHolder/";
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var slot = root.Find(ih + CardSlots[i]);
                slot.SetSiblingIndex(i);
                bool unlocked = n >= PreUnlock[i], sel = selectable && preSel[i], free = unlocked && n == PreUnlock[i] && PreStock(i) > 0;
                string b = ih + CardSlots[i] + "/ButtonHolder/";
                on(b + "BG_Holder/States/Blue", !sel);
                on(b + "BG_Holder/States/Green", sel);
                on(b + "BG_Holder/States/Grey", false);
                on(b + "FreeBanner", !sel && free);
                on(b + "Timer", false);
                string ind = b + "Indicator/";
                on(ind + "PlusIcon", unlocked && !sel && !free && PreStock(i) <= 0);
                on(ind + "InfinityIcon", false);
                on(ind + "SelectedIcon", sel);
                on(ind + "CounterIcon", unlocked && !sel && !free && PreStock(i) > 0);
                SetText(root, ind + "CounterIcon/CounterAmount", PreStock(i).ToString());
                on(ind + "Lock_Text_BG", !unlocked);
                on(ind + "BoostersText", !unlocked);
                SetText(root, ind + "BoostersText", "Lvl " + PreUnlock[i]);
                on(ind + "LockIcon", !unlocked);
                // the original drives each slot through PreBoosters_State_Animator (states Locked / Available / Selected /
                // Free / Empty); play the matching state to its end, then apply the counter / lock text
                var sa = slot.GetComponent<Animator>();
                if (sa != null)
                {
                    string state = !unlocked ? "PreBoosters_Locked" : sel ? "PreBoosters_Selected" : free ? "PreBoosters_Free" : PreStock(i) > 0 ? "PreBoosters_Available" : "PreBoosters_Empty";
                    sa.Play(state, 0, 1f); sa.Update(0f);
                }
                var icon = root.Find(b + "IconHolder/Icon_Text");
                if (icon != null) icon.gameObject.SetActive(false);
                uiSlots[i] = (RectTransform)slot;
                if (selectable)
                    UiButton(root, ih + CardSlots[i], () =>
                    {
                        if (n < PreUnlock[idx]) { Toast("Unlocks at level " + PreUnlock[idx]); return; }
                        if (!preSel[idx] && PreStock(idx) <= 0) { Toast("None left"); return; }
                        preSel[idx] = !preSel[idx];
                        ShowPreCard(n);
                    });
            }
            string pb = CardBase + "Bottom_Part/PlayButtonController/BottomBG/PlayButton";
            SetText(root, pb + "/PlayButtonText", button);
            UiButton(root, pb, act);
            UiButton(root, CardBase + "Top_Holder/CloseButtonView", onClose);
            Canvas.ForceUpdateCanvases();
            uiPlayButton = (RectTransform)root.Find(pb);
            lastClosePos = UiCenter((RectTransform)root.Find(CardBase + "Top_Holder/CloseButtonView"));
            popupOpenT = -10f;          // real: appears without a scale-in
        }

        void PlayAnim(Animator a, string state, float len)
        {
            if (a == null) return;
            DriveAnimator(a);
            a.Play(state, 0, 0f);
            a.Update(Application.isBatchMode ? len : 0f);
        }

        static void SetText(Transform root, string path, string text)
        {
            var t = root.Find(path);
            var tm = t != null ? t.GetComponent<TMPro.TextMeshProUGUI>() : null;
            if (tm != null) tm.text = text; else Debug.LogWarning("card: no text at " + path);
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
                    j.t.localScale = Vector3.one * JellyHolderScale;
                    j.sr.sortingOrder = 20;
                    j.label.SetOrder(21);
            j.label.SetOrder(21);
                }
                failedJelly = null;
            }
            gstate = GState.Playing;
            ClearPopup();
            RefreshHud();
            Play("ExtraSlot");
        }

        // Pause panel measured on the real game (900 x 1600): panel x 125-775, y 450-1110; ribbon "Game Paused" at y 415;
        // red X at (745, 470); 4 round buttons 116 px at y 620, x 245/380/517/653; divider y 718;
        // Continue 490 x 120 at y 805, Quit at y 950. Opens instantly (no scale-in), dark 80 % backdrop.
        static Vector3 P9(float px, float py) { return new Vector3((px - 450f) * 0.010375f, 8.3f - py * 0.010375f, 0f); }

        // ---- original UI prefabs ----------------------------------------------------------------------------------------
        // Popups imported from the original game (Tools/ui_import.py + OriginalUiImport) are laid out for a 1125 x 2436
        // reference screen scaled to the screen height. They live on a world-space canvas under popupRoot, 2436 units tall
        // = the camera's view height, so our world-space taps hit-test their buttons directly. Original sorting orders
        // (151, 152 ...) are lifted above every game sprite.
        readonly List<KeyValuePair<RectTransform, Action>> uiButtons = new List<KeyValuePair<RectTransform, Action>>();
        readonly List<KeyValuePair<RectTransform, Action>> lobbyUiButtons = new List<KeyValuePair<RectTransform, Action>>();
        GameObject uiPopup;

        GameObject ShowOriginalPopup(string resource)
        {
            if (uiPopup != null) ClearPopup();               // real: a popup opened from a popup replaces it
            var go = InstantiateUi(resource, popupRoot, 1000);
            uiPopup = go;
            popAnimT = null; popupOpenT = -10f;
            DriveAnimators(go.transform);
            return go;
        }

        // World-space canvas sized to the camera view (the original's 1125 x 2436 reference, scaled to screen height),
        // holding one original UI prefab. Nested override-sorting canvases are lifted by the same base order.
        GameObject InstantiateUi(string resource, Transform parent, int order)
        {
            var canvasGo = new GameObject("UICanvas", typeof(RectTransform), typeof(Canvas));
            canvasGo.transform.SetParent(parent, false);
            var cv = canvasGo.GetComponent<Canvas>();
            cv.renderMode = RenderMode.WorldSpace;
            cv.worldCamera = cam;
            cv.sortingOrder = order;
            var rt = (RectTransform)canvasGo.transform;
            float viewH = cam.orthographicSize * 2f;
            const float RefH = 2436f, MinW = 1125f;   // original reference 1125 x 2436: narrower screens match width (expand)
            float cw = Mathf.Max(MinW, RefH * cam.aspect), ch = cw / cam.aspect;
            rt.sizeDelta = new Vector2(cw, ch);
            rt.localScale = Vector3.one * (viewH / ch);
            rt.position = new Vector3(cam.transform.position.x, cam.transform.position.y, 0f);
            var go = Instantiate(Resources.Load<GameObject>(resource), rt, false);
            var grt = (RectTransform)go.transform;
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one; grt.offsetMin = Vector2.zero; grt.offsetMax = Vector2.zero;
            foreach (var c in go.GetComponentsInChildren<Canvas>(true)) if (c.overrideSorting) c.sortingOrder += order;
            return go;
        }

        // ---- in-level HUD: the original JellyBusters_Play_Screen_Goals prefab ---------------------------------------
        // Top part (pause, coin counter, "Level n" pill) lives under uiRoot; the booster bar under boosterRoot so the Claw
        // view can still slide it away. Our own tap areas and logic stay; their old sprites are hidden.
        Transform hudTop, hudBottom;
        TMPro.TextMeshProUGUI hudCoins, hudLevel;
        readonly TMPro.TextMeshProUGUI[] hudCounts = new TMPro.TextMeshProUGUI[4];
        static readonly string[] HudBoosters = { "HM_Booster_Propeller", "HM_Booster_Claw", "HM_Booster_Merger", "HM_Booster_AddSlot" };

        void BuildOriginalHud()
        {
            // hide the old sprite HUD (the tap areas stay: Hit() uses the sprite bounds, not the renderer)
            foreach (var r in uiRoot.GetComponentsInChildren<Renderer>(true)) if (hintLabel == null || !r.transform.IsChildOf(hintLabel.main.transform.parent)) r.enabled = false;
            foreach (var r in boosterRoot.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            var top = InstantiateUi("UI/JBPlayScreen", uiRoot, 60).transform;
            selWin = top.Find("PixelFight_Boosters_Selection_Windows");
            if (selWin != null)
            {
                selAnim = selWin.GetComponent<Animator>();
                string[] wn = { "Booster_Selection_Propeller", "Booster_Selection_Picker" }, art = { "Art/UI/Booster_Icon_Propeller", "Art/UI/Booster_Icon_Claw" };
                for (int k = 0; k < 2; k++)
                {
                    var w = selWin.Find("Boosters_Selection_Holder/" + wn[k]);
                    var bi = FindDeep(w, "Booster_Image"); var im = bi != null ? bi.GetComponent<UnityEngine.UI.Image>() : null;
                    if (im != null) { im.sprite = S(art[k]); im.color = Color.white; im.preserveAspect = true; }
                    selClose[k] = FindDeep(w, "Close_Button_Interactive_Area") as RectTransform;
                }
                PlayAnim(selAnim, "Booster_Selection_Disabled", 0f);
                selShown = -1;
            }
            top.Find("Boosters").gameObject.SetActive(false);
            top.Find("SafeArea/BoardHolder").gameObject.SetActive(false);
            var tu = top.Find("SafeArea/TopFrame/TopUI");
            tu.Find("Level_Difficulty_Holder/Level_Difficulty_Prefab_Normal").gameObject.SetActive(true);
            hudLevel = tu.Find("Level_Difficulty_Holder/Level_Difficulty_Prefab_Normal/Level_Difficulty_BG/Level_Difficulty_Text").GetComponent<TMPro.TextMeshProUGUI>();
            var cv = tu.Find("CoinVisualizer/Container");
            cv.Find("SaleButtonBadge").gameObject.SetActive(false);
            hudCoins = cv.Find("CoinAmountText").GetComponent<TMPro.TextMeshProUGUI>();
            var bl = tu.Find("BlockersBarHolder"); if (bl != null) bl.gameObject.SetActive(false);
            hudTop = top;
            var bot = InstantiateUi("UI/JBPlayScreen", boosterRoot, 60).transform;
            bot.Find("SafeArea").gameObject.SetActive(false);
            Canvas.ForceUpdateCanvases();
            string lg = "Boosters/BoostersButtons_LayoutGroup/";
            for (int i = 0; i < 4; i++)
            {
                var b = bot.Find(lg + HudBoosters[i]);
                if (b != null) b.SetAsLastSibling();          // the layout group orders them: Propeller, Claw, Merger, +1
                var ctr = b != null ? b.Find("BoosterHolder/PurchaseAnimHolder/Counter") : null;
                if (ctr != null) { ctr.gameObject.SetActive(true); hudCounts[i] = ctr.Find("TMP_CounterText").GetComponent<TMPro.TextMeshProUGUI>(); }
            }
            hudBottom = bot;
            // the reorder above only takes effect at the next layout pass: rebuild now, or the tap areas snap to the old order
            // (Propeller's tap area landed on the +1 button)
            var lgT = bot.Find("Boosters/BoostersButtons_LayoutGroup") as RectTransform;
            if (lgT != null) UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(lgT);
            Canvas.ForceUpdateCanvases();
            SnapHit(pauseHit, tu.Find("BTN_Settings"));
            var bs = new[] { propBtn, clawBtn, mergerBtn, slotBtn };
            for (int i = 0; i < 4; i++) if (bs[i] != null) SnapHit(bs[i].sr, bot.Find(lg + HudBoosters[i]));
        }

        void UiButton(Transform root, string path, Action act)
        {
            var t = root.Find(path) as RectTransform;
            if (t == null) { Debug.LogWarning("UI button not found: " + path); return; }
            uiButtons.Add(new KeyValuePair<RectTransform, Action>(t, act));
        }

        static readonly Vector3[] uiCorners = new Vector3[4];
        // a button inside a scroll view only counts where the view shows it (not where it is clipped)
        static bool VisibleHit(RectTransform rt, Vector3 wp)
        {
            if (!UiHit(rt, wp)) return false;
            for (var t = rt.parent; t != null; t = t.parent)
                if (t.GetComponent<UnityEngine.UI.RectMask2D>() is UnityEngine.UI.RectMask2D m && m.enabled && !UiHit((RectTransform)t, wp)) return false;
            return true;
        }
        static bool UiHit(RectTransform rt, Vector3 wp)
        {
            if (rt == null || !rt.gameObject.activeInHierarchy) return false;
            rt.GetWorldCorners(uiCorners);
            float x0 = Mathf.Min(uiCorners[0].x, uiCorners[2].x), x1 = Mathf.Max(uiCorners[0].x, uiCorners[2].x);
            float y0 = Mathf.Min(uiCorners[0].y, uiCorners[2].y), y1 = Mathf.Max(uiCorners[0].y, uiCorners[2].y);
            return wp.x >= x0 && wp.x <= x1 && wp.y >= y0 && wp.y <= y1;
        }

        static Vector3 UiCenter(RectTransform rt)
        {
            rt.GetWorldCorners(uiCorners);
            return (uiCorners[0] + uiCorners[2]) * 0.5f;
        }

        bool AnyPopup { get { return popupButtons.Count > 0 || uiPopup != null; } }

        // Pause: the original GamePausedPopupHole prefab (layout, sprites, text styles exactly as shipped).
        // Real: opens instantly; Continue resumes, Quit opens "Are You Sure?", X resumes; toggles flip On/Off art.
        const string PauseBase = "Art_Holder/Content_Holder/";
        void ShowPause()
        {
            if (gstate != GState.Playing) return;
            ClearPopup();
            var go = ShowOriginalPopup("UI/GamePausedPopup");
            var art = go.transform.Find("Art_Holder");
            art.gameObject.SetActive(true);
            string[] holders = { "Music_Holder/Music_Button", "Sound_Holder/Sound_Button", "Vibration_Holder/Vibiration_Button", "Support_Holder/Support_Button" };
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var bt = go.transform.Find(PauseBase + "Middle_Section/Middle_Buttons_Holder/" + holders[i]);
                bool on = idx == 0 ? SoundBank.MusicOn : idx == 1 ? soundOn : idx == 2 ? Haptics.Enabled : true;
                var onT = bt.Find("Button_On"); var offT = bt.Find("Button_Off");
                if (onT != null) onT.gameObject.SetActive(on);
                if (offT != null) offT.gameObject.SetActive(!on);
                UiButton(go.transform, PauseBase + "Middle_Section/Middle_Buttons_Holder/" + holders[i], () =>
                {
                    if (idx == 0) SoundBank.SetMusicOn(!SoundBank.MusicOn);
                    else if (idx == 1) ToggleSound();
                    else if (idx == 2) Haptics.Enabled = !Haptics.Enabled;
                    else return;                              // support: nothing to open in the clone
                    PlayerPrefs.SetInt("music", SoundBank.MusicOn ? 1 : 0);
                    ShowPause();
                });
            }
            UiButton(go.transform, PauseBase + "Buttom_Section/Continue_Button/Button_Image", ClearPopup);
            UiButton(go.transform, PauseBase + "Buttom_Section/Quit_Button/Button_Image", () => ShowAreYouSureFor(true));
            UiButton(go.transform, PauseBase + "Top_Section/CloseButtonClickingArea", ClearPopup);
            Canvas.ForceUpdateCanvases();
            lastClosePos = UiCenter((RectTransform)go.transform.Find(PauseBase + "Top_Section/CloseButtonClickingArea"));
            popupOpenT = -10f;                             // real: no open animation
            pauseOpen = true;
        }

        // "More Lives?" (lives + button, or Play with no lives): the original NoLifesleftPopupScreen with the heart and count,
        // the next-life timer and "Refill Lives (coin) 800". Its ad buttons and the paid bundle are not cloned.
        void ShowNoLives()
        {
            var go = ShowOriginalPopup("UI/MoreLives");
            var root = go.transform;
            DimBackdrop(root);
            AnimatePopupOpen(root, "Container");
            foreach (var n in new[] { "RewardedAdsButtonComponent", "TeamsButtonComponent", "FreeLivesButton", "RefillBundle", "FreeRefillLifeView" })
            { var t = FindDeep(root, n); if (t != null) t.gameObject.SetActive(false); }
            var pv = FindDeep(root, "PaidRefillLifeView"); if (pv != null) pv.gameObject.SetActive(true);
            SetDeepText(root, "PopUpName", "More Lives?");
            SetDeepText(root, "RefillCost", Lives.RefillCost.ToString());
            moreLivesRoot = root;
            RefreshMoreLives();
            UiButtonT(FindDeep(root, "ExitButton"), ClearPopup);
            UiButtonT(FindDeep(root, "ButtonBG"), () =>
            {
                if (Lives.Count >= Lives.Max) { Toast("Your lives are full"); return; }
                if (coins < Lives.RefillCost) { Toast("Not enough coins"); return; }
                coins -= Lives.RefillCost;
                PlayerPrefs.SetInt("coins", coins);
                Lives.RefillAll();
                ClearPopup();
                if (CurrentScreen == GameScreen.Lobby) RefreshLobby();
            });
        }
        Transform moreLivesRoot;
        void RefreshMoreLives()
        {
            if (moreLivesRoot == null || uiPopup == null) return;
            SetDeepText(moreLivesRoot, "LifeCountText", Lives.Count.ToString());
            SetDeepText(moreLivesRoot, "LifeCountDownText", Lives.Count >= Lives.Max ? "Full" : Lives.Format(Lives.SecondsToNext));
        }

        // ---- lobby menu (☰), settings, edit profile: original HamburgerMenuPopup / SettingsPopUpV3 / EnterCredentialsPopUp
        void ShowMenu()
        {
            var root = ShowOriginalPopup("UI/HamburgerMenu").transform;
            DimBackdrop(root);
            SetAvatar(root);
            var nameT = FindDeep(root, "PlayerNameText"); if (nameT != null) nameT.gameObject.SetActive(false);   // real: no name until one is set
            // the middle row used the original's own horizontal layout script (stripped on import): a standard one instead
            var mid = FindDeep(root, "MiddleSection");
            if (mid != null && mid.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>() == null)
            {
                var hl = mid.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
                hl.childAlignment = TextAnchor.MiddleCenter; hl.spacing = 12f;
                hl.childControlWidth = hl.childControlHeight = false; hl.childForceExpandWidth = hl.childForceExpandHeight = false;
                foreach (Transform c in mid) if (c is RectTransform cr && c.gameObject.activeSelf) cr.sizeDelta = new Vector2(445f, 237f);
            }
            // real sign-in row: Facebook + the Google Play button reading "Sign out" (signed in); no Apple on Android
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.Contains("Apple")) t.gameObject.SetActive(false);
                var tm = t.GetComponent<TMPro.TextMeshProUGUI>();
                if (tm != null && tm.text == "Sign in with Google Play") tm.text = "Sign out";
            }
            // real build (btn_menu.png): Invite / Partners are the locked variants (lock badge bottom-right)
            foreach (var n in new[] { "InviteButton", "PartnersButton" })
            {
                var on = FindDeep(root, n); var off = FindDeep(root, n + "Disabled");
                if (on == null || off == null) continue;
                on.gameObject.SetActive(false); off.gameObject.SetActive(true);
                if (off is RectTransform orr) orr.sizeDelta = new Vector2(445f, 237f);
                var tip = FindDeep(off, "TextBackground"); if (tip != null) tip.parent.gameObject.SetActive(false);   // tooltip shows only on tap
            }
            Canvas.ForceUpdateCanvases();
            UiButtonT(FindDeep(root, "SettingsButton"), ShowSettings);
            UiButtonT(FindDeep(root, "ExitButton"), ClearPopup);
            UiButtonT(FindDeep(root, "ProfileAvatar"), ShowEditProfile);
            foreach (var n in new[] { "InviteButtonDisabled", "PartnersButtonDisabled" })
            {
                var b = FindDeep(root, n); var tip = FindDeep(b, "GenericTextTooltip");
                if (tip != null) { tip.SetParent(root, true); SetDeepText(tip, "TooltipText", "Coming soon!"); }   // above the sibling buttons
                UiButtonT(b, () => PopUiTip(tip));
            }
            AnimatePopupOpen(root, "PopupHolder", 1);
        }

        void ShowSettings()
        {
            var root = ShowOriginalPopup("UI/SettingsV3").transform;
            DimBackdrop(root);
            UiButtonT(FindDeep(root, "ExitButton"), ClearPopup);
            string[] rows = { "SoundToggle", "VibrationToggle", "MusicToggle", "NotificationToggle" };
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var tg = FindDeep(root, rows[i]);
                if (tg == null) continue;
                Action refresh = () =>
                {
                    bool on = idx == 0 ? soundOn : idx == 1 ? Haptics.Enabled : idx == 2 ? SoundBank.MusicOn : PlayerPrefs.GetInt("notif", 1) == 1;
                    var a = tg.Find("ActiveBackGround"); if (a != null) { a.gameObject.SetActive(on); var ai = a.GetComponent<UnityEngine.UI.Image>(); if (ai != null) ai.color = Color.white; }
                    var p = tg.Find("PassiveBackGround"); if (p != null) p.gameObject.SetActive(!on);
                    var d = tg.Find("DotTransForm"); if (d != null) d.gameObject.SetActive(false);
                };
                refresh();
                UiButtonT(tg, () =>
                {
                    if (idx == 0) ToggleSound();
                    else if (idx == 1) { Haptics.Enabled = !Haptics.Enabled; PlayerPrefs.SetInt("haptics", Haptics.Enabled ? 1 : 0); }
                    else if (idx == 2) { SoundBank.SetMusicOn(!SoundBank.MusicOn); PlayerPrefs.SetInt("music", SoundBank.MusicOn ? 1 : 0); }
                    else PlayerPrefs.SetInt("notif", PlayerPrefs.GetInt("notif", 1) == 1 ? 0 : 1);
                    refresh();
                });
            }
            SetDeepText(root, "PlayerIdText", "Player ID: local");
            // "Actions" used the original's own grid script (stripped): real Android build shows Privacy Policy | Terms and
            // Conditions, then Delete account centred (btn_settings.png); Privacy Preferences / Restore Purchases are hidden
            var actions = FindDeep(root, "Actions");
            if (actions != null && actions.GetComponent<UnityEngine.UI.GridLayoutGroup>() == null)
            {
                foreach (var n in new[] { "PrivacyPreferencesButtonHolder", "RestorePurchasesButtonHolder" }) { var t = FindDeep(root, n); if (t != null) t.gameObject.SetActive(false); }
                var gl = actions.gameObject.AddComponent<UnityEngine.UI.GridLayoutGroup>();
                gl.cellSize = new Vector2(434f, 170f); gl.spacing = new Vector2(16f, 18f);
                gl.constraint = UnityEngine.UI.GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = 2;
                gl.childAlignment = TextAnchor.UpperCenter;
                var le = actions.GetComponent<UnityEngine.UI.LayoutElement>() ?? actions.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
                le.preferredHeight = 170f * 2 + 18f + 30f;
                ((RectTransform)actions).sizeDelta = new Vector2(885f, le.preferredHeight);
                foreach (Transform h in actions)
                    foreach (Transform b in h) if (b is RectTransform br) { br.anchorMin = br.anchorMax = new Vector2(0.5f, 0.5f); br.anchoredPosition = Vector2.zero; }
                Canvas.ForceUpdateCanvases();
                // the last (odd) cell sits centred under the first row
                var del = FindDeep(root, "DeleteAccountButtonHolder") as RectTransform;
                if (del != null) { var ign = del.GetComponent<UnityEngine.UI.LayoutElement>() ?? del.gameObject.AddComponent<UnityEngine.UI.LayoutElement>(); ign.ignoreLayout = true;
                    del.anchorMin = del.anchorMax = new Vector2(0.5f, 1f); del.pivot = new Vector2(0.5f, 1f); del.sizeDelta = new Vector2(434f, 170f); del.anchoredPosition = new Vector2(0f, -(170f + 18f)); }
                LayoutRebuild(root);
            }
            foreach (var (b, txt) in new[] { ("PrivacyPolicyButton", "Privacy Policy"), ("TermsConditionsButton", "Terms and\nConditions"), ("DeleteAccountButton", "Delete\naccount") })
            {
                var tx = FindDeep(FindDeep(root, b), "Text"); var tm = tx != null ? tx.GetComponent<TMPro.TextMeshProUGUI>() : null;
                if (tm != null) tm.text = txt;
            }
            foreach (var n in new[] { "SupportButtonFrameHolder", "PrivacyPolicyButton", "TermsConditionsButton", "PrivacyPreferencesButton", "RestorePurchasesButton", "DeleteAccountButton" })
                UiButtonT(FindDeep(root, n), () => Toast("Not available in this version"));
            AnimatePopupOpen(root, "PopupHolder");
        }

        static readonly string[] AvatarChoices = { "Art/Lobby/avatar" };
        void ShowEditProfile()
        {
            var root = ShowOriginalPopup("UI/EditProfile").transform;
            DimBackdrop(root);
            SetAvatar(root);
            UiButtonT(FindDeep(root, "ExitButton"), ClearPopup);
            UiButtonT(FindDeep(root, "SaveButton"), ClearPopup);
            // avatar grid: the original spawned its tiles from code (not in the prefab). The tiles are cut from the real popup
            // (btn_avatar.png, current avatar selected); pitch 148.5 capture px = 196 units, the viewport clips the third row
            var fb = FindDeep(root, "TileIconPrefabFacebook") as RectTransform;
            var vp = FindDeep(root, "Viewport");
            if (fb != null && FindDeep(root, "AvatarTile_1") == null)
            {
                if (vp != null && vp.GetComponent<UnityEngine.UI.RectMask2D>() == null) vp.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
                var fbImg = FindDeep(fb, "BGImage") as RectTransform;
                const float k = 144.16f / 109f, pitch = 148.5f * k;
                for (int i = 1; i < 13; i++)
                {
                    var sp = S("Art/Avatars/Real_Avatar_" + i); if (sp == null) continue;
                    int c = i % 4, r = i / 4;
                    var go = new GameObject("AvatarTile_" + i, typeof(RectTransform)); var rt = (RectTransform)go.transform;
                    rt.SetParent(fb.parent, false);
                    rt.anchorMin = rt.anchorMax = fb.anchorMin; rt.pivot = new Vector2(0.5f, 1f);
                    rt.sizeDelta = new Vector2(sp.rect.width, sp.rect.height) * k;
                    Vector2 top = fb.anchoredPosition + (fbImg != null ? fbImg.anchoredPosition : Vector2.zero) + new Vector2(0f, 72f);   // FB tile top centre
                    rt.anchoredPosition = top + new Vector2(c * pitch, -r * pitch) + (i == 1 ? new Vector2(-1f, 8f) * k : new Vector2(1f, 1f) * k);
                    var im = go.AddComponent<UnityEngine.UI.Image>(); im.sprite = sp; im.raycastTarget = false;
                }
                // the grid scrolls (prof_scroll.mp4): 4 rows, the 4th holds the 13th avatar
                var content = (RectTransform)fb.parent;
                Vector2 top0 = fb.anchoredPosition + (fbImg != null ? fbImg.anchoredPosition : Vector2.zero) + new Vector2(0f, 72f);
                float lastBottom = top0.y - 3f * pitch - 112f * k;
                if (vp is RectTransform vpr) AddScroller(vpr, content, pitch * 1.3f);   // real: scrolls about one row to show the 13th
            }
            // tabs (prof_*.png): Avatar = the grid; Frame = empty; Name = "My Name" selected + the locked gold name;
            // Badge = the "no badge" tile, selected
            string[] tabNames = { "AvatarTab", "FrameTab", "NameTab", "BadgeTab" };
            var icon = FindDeep(root, "IconPanel"); var namePanel = FindDeep(root, "NameSelectionPanel");
            var reg = FindDeep(namePanel, "RegularName"); var goldN = FindDeep(namePanel, "EditProfileGoldenNameSection");
            foreach (var t in new[] { reg, goldN }) if (t != null) SetDeepText(t, "PlayerName", "My Name");
            if (reg != null) { var ss = reg.Find("SelectionState"); if (ss != null) ss.gameObject.SetActive(true); var ck = reg.Find("Checkmark"); if (ck != null) ck.gameObject.SetActive(true); }
            if (goldN != null) { var ss = goldN.Find("SelectionState"); if (ss != null) ss.gameObject.SetActive(false); var ck = goldN.Find("Checkmark"); if (ck != null) ck.gameObject.SetActive(false); var lk = goldN.Find("Locked"); if (lk != null) lk.gameObject.SetActive(true); }
            // the "no badge" tile sits where the Facebook tile is (prof_badge.png): built on that tile, then moved out of the grid
            Canvas.ForceUpdateCanvases();
            var fbI = FindDeep(fb, "BGImage") as RectTransform;
            var badge = new GameObject("NoBadge", typeof(RectTransform)).transform as RectTransform;
            badge.SetParent(fbI != null ? fbI.parent : icon.parent, false);
            var bsp = S("Art/Avatars/Real_NoBadge_Selected");
            var bim = badge.gameObject.AddComponent<UnityEngine.UI.Image>(); bim.sprite = bsp; bim.raycastTarget = false;
            if (fbI != null) { badge.anchorMin = fbI.anchorMin; badge.anchorMax = fbI.anchorMax; badge.pivot = fbI.pivot; badge.anchoredPosition = fbI.anchoredPosition + new Vector2(6f, -8f); }
            badge.sizeDelta = bsp != null ? new Vector2(bsp.rect.width, bsp.rect.height) * (144.16f / 109f) : new Vector2(200f, 200f);
            badge.SetParent(icon.parent, true);
            Action<int> selectTab = sel =>
            {
                for (int i = 0; i < 4; i++)
                {
                    var tb = FindDeep(root, tabNames[i]); if (tb == null) continue;
                    var a = tb.Find("Active"); var pz = tb.Find("Passive");
                    if (a != null) a.gameObject.SetActive(i == sel); if (pz != null) pz.gameObject.SetActive(i != sel);
                }
                if (icon != null) icon.gameObject.SetActive(sel == 0);
                if (namePanel != null) namePanel.gameObject.SetActive(sel == 2);
                badge.gameObject.SetActive(sel == 3);
            };
            for (int i = 0; i < 4; i++) { int ii = i; var tb = FindDeep(root, tabNames[i]); var btn = tb != null ? FindDeep(tb, "Button") : null; if (btn != null) UiButtonT(btn, () => selectTab(ii)); }
            if (goldN != null) UiButtonT(goldN, () => Toast("The gold name is locked"));
            selectTab(0);
            AnimatePopupOpen(root, "Container");
        }

        // real lobby popups dim the screen to ~25 % (btn_menu.png: lobby blue 30,90,220 -> 8,22,55)
        static void DimBackdrop(Transform root)
        {
            foreach (var n in new[] { "Background", "BackGround" })
            {
                var t = root.Find(n);
                var im = t != null ? t.GetComponent<UnityEngine.UI.Image>() : null;
                if (im == null && t != null) im = t.gameObject.AddComponent<UnityEngine.UI.Image>();
                if (im != null) { im.sprite = null; im.color = new Color(0f, 0.004f, 0.02f, 0.98f); im.raycastTarget = false; return; }   // original BackGroundAlpha 0.98 (real lobby 125 -> 14.7)
            }
        }
        void SetAvatar(Transform root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == "ProfileImage")
                {
                    // the original draws it with its own avatar component (stripped): a plain Image with our avatar art
                    var im = t.GetComponent<UnityEngine.UI.Image>() ?? t.gameObject.AddComponent<UnityEngine.UI.Image>();
                    im.sprite = S("Art/Lobby/avatar"); im.color = Color.white; im.preserveAspect = true; im.raycastTarget = false;
                    // our art carries its own blue frame: draw it in the unmasked frame container (the original's 124 px mask
                    // and white picture backing are for its round-cornered avatars) and hide the masked copy
                    var mk = t.parent; var av = mk != null ? mk.parent : null;
                    var fc = av != null ? av.Find("AvatarFrameContainer") : null;
                    if (fc != null)
                    {
                        var f = fc.Find("OurAvatar");
                        if (f == null) { f = new GameObject("OurAvatar", typeof(RectTransform)).transform; f.SetParent(fc, false); }
                        var fr = (RectTransform)f; fr.anchorMin = fr.anchorMax = new Vector2(0.5f, 0.5f); fr.sizeDelta = new Vector2(176f, 170f); fr.anchoredPosition = new Vector2(0f, 7f);   // cutout px = popup units here (checked against btn_menu.png)
                        var fi = f.GetComponent<UnityEngine.UI.Image>() ?? f.gameObject.AddComponent<UnityEngine.UI.Image>();
                        fi.sprite = S("Art/Lobby/Real_AvatarMenu") ?? im.sprite; fi.preserveAspect = true;   // cut from the real menu (btn_menu.png): thick blue frame fi.raycastTarget = false;
                        if (mk != null) mk.gameObject.SetActive(false);
                        var bgT = av.Find("Background"); if (bgT != null) bgT.gameObject.SetActive(false);
                    }
                    t.gameObject.SetActive(true);
                }
        }

        static void LayoutRebuild(Transform root)
        {
            foreach (var lg in root.GetComponentsInChildren<UnityEngine.UI.LayoutGroup>(true))
                UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)lg.transform);
            Canvas.ForceUpdateCanvases();
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }
        static void SetDeepText(Transform root, string name, string text)
        {
            var t = FindDeep(root, name);
            var tm = t != null ? t.GetComponent<TMPro.TextMeshProUGUI>() : null;
            if (tm != null) tm.text = text;
        }
        void UiButtonT(Transform t, Action act)
        {
            if (t is RectTransform rt) uiButtons.Add(new KeyValuePair<RectTransform, Action>(rt, act));
        }

        // ---- small UI animations ------------------------------------------------------------------------------------------
        // button press (real: buttons dip to ~92 % and spring back in ~0.15 s)
        readonly List<KeyValuePair<Transform, float>> presses = new List<KeyValuePair<Transform, float>>();
        readonly Dictionary<Transform, Vector3> pressBase = new Dictionary<Transform, Vector3>();
        void PressAnim(Transform t)
        {
            if (t == null) return;
            if (!pressBase.ContainsKey(t)) pressBase[t] = t.localScale;
            presses.RemoveAll(p => p.Key == t);                 // pressed again before the dip ended: restart it
            presses.Add(new KeyValuePair<Transform, float>(t, Now));
        }
        void UpdatePresses()
        {
            for (int i = presses.Count - 1; i >= 0; i--)
            {
                var t = presses[i].Key;
                if (t == null) { presses.RemoveAt(i); continue; }
                float k = (Now - presses[i].Value) / 0.16f;
                if (!pressBase.TryGetValue(t, out var b)) { presses.RemoveAt(i); continue; }
                if (k >= 1f) { t.localScale = b; presses.RemoveAt(i); pressBase.Remove(t); continue; }
                t.localScale = b * (1f - 0.08f * Mathf.Sin(k * Mathf.PI));
            }
        }

        // tooltip bubble (real: beige box with a blue frame and a pointer, e.g. "Reach level 20 to unlock"); pops in, ~2 s
        Transform tooltip; float tooltipT = -10f;
        void ShowTooltip(Transform anchor, string text)
        {
            if (tooltip != null) Kill(tooltip.gameObject);
            float k = 0.010375f;
            Vector3 at = anchor is RectTransform rt ? UiCenter(rt) : anchor.position;
            tooltip = new GameObject("Tooltip").transform;
            tooltip.SetParent(lobbyRoot, false);
            float w = Mathf.Max(230f, text.Length * 16f + 50f);
            float x = Mathf.Clamp(at.x, -4.67f + w * k * 0.5f + 0.1f, 4.67f - w * k * 0.5f - 0.1f);
            tooltip.position = new Vector3(x, at.y + 1.25f, 0f);
            MakeRoundRect(tooltip, Vector3.zero, w * k, 96 * k, 0.22f, new Color(0.13f, 0.35f, 0.9f), 95);
            MakeRoundRect(tooltip, Vector3.zero, (w - 10) * k, 86 * k, 0.18f, new Color(1f, 0.96f, 0.9f), 96);
            var ptr = MakeSprite(tooltip, whiteSprite, new Vector3(at.x - x, -0.55f, 0f), 1f, 95, new Color(0.13f, 0.35f, 0.9f));
            ptr.transform.localScale = new Vector3(0.22f, 0.22f, 1f); ptr.transform.localRotation = Quaternion.Euler(0, 0, 45f);
            MakeLabel(tooltip, text, 0.05f, new Color(112 / 255f, 22 / 255f, 0f).linear, 97, Vector3.zero);
            tooltipT = Now;
        }
        // the prefab's own tooltip (GenericTextTooltip): pops in like the real one, hides after ~2 s
        Transform uiTip; float uiTipT;
        void PopUiTip(Transform tip)
        {
            if (tip == null) return;
            if (uiTip != null && uiTip != tip) uiTip.gameObject.SetActive(false);
            var cb = tip.Find("CloseButton"); if (cb != null) cb.gameObject.SetActive(false);   // 2732x3187 full-screen catcher
            uiTip = tip; uiTipT = Now; tip.gameObject.SetActive(true);
        }
        void UpdateTooltip()
        {
            if (uiTip != null)
            {
                float u = Now - uiTipT;
                float us = u < 0.15f ? Mathf.Lerp(0.6f, 1.05f, u / 0.15f) : u < 0.22f ? Mathf.Lerp(1.05f, 1f, (u - 0.15f) / 0.07f) : u > 2.2f ? Mathf.Lerp(1f, 0f, (u - 2.2f) / 0.15f) : 1f;
                uiTip.localScale = Vector3.one * Mathf.Max(0.001f, us);
                if (u > 2.35f) { uiTip.gameObject.SetActive(false); uiTip.localScale = Vector3.one; uiTip = null; }
            }
            if (tooltip == null) return;
            float t = Now - tooltipT;
            float s = t < 0.15f ? Mathf.Lerp(0.6f, 1.05f, t / 0.15f) : t < 0.22f ? Mathf.Lerp(1.05f, 1f, (t - 0.15f) / 0.07f) : 1f;
            if (t > 2.2f) s = Mathf.Lerp(1f, 0f, (t - 2.2f) / 0.15f);
            tooltip.localScale = Vector3.one * Mathf.Max(0.001f, s);
            if (t > 2.35f) { Kill(tooltip.gameObject); tooltip = null; }
        }

        void OpenPopup(string title, string sub, Action onClose, params PopBtn[] buttons)
        {
            ClearPopup();
            float extra = Mathf.Max(0, buttons.Length - 1) * 1.3f;
            float artH = popupArt != null ? 3.6f : 0f;
            float cy = 1.2f - extra * 0.5f + artH * 0.5f;
            float h = 4.4f + extra + artH;
            PopupPanel(new Vector3(0, cy, 0), 7.0f, h, title);
            float top = cy + h * 0.5f;
            float y = top - 1.25f;
            if (popupArt != null)
            {
                var art = MakeSprite(popupRoot, popupArt, new Vector3(0, y - 1.45f, 0), 1f, 203);
                art.transform.localScale = Vector3.one * (5.2f / popupArt.bounds.size.x);
                y -= artH;
                popupArt = null;
            }
            MakeLabel(popupRoot, sub, 0.045f, new Color(0.42f, 0.16f, 0.08f), 203, new Vector3(0, y - 0.35f, 0));
            for (int i = 0; i < buttons.Length; i++)
            {
                float by = -0.25f - i * 1.3f;
                GreenButton(new Vector3(0, by, 0), 4.6f, 1.1f, buttons[i].text, buttons[i].act, buttons[i].sprite);
            }
            if (onClose != null) CloseButton(new Vector3(3.1f, top - 0.1f, 0), onClose);
            popupOpenT = Now;
            Play("SlideOpen");
        }

        bool pauseOpen;
        void ClearPopup()
        {
            if (uiRoot != null && CurrentScreen == GameScreen.Game) uiRoot.gameObject.SetActive(true);
            pauseOpen = false;
            areYouSureOpen = false;
            outOfSpaceOpen = false;
            celebRoot = null;
            if (popupRoot != null && popupRoot.childCount > 0 && AnyPopup) Play("SlideClose");
            popupButtons.Clear();
            uiButtons.Clear();
            uiPopup = null;
            for (int i = popupRoot.childCount - 1; i >= 0; i--) Kill(popupRoot.GetChild(i).gameObject);
        }

        // ---- lobby -------------------------------------------------------------------------------------------------
        // ---- lobby: layout measured on the real game (BlueStacks 900x1600; 1 px = 0.010375 world units) -------------------
        static Vector3 Px(float px, float py) { return new Vector3((px - 450f) * 0.010375f, 8.3f - py * 0.010375f, 0f); }
        // top-bar sprites follow the UI canvas on every screen shape: anchored to the top-left / top-right corner of the view and
        // scaled like the canvas (expand: never narrower than the original's 1125 units)
        float UiK
        {
            get
            {
                float ch = Mathf.Max(1125f, 2436f * cam.aspect) / cam.aspect;
                return (cam.orthographicSize * 2f / ch) / (16.6f / 2436f);
            }
        }
        Vector3 TopLeft(float px, float py) { float k = 0.010375f * UiK; return new Vector3(-cam.orthographicSize * cam.aspect + px * k, cam.orthographicSize - py * k, 0f); }
        Vector3 TopRight(float px, float py) { float k = 0.010375f * UiK; return new Vector3(cam.orthographicSize * cam.aspect - (900f - px) * k, cam.orthographicSize - py * k, 0f); }

        // crisp rounded rectangle: one 9-sliced 128 px sprite with a 60 px anti-aliased corner (ppu 100 => 0.6 u corner),
        // scaled so the corner radius is r
        static Sprite roundSprite;
        static Sprite RoundSprite()
        {
            if (roundSprite != null) return roundSprite;
            const int N = 136; const float R = 60f;           // 8 px stretchable centre between the 64 px borders
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float cx = Mathf.Clamp(px, R + 4f, N - R - 4f), cy = Mathf.Clamp(py, R + 4f, N - R - 4f);
                    float d = Mathf.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy));
                    t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(R - d + 0.5f)));
                }
            t.wrapMode = TextureWrapMode.Clamp;
            t.Apply();
            roundSprite = Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(64, 64, 64, 64));
            return roundSprite;
        }

        void MakeRoundRect(Transform parent, Vector3 pos, float w, float h, float r, Color col, int order)
        {
            r = Mathf.Max(0.01f, Mathf.Min(r, Mathf.Min(w, h) * 0.5f));
            float sc = r / 0.6f;                              // sprite corner is 0.6 u (60 px at ppu 100), plus 4 px margin
            var sr = MakeSprite(parent, RoundSprite(), pos, 1f, order, col);
            sr.drawMode = SpriteDrawMode.Sliced;
            sr.size = new Vector2(w / sc + 0.08f, h / sc + 0.08f);
            sr.transform.localScale = new Vector3(sc, sc, 1f);
        }

        Transform lobbyPathRoot;
        int lobbyPathLevel = -1;
        Label lobbyHeartCount;

        void BuildLobby()
        {
            lobbyRoot = new GameObject("Lobby").transform;
            var bg = MakeSprite(lobbyRoot, S("Art/UI/Lobby_BG"), Vector3.zero, 1f, -50);
            bg.transform.localScale = new Vector3(8f, 2200f, 1f); // 128x1 gradient strip stretched over the screen
            var pat = S("Art/Lobby/Levels_Map_Lobby_BG_Pattern_Revamp");
            if (pat != null)
                for (int ix = -1; ix <= 1; ix++)
                    for (int iy = -2; iy <= 2; iy++)
                        MakeSprite(lobbyRoot, pat, new Vector3(ix * 4.7f, iy * 4.7f, 0), 0.92f, -49, new Color(1f, 1f, 1f, 0.035f));

            lobbyPathRoot = new GameObject("Path").transform;
            lobbyPathRoot.SetParent(lobbyRoot, false);

            // top bar: avatar, coins, lives, piggy bank, menu
            var av = S("Art/Lobby/avatar");
            if (av != null) MakeSprite(lobbyRoot, av, TopLeft(73, 131), 1.0375f * UiK, 52);
            MakePill(lobbyRoot, Px(234, 132), 1.9f, 0.5f, new Color(0.06f, 0.05f, 0.07f, 0.96f), 50);
            MakeSprite(lobbyRoot, S("Art/UI/Coin_1"), Px(175, 132), 0.62f, 52);
            var plus = MakeSprite(lobbyRoot, circleSprite, Px(198, 155), 1f, 54, new Color(0.1f, 0.65f, 0.2f));
            plus.transform.localScale = Vector3.one * (0.24f / plus.sprite.bounds.size.x);
            MakeLabel(lobbyRoot, "+", 0.045f, Color.white, 55, Px(198, 153));
            lobbyCoinLabel = MakeLabel(lobbyRoot, "900", 0.05f, Color.white, 53, Px(262, 132));
            MakePill(lobbyRoot, Px(426, 132), 1.75f, 0.5f, new Color(0.06f, 0.05f, 0.07f, 0.96f), 50);
            MakeSprite(lobbyRoot, S("Art/UI/Heart_Icon"), Px(370, 132), 0.62f, 52);
            lobbyHeartCount = MakeLabel(lobbyRoot, "5", 0.05f, Color.white, 54, Px(370, 130));
            lobbyTimerLabel = MakeLabel(lobbyRoot, "Full", 0.048f, Color.white, 53, Px(452, 132));
            var pig = S("Art/Lobby/piggy");
            if (pig != null) MakeSprite(lobbyRoot, pig, Px(740, 130), 1.0375f, 52);
            var menu = MakeSprite(lobbyRoot, S("Art/Lobby/Lobby_Settings_Button"), Px(838, 130), 0.64f, 52);
            lobbyButtons.Add(new Btn { sr = menu, act = ToggleSound, go = menu.gameObject });      // the menu button toggles sound here
            var dark = MakeSprite(lobbyRoot, whiteSprite, new Vector3(0, 7.2f, 0), 1f, 40, new Color(0f, 0f, 0f, 0.28f));
            dark.transform.localScale = new Vector3(12f, 2.4f, 1f);

            // play button
            var pb = S("Art/UI/Lobby_PlayButton_Green");
            var play = MakeSprite(lobbyRoot, pb, Px(450, 1252), 1f, 30);
            play.transform.localScale = new Vector3(4.1f / pb.bounds.size.x, 1.85f / pb.bounds.size.y, 1f);
            MakeLabel(lobbyRoot, "Play", 0.17f, Color.white, 31, Px(450, 1246));
            lobbyButtons.Add(new Btn { sr = play, act = OnPlayPressed, go = play.gameObject });

            // bottom tab bar
            var ub = S("Art/Lobby/Lobby_Menu_Unselected");
            var bar = MakeSprite(lobbyRoot, ub, Px(450, 1512), 1f, 60);
            bar.transform.localScale = new Vector3(9.5f / ub.bounds.size.x, 1.85f / ub.bounds.size.y, 1f);
            foreach (float dx in new[] { 155f, 310f, 590f, 745f })
            {
                var dv = MakeSprite(lobbyRoot, whiteSprite, Px(dx, 1512), 1f, 61, new Color(0.02f, 0.05f, 0.35f, 0.9f));
                dv.transform.localScale = new Vector3(0.03f, 1.85f, 1f);
            }
            var sel = S("Art/Lobby/Lobby_Menu_Selected");
            var selSr = MakeSprite(lobbyRoot, sel, Px(450, 1490), 1f, 62);
            selSr.transform.localScale = new Vector3(2.9f / sel.bounds.size.x, 2.3f / sel.bounds.size.y, 1f);
            string[] tabs = { "tab_cards", "tab_shop", "tab_home", "tab_trophy", "tab_teams" };
            float[] tx = { 80, 235, 450, 665, 828 };
            float[] ty = { 1512, 1512, 1468, 1512, 1510 };
            for (int i = 0; i < tabs.Length; i++)
            {
                var ts = S("Art/Lobby/" + tabs[i]);
                if (ts != null) MakeSprite(lobbyRoot, ts, Px(tx[i], ty[i]), 1.0375f, 64);
            }

            // legacy labels kept for the refresh code (hidden)
            lobbyLevelLabel = MakeLabel(lobbyRoot, "Level 1", 0.05f, Color.white, 10, Px(450, 1372));
            lobbyLevelLabel.main.transform.parent.gameObject.SetActive(false);
            lobbyLivesLabel = MakeLabel(lobbyRoot, "", 0.045f, new Color(1f, 0.85f, 0.4f), 31, Px(790, 1255));
            lobbyMetaLabel = MakeLabel(lobbyRoot, "", 0.036f, new Color(1f, 0.95f, 0.6f), 31, Px(115, 1255));
            soundLabel = MakeLabel(lobbyRoot, soundOn ? "Sound: ON" : "Sound: OFF", 0.045f, Color.white, 31, Px(450, 60));
            soundLabel.main.transform.parent.gameObject.SetActive(false);
            for (int i = 0; i < 4; i++)
            {
                var bl = MakeLabel(lobbyRoot, "x3", 0.045f, Color.white, 32, Vector3.zero);
                bl.main.transform.parent.gameObject.SetActive(false);
                lobbyBoosterLabels.Add(bl);
            }
            BuildOriginalLobby(bg, play, dark, pig);
            lobbyRoot.gameObject.SetActive(false);
        }

        // ---- lobby: the original revamp lobby (Lobby_Background_Jelly_Level_Map_BG_Revamp + LobbyScreenLifeSystem_Lobby_
        // Jelly_Revamp): background, level map nodes with picture previews, top darkener, Play button, piggy / no-ads.
        // Our top bar (coins, lives, menu) and tab bar keep drawing on top; the old background, path and Play art are hidden.
        Transform lobbyUi;
        RectTransform uiLobbyPlay;
        const string MapNodes = "CanvasInside/Levels_Map_Holder/Levels_Map_Containers_Root/Level_Map_Preview_Container_0";
        void BuildOriginalLobby(SpriteRenderer oldBg, SpriteRenderer oldPlay, SpriteRenderer oldDark, Sprite pig)
        {
            foreach (var r in lobbyRoot.GetComponentsInChildren<Renderer>(true))
                if (r.sortingOrder < 40 || r == oldDark) r.enabled = false;     // background, pattern, old play art + label, darkener
            lobbyPathRoot.gameObject.SetActive(false);
            InstantiateUi("UI/JBLobbyBG", lobbyRoot, -60);       // original gradient as-is (recaptured lobby_static2.png matches it)
            var lob = InstantiateUi("UI/JBLobby", lobbyRoot, 0).transform;
            var rootImg = lob.GetComponent<UnityEngine.UI.Image>(); if (rootImg != null) rootImg.enabled = false;
            foreach (var x in new[] { "CanvasInside/Background", "CanvasInside/SafeArea/GoldenTileProgressVisualiser_LobbyAdaptation",
                                      "CanvasInside/SafeArea/tutorialSprite", "EgtTransitionScreen" })
            { var t = lob.Find(x); if (t != null) t.gameObject.SetActive(false); }
            string pc = "CanvasInside/BottomButtonsContainer/PlayButtonWithParticle/PlayButtonPrefab/PlayButtonContainer/";
            foreach (var x in new[] { "LevelAdjuster/ExpertLevelText", "Content/TMP_levelText", "Content/TimeBonusLevelHolder", "Overlay" })
            { var t = lob.Find(pc + x); if (t != null) t.gameObject.SetActive(false); }
            uiLobbyPlay = lob.Find("CanvasInside/BottomButtonsContainer/PlayButtonWithParticle/PlayButtonPrefab/PlayButtonContainer") as RectTransform;
            // this build's top-right shows the plain pink piggy (ours); the prefab's piggy-with-timer / no-ads spine are newer
            var trb = lob.Find("CanvasInside/SafeArea/TopRightButtons"); if (trb != null) trb.gameObject.SetActive(false);
            // the map holder is scrolled by the original script so the current level sits above the Play button
            var mapAnim = lob.Find("CanvasInside/Levels_Map_Holder")?.GetComponent<Animator>();
            if (mapAnim != null) mapAnim.enabled = false;            // StreakLobbyMap (streak scroll) would reset the position
            var mapRoot = lob.Find("CanvasInside/Levels_Map_Holder/Levels_Map_Containers_Root") as RectTransform;
            if (mapRoot != null) mapRoot.anchoredPosition += new Vector2(0f, 11f);      // lobby_static2.png: node labels at y 247 / 516 / 777 / 1063
            for (int i = 0; i < 5; i++)
            {
                var c = lob.Find(MapNodes + (i + 1));
                if (c == null) continue;
                if (i == 0) c.localScale = Vector3.one * 1.12f;                    // current level: bigger (real 16 vs 17)
                if (i >= 3)                                                        // real: the far node (20) is dimmed
                {
                    var mh = c.Find("Jelly_Lobby_Level_Map_Preview_Prefab_Revamp/Animator_Controller/ArtHolder/Level_Inactive_Mask_Holder");
                    if (mh != null) { mh.gameObject.SetActive(true); var mr = mh.Find("Level_Mask_Regular"); if (mr != null) mr.gameObject.SetActive(true); }
                }
                var nodeAnim = c.GetComponentInChildren<Animator>(); if (nodeAnim != null) nodeAnim.enabled = false;   // state script not cloned
                var pbh = c.Find("Jelly_Lobby_Level_Map_Preview_Prefab_Revamp/Animator_Controller/Progress_Bar_Holder");
                if (pbh != null)
                {
                    var bgT = pbh.Find("Progress_Bar_BG"); if (bgT != null) bgT.gameObject.SetActive(true);     // dark track
                    var fl = pbh.Find("Progress_Bar_Fill"); if (fl != null) fl.gameObject.SetActive(false);
                }
            }
            // glow behind the current level node (real: soft light-blue halo around level 17)
            var n0 = lob.Find(MapNodes + "1");
            if (n0 != null)
            {
                // outside Levels_Map_Holder (its RectMask2D would clip the halo), just behind the map, centred on the node
                var holder = lob.Find("CanvasInside/Levels_Map_Holder");
                var gl = new GameObject("CurrentGlow", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                gl.transform.SetParent(holder.parent, false);
                gl.transform.SetSiblingIndex(holder.GetSiblingIndex());
                Canvas.ForceUpdateCanvases();
                gl.transform.position = n0.position;
                var gi = gl.GetComponent<UnityEngine.UI.Image>();
                gi.sprite = S("Art/Lobby/Node_Glow"); gi.raycastTarget = false;
                gi.color = new Color(0.6f, 0.9f, 1f, 1f);
                lobbyGlow = gi;
                ((RectTransform)gl.transform).sizeDelta = new Vector2(720, 720);
                // the original's current-level effect: PS_GlowParticles on the node (rays, frame glow, sparkles); its
                // materials used the game's own shaders, so they get additive particle materials with the original textures
                StartNodeParticles(n0);
            }
            // top bar: the original JellyBustersCurrencyWithTeamsRevamp (avatar, coins, lives, settings); our top-bar
            // sprites (orders 50-55) are hidden but keep their tap areas
            foreach (var r in lobbyRoot.GetComponentsInChildren<Renderer>(true))
                if (r.sortingOrder >= 50 && r.sortingOrder <= 55) r.enabled = false;
            var tb = InstantiateUi("UI/JBTopBar", lobbyRoot, 70).transform;
            string hc = "SafeArea/Container/HorizantalContainer/";
            var sale = tb.Find(hc + "CoinVisualizer/Container/SaleButtonBadge"); if (sale != null) sale.gameObject.SetActive(false);
            // avatar: our avatar art is the whole framed picture as on BlueStacks; keep it, drop the prefab's empty frame
            var pbtn = tb.Find(hc + "ProfileButton"); if (pbtn != null) pbtn.gameObject.SetActive(false);
            foreach (var r in lobbyRoot.GetComponentsInChildren<SpriteRenderer>(true)) if (r.sprite == S("Art/Lobby/avatar")) { r.enabled = true; r.sortingOrder = 75; }
            var tbc = tb.Find("SafeArea/Container") as RectTransform;
            if (tbc != null) tbc.anchoredPosition += new Vector2(0f, 24f);      // real: pills centred at y 132 of 1600
            topCoins = tb.Find(hc + "CoinVisualizer/Container/CoinAmountText")?.GetComponent<TMPro.TextMeshProUGUI>();
            topLives = tb.Find(hc + "LifeSystemVisualizer/Container/LifeCountText")?.GetComponent<TMPro.TextMeshProUGUI>();
            topLifeTimer = tb.Find(hc + "LifeSystemVisualizer/Container/LifeCountDownText")?.GetComponent<TMPro.TextMeshProUGUI>();
            // top bar buttons (real: coin + opens the Shop, lives + opens "More Lives?", the menu opens the side menu)
            Action<string, Action> lb = (path, act) => { if (tb.Find(hc + path) is RectTransform r) lobbyUiButtons.Add(new KeyValuePair<RectTransform, Action>(r, act)); };
            lb("CoinVisualizer/Container/GetCoinButton (1)", ShowShopPopup);
            lb("LifeSystemVisualizer/Container/GetLifeButton", ShowNoLives);
            lb("SettingsButHolder", ShowMenu);
            // pink piggy and the "Level 20" (Super Booster) badge: cut from the real capture (originals are Spine animations).
            // The red "No Ads" button is a real-money offer and is not cloned.
            var rp = S("Art/Lobby/Real_Piggy");
            if (rp != null)
            {
                lobbyPiggy = MakeSprite(lobbyRoot, rp, TopRight(739, 129), (86 * 0.010375f * UiK) / rp.bounds.size.x, 72);
                piggyBase = lobbyPiggy.transform.localScale;
                var cs = S("Art/UI/Coin_1");
                if (cs != null) { piggyCoin = MakeSprite(lobbyRoot, cs, lobbyPiggy.transform.position, (26 * 0.010375f * UiK) / cs.bounds.size.x, 71); piggyCoinBase = piggyCoin.transform.localScale; }
            }
            var rb = S("Art/Lobby/Real_Level20_Badge");
            if (rb != null) { lobbyBadge = MakeSprite(lobbyRoot, rb, TopRight(810, 276), (136 * 0.010375f * UiK) / rb.bounds.size.x, 72); }
            if (rp != null) foreach (var r in lobbyRoot.GetComponentsInChildren<SpriteRenderer>(true)) if (r.sprite == rp) { var pr = r; lobbyButtons.Insert(0, new Btn { sr = pr, go = pr.gameObject, act = () => { PressSprite(pr.transform); ShowInfinityBank(); } }); }
            // red "No Ads" button under the Level 20 badge (now_state.png): opens the Ad-Free Pack offer
            var na = S("Art/Shop/Btn_NoAds");
            if (na != null) { var nb = MakeSprite(lobbyRoot, na, TopRight(812, 431), (120 * 0.010375f * UiK) / na.bounds.size.x, 72); lobbyButtons.Insert(0, new Btn { sr = nb, go = nb.gameObject, act = () => { PressSprite(nb.transform); ShowAdFree(); } }); }
            if (lobbyBadge != null) { var bd = lobbyBadge; lobbyButtons.Insert(0, new Btn { sr = bd, go = bd.gameObject, act = () => { PressSprite(bd.transform); ShowTooltip(bd.transform, "Reach level 20 to unlock"); } }); }
            foreach (var r in lobbyRoot.GetComponentsInChildren<SpriteRenderer>(true)) if (r.sprite == S("Art/Lobby/avatar")) { var ar = r; lobbyButtons.Insert(0, new Btn { sr = ar, go = ar.gameObject, act = () => { PressSprite(ar.transform); ShowEditProfile(); } }); break; }
            BuildOriginalTabBar();
            lobbyUi = lob;
            lobbyMapLevel = -1;
        }

        // ---- lobby tab bar (original NavigationItemPrefab_*_Revamp) -----------------------------------------------------
        // Each item keeps its original Lobby_Navigation_Revamp_Selection_Animator; we play its states like the original
        // navigation script: Off_to_On (0.233 s: tab widens at once, icon jumps up past its spot and settles, label pops in,
        // highlight grows), On_to_Off (0.083 s), On_to_On (0.2 s dip when the active tab is tapped again). The clips drive
        // the item's LayoutElement.flexibleWidth (1 / 1.8); the original lays the bar out with those weights, so do we:
        // 1.8 / 5.8 of 900 px = 279 px active, 155 px others (lobby_static2.png).
        static readonly string[] NavNames = { "Cards", "Store", "Home", "Leaderboard", "Teams" };
        readonly RectTransform[] navRoots = new RectTransform[5];
        readonly Animator[] navAnims = new Animator[5];
        readonly UnityEngine.UI.LayoutElement[] navFlex = new UnityEngine.UI.LayoutElement[5];
        int activeTab = 2, prevTab = 2;
        float tabSwitchT = -10f;
        // page slide measured frame by frame on tab30.mp4 (Home -> Leaderboard, 54 fps): remaining distance vs time
        const float TabAnim = 0.39f;
        static AnimationCurve tabSlide;
        static float TabSlideLeft(float t)
        {
            if (tabSlide == null)
            {
                float[] ts = { 0f, 0.009f, 0.043f, 0.060f, 0.076f, 0.093f, 0.110f, 0.128f, 0.146f, 0.162f, 0.182f, 0.198f, 0.213f, 0.229f, 0.244f, 0.260f, 0.277f, 0.300f, 0.327f, 0.343f, 0.364f, 0.39f };
                float[] vs = { 1f, 0.933f, 0.529f, 0.408f, 0.354f, 0.306f, 0.262f, 0.222f, 0.188f, 0.156f, 0.128f, 0.104f, 0.083f, 0.066f, 0.050f, 0.038f, 0.027f, 0.015f, 0.007f, 0.003f, 0.001f, 0f };
                var ks = new Keyframe[ts.Length];
                for (int i = 0; i < ts.Length; i++) ks[i] = new Keyframe(ts[i], vs[i]);
                tabSlide = new AnimationCurve(ks);
                for (int i = 0; i < ts.Length; i++) tabSlide.SmoothTangents(i, 0f);
            }
            return t >= TabAnim ? 0f : Mathf.Clamp01(tabSlide.Evaluate(t));
        }
        const float NavK = 2436f / 1600f;                 // canvas units per capture pixel
        const string NavClip = "Lobby_Navigation_Revamp_Selection_";
        readonly Color[] navLabelColor = new Color[5];
        readonly Vector3[,] navIconSet = new Vector3[5, 2];
        // Icon art draws 0.805x the size of ours inside the same rect (trophy 88 / 130 px real vs 109 / 162 px ours,
        // inactive / active, tab30.mp4) while the clip positions match, so the icon is scaled about its centre after the
        // clip is applied. The clip's purple m_fontColor is the label outline colour in the original's own text material;
        // with our baked TMP materials it would tint the face, so the prefab's colour is put back.
        const float NavIconK = 0.805f;
        const float NavHomeIconK = 0.86f;   // the active Home art is a little larger (152 px wide real vs 143 at 0.805, lobby_static2.png)
        void FixNavAfterAnimators()
        {
            for (int i = 0; i < 5; i++)
            {
                var rt = navRoots[i]; if (rt == null || !rt.gameObject.activeInHierarchy) continue;
                for (int k = 0; k < 2; k++)
                {
                    var ic = rt.Find(k == 0 ? "Icon" : "Icon_Frame"); if (ic == null) continue;
                    // static (zero-length) states don't rewrite the scale every update: rescale only a value the clip just wrote
                    if (ic.localScale != navIconSet[i, k]) { ic.localScale *= (k == 0 && i == 2 ? NavHomeIconK : NavIconK); navIconSet[i, k] = ic.localScale; }
                }
                var lbl = rt.Find("IconName"); var lt = lbl != null ? lbl.GetComponent<TMPro.TextMeshProUGUI>() : null;
                if (lt != null) lt.color = navLabelColor[i];
            }
        }

        void BuildOriginalTabBar()
        {
            foreach (var r in lobbyRoot.GetComponentsInChildren<Renderer>(true))
                if (r.sortingOrder >= 60 && r.sortingOrder <= 64) r.enabled = false;            // our sprite tab bar
            for (int i = 0; i < 5; i++)
            {
                var root = InstantiateUi("UI/Nav_" + NavNames[i], lobbyRoot, 80).transform;
                var rt = (RectTransform)root;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
                rt.pivot = new Vector2(0f, 0f);
                var sale = root.Find("StoreSaleNavigation"); if (sale != null) sale.gameObject.SetActive(false);
                if (i == 1) SetDeepText(root, "IconName", "Shop");        // real label (shop_open.mp4)
                navRoots[i] = rt;
                navFlex[i] = root.GetComponent<UnityEngine.UI.LayoutElement>();
                navAnims[i] = root.GetComponent<Animator>();
                var lbl = root.Find("IconName"); var lt = lbl != null ? lbl.GetComponent<TMPro.TextMeshProUGUI>() : null;
                navLabelColor[i] = lt != null ? lt.color : Color.white;
                PlayAnim(navAnims[i], NavClip + (i == activeTab ? "On" : "Off"), 0f);
                int idx = i;
                lobbyUiButtons.Add(new KeyValuePair<RectTransform, Action>(rt, () => OnTabPressed(idx)));
            }
            FixNavAfterAnimators();
            LayoutTabs();
        }

        void LayoutTabs()
        {
            float sum = 0f;
            var f = new float[5];
            for (int i = 0; i < 5; i++) { f[i] = navFlex[i] != null && navFlex[i].flexibleWidth > 0f ? navFlex[i].flexibleWidth : (i == activeTab ? 1.8f : 1f); sum += f[i]; }
            float x = 0f;
            for (int i = 0; i < 5; i++)
            {
                var rt = navRoots[i]; if (rt == null) continue;
                var cv = rt.parent as RectTransform;
                float totalPx = cv != null ? cv.rect.width / NavK : 900f;   // the canvas width in capture px (wider on tablets)
                float w = totalPx * f[i] / sum;
                rt.sizeDelta = new Vector2(w * NavK, 168f * NavK);
                rt.anchoredPosition = new Vector2(x * NavK, 0f);
                x += w;
                if (i == 3) { var sale = rt.Find("StoreSaleNavigation"); if (sale != null && sale.gameObject.activeSelf) sale.gameObject.SetActive(false); }
            }
        }

        // pages behind the tabs: Home = the map; Cards / Store = "Coming Soon!" (original AlbumsLobbyScreen art);
        // Leaderboard = the original JellyBustersLeaderboard; Teams only shows a "Coming Soon!" tooltip (real game)
        readonly Transform[] tabPages = new Transform[5];
        void OnTabPressed(int i)
        {
            if (i == 4) { ShowTooltip(navRoots[4], "Coming Soon!"); return; }
            if (i == activeTab) { PlayAnim(navAnims[i], NavClip + "On_to_On", 0.2f); return; }
            PlayAnim(navAnims[activeTab], NavClip + "On_to_Off", 0.0834f);
            PlayAnim(navAnims[i], NavClip + "Off_to_On", 0.2334f);
            prevTab = activeTab; activeTab = i; tabSwitchT = Now;
            if (i != 2 && tabPages[i] == null) tabPages[i] = BuildTabPage(i);
            Play("Tap");
        }

        Transform BuildTabPage(int i)
        {
            Transform page;
            if (i == 1)
            {
                page = InstantiateUi("UI/StoreScreen", lobbyRoot, 76).transform;
                BuildShop(page, false, true);
                return page;
            }
            if (i == 3)
            {
                page = InstantiateUi("UI/Leaderboard", lobbyRoot, 76).transform;
                LayoutLeaderboard(page);
            }
            else
            {
                page = InstantiateUi("UI/ComingSoon", lobbyRoot, 76).transform;
                foreach (var t in page.GetComponentsInChildren<Transform>(true)) if (t.name == "ComingSoonText") t.gameObject.SetActive(true);
                var bg = new GameObject("PageBG", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                bg.transform.SetParent(page, false); bg.transform.SetAsFirstSibling();
                var bgr = (RectTransform)bg.transform; bgr.anchorMin = Vector2.zero; bgr.anchorMax = Vector2.one; bgr.offsetMin = bgr.offsetMax = Vector2.zero;
                bg.GetComponent<UnityEngine.UI.Image>().color = new Color(27 / 255f, 54 / 255f, 110 / 255f);   // real 27,54,110
            }
            return page;
        }

        // ---- Leaderboard page (original JellyBustersLeaderboard). Its vertical layout, the OSA list and the data were code
        // in the original (stripped); the pieces are placed from tab_leaderboard.png (BlueStacks, 900 x 1600, World tab).
        // The real list is online data; here it is a fixed local table with the game's own avatars (no real players' names
        // or photos). Measured: SafeArea content 1.07x our canvas scale; podium 400-880 px; rows centred at 990 / 1163 /
        // 1337 px (pitch 173.5), cards 860 px wide.
        static readonly string[] LbNames = { "Maya", "Leo", "Sofia", "Omar", "Chen", "Lucas", "Ava", "Noah", "Zara", "Ivan" };
        static readonly int[] LbLevels = { 4998, 4998, 4998, 4996, 4991, 4987, 4980, 4977, 4969, 4962 };
        Transform lbPage; int lbRegion = 1;     // 0 Friends, 1 World, 2 Country, 3 Teams
        const float LbK = 1.07f;
        float LbU(float px) { return px * (2436f / 1600f) / LbK; }            // capture px -> SafeArea units

        Sprite LbAvatar(int i)
        {
            // inner picture of the Edit Profile tiles (cut from the real popup), without their white frame
            var t = S("Art/Avatars/Real_Avatar_" + (2 + i % 10));
            if (t == null) return S("Art/Lobby/avatar");
            var r = t.rect; const float inset = 9f;
            return Sprite.Create(t.texture, new Rect(r.x + inset, r.y + inset, r.width - 2 * inset, Mathf.Min(r.height, r.width) - 2 * inset), new Vector2(0.5f, 0.5f), 100f);
        }

        void LbSetAvatar(Transform avatar, Sprite pic)
        {
            if (avatar == null) return;
            var bg = avatar.Find("Background"); if (bg != null) bg.gameObject.SetActive(false);
            var img = FindDeep(avatar, "ProfileImage");
            if (img == null) { var mk = avatar.Find("Mask"); if (mk != null) { img = new GameObject("ProfileImage", typeof(RectTransform)).transform; img.SetParent(mk, false); ((RectTransform)img).sizeDelta = new Vector2(139.6f, 139.6f); } }
            if (img != null) { var im = img.GetComponent<UnityEngine.UI.Image>() ?? img.gameObject.AddComponent<UnityEngine.UI.Image>(); im.sprite = pic; im.color = Color.white; im.raycastTarget = false; img.gameObject.SetActive(true); }
            var fc = avatar.Find("AvatarFrameContainer");
            if (fc != null && fc.Find("Frame") == null)
            {
                var f = new GameObject("Frame", typeof(RectTransform)).transform; f.SetParent(fc, false);
                var fr = (RectTransform)f; fr.anchorMin = fr.anchorMax = new Vector2(0.5f, 0.5f); fr.sizeDelta = new Vector2(166f, 171f); fr.anchoredPosition = new Vector2(0f, 7f);
                var fi = f.gameObject.AddComponent<UnityEngine.UI.Image>(); fi.sprite = S("Art/Leaderboard/DefaultBlueFrame"); fi.raycastTarget = false;
            }
        }

        void LayoutLeaderboard(Transform page)
        {
            lbPage = page;
            // the page Animator sets the original's laid-out rects (podium, region bar) once; then it is stopped so the
            // placement below sticks (its other states are online/offline/Facebook toggles we don't use)
            foreach (var an in page.GetComponentsInChildren<Animator>(true)) { an.Update(0f); an.enabled = false; }
            var safe = (RectTransform)FindDeep(page, "SafeArea");
            safe.pivot = new Vector2(0.5f, 1f); safe.offsetMin = safe.offsetMax = Vector2.zero; safe.localScale = Vector3.one * LbK;
            FindDeep(page, "Header ").gameObject.SetActive(true);
            var hold = (RectTransform)FindDeep(page, "LayoutHolder"); hold.gameObject.SetActive(true);
            FindDeep(page, "OfflineInfo").gameObject.SetActive(false);
            foreach (var n in new[] { "InviteFriendsTabHolder", "TeamsButtonsTab", "RegionLayoutHolder_Default", "TeamsList", "TopBottomButtons", "ZenMasterLeaderboardTeamCardPrefab", "NativeRibbonTail" })
            { var t = FindDeep(page, n); if (t != null) t.gameObject.SetActive(false); }
            FindDeep(page, "RegionLayoutHolder_Friends").gameObject.SetActive(true);
            var title = FindDeep(page, "LeaderBoard"); var ttm = title != null ? title.GetComponent<TMPro.TextMeshProUGUI>() : null;
            if (ttm != null) { ttm.text = "Leaderboard"; ttm.alpha = 1f; ttm.enabled = true; }

            // LayoutHolder carries the original's own 1.141 scale: capture px -> its units
            float uH = (2436f / 1600f) / (LbK * hold.localScale.y);
            float holdTopPx = 355f * LbK / (2436f / 1600f);
            // podium: the original layout puts it at 400 px; real bottom edge 880 px (ours was 55 px short), places 80 px lower
            // LayoutHolder stacks its children with a VerticalLayoutGroup: grow the podium's LayoutElement, the list follows
            var pod = (RectTransform)FindDeep(page, "LeaderboardPodium");
            var ple = pod.GetComponent<UnityEngine.UI.LayoutElement>() ?? pod.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            float h = 480f * uH;                  // real podium 400-880 px (the original layout gave 531 units = 425 px)
            ple.minHeight = ple.preferredHeight = h;
            var podC = FindDeep(pod, "PodiumContent");
            foreach (Transform c in podC)
                if (c is RectTransform cr) cr.anchoredPosition += new Vector2(0f, -(c.name == "Landscape" ? 28f : 82f) * uH + 27.5f * uH);   // +27.5: the taller rect moved the centre down
            int[] order = { 0, 1, 2 };
            for (int k = 0; k < 3; k++)
            {
                var pl = FindDeep(podC, "Place_" + (k + 1));
                LbSetAvatar(FindDeep(pl, "ProfileAvatar"), LbAvatar(order[k]));
                var nm = FindDeep(pl, "PlayerName"); var nt = nm != null ? nm.GetComponent<TMPro.TextMeshProUGUI>() : null;
                if (nt != null) nt.text = LbNames[order[k]];
            }

            lbTmpl = FindDeep(view_(page), "ZenMasterLeaguePlayerCardPrefab");
            lbUH = uH;
            // list area (lb_scroll.mp4): from the podium's bottom edge down to the tab bar; rows scroll under the podium and
            // are clipped there. Placed in LbRegion once the layout (Invite banner on Friends) has settled.
            var view = (RectTransform)view_(page);
            (view.GetComponent<UnityEngine.UI.LayoutElement>() ?? view.gameObject.AddComponent<UnityEngine.UI.LayoutElement>()).ignoreLayout = true;
            if (view.GetComponent<UnityEngine.UI.RectMask2D>() == null) view.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            foreach (Transform c in view) if (c.name == "OSA" || c.name == "Leaderboard_ListBackdrop") c.gameObject.SetActive(false);
            var content = new GameObject("ListContent", typeof(RectTransform)).transform as RectTransform;
            content.SetParent(view, false);
            content.anchorMin = new Vector2(0f, 1f); content.anchorMax = new Vector2(1f, 1f); content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero; content.sizeDelta = new Vector2(0f, 10f);
            content.SetAsFirstSibling();
            lbContent = content;
            var tbb = FindDeep(view, "TopBottomButtons"); if (tbb != null) { tbb.gameObject.SetActive(true); tbb.SetAsLastSibling(); }
            lbTop = FindDeep(view, "TopButton") as RectTransform; lbBottom = FindDeep(view, "BottomButton") as RectTransform;
            if (lbTop != null) lobbyUiButtons.Add(new KeyValuePair<RectTransform, Action>(lbTop, () => { if (activeTab == 3 && lbScroll != null) { PressAnim(lbTop); lbScroll.target = 0f; lbScroll.vel = 0f; } }));
            if (lbBottom != null) lobbyUiButtons.Add(new KeyValuePair<RectTransform, Action>(lbBottom, () => { if (activeTab == 3 && lbScroll != null) { PressAnim(lbBottom); lbScroll.target = lbScroll.max; lbScroll.vel = 0f; } }));
            var div = FindDeep(view, "Leaderboard_ScrollDivider"); if (div != null) div.SetAsLastSibling();
            // Friends: no Facebook panel in this build (lb_friends.png): the Invite banner, a podium with only "You", your row
            // and "Add your friends and play together!"
            var fbh = FindDeep(page, "FacebookSignButtonHolder"); if (fbh != null) fbh.gameObject.SetActive(false);
            var inv = FindDeep(FindDeep(page, "InviteFriendsTabHolder"), "InviteFriendsButton") as RectTransform;
            if (inv != null) lobbyUiButtons.Add(new KeyValuePair<RectTransform, Action>(inv, () => { if (activeTab == 3 && lbRegion == 0) { PressAnim(inv); Toast("Invite is not available in this version"); } }));
            LbRegion(1);
            // region tabs and info button (only while the Leaderboard page is shown)
            string[] tabs = { "Friends", "World", "Local", "Teams" };
            var rh = FindDeep(page, "RegionLayoutHolder_Friends");
            for (int k = 0; k < 4; k++)
            {
                int kk = k; var tb = rh.Find(tabs[k]) as RectTransform;
                lobbyUiButtons.Add(new KeyValuePair<RectTransform, Action>(tb, () => { if (activeTab == 3) { if (kk != 3) PressAnim(tb); LbRegion(kk); } }));
            }
            var info = FindDeep(page, "InfoButton") as RectTransform;
            if (info != null) lobbyUiButtons.Add(new KeyValuePair<RectTransform, Action>(info, () => { if (activeTab == 3) { PressAnim(info); Toast("Complete levels to climb the leaderboard"); } }));
        }
        static Transform view_(Transform page) { return FindDeep(page, "LeaderBoardView"); }
        Transform lbTmpl; RectTransform lbContent, lbTop, lbBottom; float lbUH; Scroller lbScroll; RectTransform lbYouRow, lbFriendsText;

        // local tables (invented names; the real board is online data). World: everyone near the level cap; Country: a smaller
        // pool, you pinned at 273 like the capture. Some players show a team on a second line, a few have the gold name.
        static readonly string[] LbWorld = { "Maya", "Leo", "Sofia", "Omar", "Chen", "Lucas", "Ava", "Noah", "Zara", "Ivan", "Mila", "Ethan", "Nora", "Kai", "Luna", "Hugo", "Iris", "Felix", "Rosa", "Theo", "Yara", "Max", "Elif", "Sam", "Lea", "Arjun", "Nina", "Paul", "Hana", "Dev" };
        static readonly string[] LbCountry = { "Rania", "Bilal", "Sana", "Hamza", "Ayesha", "Usman", "Zoya", "Faris", "Mahnoor", "Danish", "Hiba", "Saad", "Iqra", "Talha", "Maryam", "Ali", "Noor", "Rehan", "Fatima", "Asad" };
        static readonly string[] LbTeams = { "", "", "", "", "Jelly Squad", "", "Cube Crew", "Belt Bros", "", "", "Jelly Squad", "", "", "Sweet Team", "", "", "Cube Crew", "", "", "" };

        int LbLevel(int region, int rank) { return region == 1 ? Mathf.Max(1, 4998 - (rank > 3 ? 399 + (rank - 4) * 7 : 0)) : Mathf.Max(1, 1753 - (rank - 1) * 8 - (rank > 1 ? 0 : 0)); }

        Sprite LbYouAvatar()
        {
            var t = S("Art/Avatars/Real_Avatar_1");       // your current avatar (the selected tile), its picture only
            if (t == null) return S("Art/Lobby/avatar");
            var r = t.rect; const float inset = 15f;
            return Sprite.Create(t.texture, new Rect(r.x + inset, r.yMax - inset - (r.width - 2 * inset), r.width - 2 * inset, r.width - 2 * inset), new Vector2(0.5f, 0.5f), 100f);
        }

        RectTransform LbRow(Transform parent, int rank, string name, int level, Sprite pic, bool you, string team = "", bool gold = false)
        {
            var row = Instantiate(lbTmpl.gameObject, parent, false).transform as RectTransform;
            row.name = "Row_" + rank; row.gameObject.SetActive(true);
            foreach (var an in row.GetComponentsInChildren<Animator>(true)) { an.Update(0f); an.enabled = false; }   // card state clips resize the card
            (row.GetComponent<UnityEngine.UI.LayoutElement>() ?? row.gameObject.AddComponent<UnityEngine.UI.LayoutElement>()).ignoreLayout = true;
            row.sizeDelta = new Vector2(1073f, 200f);
            row.anchorMin = row.anchorMax = new Vector2(0.5f, 1f); row.pivot = new Vector2(0.5f, 0.5f);
            // your row: the green player card (lb_country.png)
            var dbg = FindDeep(row, "DefaultCardBackground"); var pbg = FindDeep(row, "PlayerCardBackground");
            if (dbg != null) dbg.gameObject.SetActive(!you); if (pbg != null) pbg.gameObject.SetActive(you);
            var medal = FindDeep(FindDeep(row, "RankDisplayer"), "BackGround");
            if (medal != null)
            {
                medal.gameObject.SetActive(rank <= 3);
                if (rank <= 3) medal.GetComponent<UnityEngine.UI.Image>().sprite = S("Art/Leaderboard/" + (rank == 1 ? "MedalGold" : rank == 2 ? "MedalSilver" : "MedalBronze"));
            }
            SetDeepText(row, "RankText", rank.ToString());
            var rt = FindDeep(row, "RankText"); if (rt != null && (rank > 3 || you)) { var tm = rt.GetComponent<TMPro.TextMeshProUGUI>(); tm.color = you ? Color.white : new Color(0.094f, 0.063f, 0.533f); }
            var pn = FindDeep(row, "PlayerNameRegular"); var pz = FindDeep(row, "PlayerNameZenPass");
            if (gold && pz != null) { pz.gameObject.SetActive(true); pn.gameObject.SetActive(false); pz.GetComponent<TMPro.TextMeshProUGUI>().text = name; pn = pz; }
            else if (pn != null) { pn.GetComponent<TMPro.TextMeshProUGUI>().text = name; pn.GetComponent<TMPro.TextMeshProUGUI>().color = you ? new Color(0.06f, 0.2f, 0.02f) : new Color(0.094f, 0.063f, 0.533f); }
            var tmT = FindDeep(row, "TeamName"); bool hasTeam = !string.IsNullOrEmpty(team);
            if (tmT != null) { tmT.gameObject.SetActive(hasTeam); if (hasTeam) tmT.GetComponent<TMPro.TextMeshProUGUI>().text = team; }
            if (pn != null) { var pr = (RectTransform)pn; pr.anchoredPosition = new Vector2(pr.anchoredPosition.x - 75f * lbUH, hasTeam ? 30f : 0f); }
            if (tmT != null && hasTeam) { var tr = (RectTransform)tmT; tr.anchoredPosition = new Vector2(tr.anchoredPosition.x - 75f * lbUH, tr.anchoredPosition.y); }
            SetDeepText(row, "Level_Text", "Level");
            SetDeepText(FindDeep(row, "CollectableContainer"), "CollectedAmountText", level.ToString());
            LbSetAvatar(FindDeep(row, "ProfileAvatar"), pic);
            return row;
        }

        void LbPlaceView()
        {
            // the list area: from the podium's bottom to the top of the tab bar (in LayoutHolder's own units)
            var hold = (RectTransform)FindDeep(lbPage, "LayoutHolder");
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(hold);
            var pod = (RectTransform)FindDeep(lbPage, "LeaderboardPodium");
            var view = (RectTransform)view_(lbPage);
            var c = new Vector3[4]; pod.GetWorldCorners(c);
            float podBottom = hold.InverseTransformPoint(c[0]).y;
            float navTop = podBottom - 550f * lbUH;
            if (navRoots[0] != null) { navRoots[0].GetWorldCorners(c); navTop = hold.InverseTransformPoint(c[1]).y - 10f * lbUH; }
            view.anchorMin = view.anchorMax = new Vector2(0.5f, 0.5f); view.pivot = new Vector2(0.5f, 1f);
            view.sizeDelta = new Vector2(1125f, Mathf.Max(100f, podBottom - navTop));
            view.anchoredPosition = new Vector2(0f, podBottom - hold.rect.center.y);
        }

        void LbFill(int region)
        {
            foreach (Transform t in lbContent) Destroy(t.gameObject);
            if (lbYouRow != null) { Destroy(lbYouRow.gameObject); lbYouRow = null; }
            float pitch = 173.5f * lbUH, first = 110f * lbUH;
            var view = (RectTransform)view_(lbPage);
            int n = 0;
            if (region == 0)
            {
                var r = LbRow(lbContent, 1, "You", Mathf.Max(1, levelNum - 1), LbYouAvatar(), true);
                r.anchoredPosition = new Vector2(0f, -first); n = 1;
                if (lbFriendsText == null)
                {
                    var src = FindDeep(lbPage, "PlayWIthFriendsText");
                    if (src != null) { lbFriendsText = (RectTransform)Instantiate(src.gameObject).transform; lbFriendsText.name = "FriendsText"; }
                }
                if (lbFriendsText != null)
                {
                    lbFriendsText.SetParent(lbContent, false); lbFriendsText.gameObject.SetActive(true);
                    lbFriendsText.anchorMin = lbFriendsText.anchorMax = new Vector2(0.5f, 1f); lbFriendsText.pivot = new Vector2(0.5f, 0.5f);
                    lbFriendsText.anchoredPosition = new Vector2(0f, -first - 220f * lbUH);
                    foreach (Transform ch in lbFriendsText) ch.gameObject.SetActive(false);
                }
            }
            else
            {
                var names = region == 1 ? LbWorld : LbCountry;
                n = names.Length;
                for (int i = 0; i < n; i++)
                {
                    string team = region == 1 && i < LbTeams.Length ? LbTeams[i] : "";
                    bool gold = region == 2 && i == 0 || region == 1 && (i == 3 || i == 6);
                    var r = LbRow(lbContent, i + 1, names[i], LbLevel(region, i + 1), LbAvatar(i), false, team, gold);
                    r.anchoredPosition = new Vector2(0f, -first - pitch * i);
                }
                if (region == 2)
                {
                    // your own row stays pinned at the bottom of the list (rank 273, lb_country.png)
                    lbYouRow = LbRow(view, 273, "You", Mathf.Max(1, levelNum - 1), LbYouAvatar(), true);
                    lbYouRow.anchorMin = lbYouRow.anchorMax = new Vector2(0.5f, 0f);
                    lbYouRow.anchoredPosition = new Vector2(0f, pitch * 0.5f + 8f * lbUH);
                    lbYouRow.SetSiblingIndex(lbContent.GetSiblingIndex() + 1);
                }
            }
            float contentH = first + pitch * (n - 1) + pitch * 0.6f + (region == 2 ? pitch : 0f);
            lbContent.anchoredPosition = Vector2.zero;
            lbScroll = null;
            lbScroll = AddScroller(view, lbContent, region == 0 ? 0f : contentH - view.rect.height, LbScrollButtons);
            LbScrollButtons();
        }

        void LbScrollButtons()
        {
            if (lbScroll == null) return;
            if (lbTop != null) lbTop.gameObject.SetActive(lbScroll.max > 0f && lbScroll.pos > 20f);
            if (lbBottom != null) lbBottom.gameObject.SetActive(lbScroll.max > 0f && lbScroll.pos < lbScroll.max - 20f);
        }

        void LbRegion(int k)
        {
            if (lbPage == null) return;
            if (k == 3)
            {
                // Teams is not live in this build: "Coming soon" floats up over the list and fades (lb_teams_tap.mp4)
                var vw = (RectTransform)view_(lbPage); var c = new Vector3[4]; vw.GetWorldCorners(c);
                FloatText("Coming soon", new Vector3((c[0].x + c[2].x) * 0.5f - 0.6f, c[1].y - 1.7f, 0f));
                return;
            }
            lbRegion = k;
            string[] tabs = { "Friends", "World", "Local", "Teams" };
            var rh = FindDeep(lbPage, "RegionLayoutHolder_Friends");
            // the selected tab: Active art and the white-faced label; the others Passive with the navy label
            var onLbl = FindDeep(rh.Find("Friends"), "TabName").GetComponent<TMPro.TextMeshProUGUI>();
            var offLbl = FindDeep(rh.Find("World"), "TabName").GetComponent<TMPro.TextMeshProUGUI>();
            if (lbOnMat == null) { lbOnMat = onLbl.fontSharedMaterial; lbOnCol = onLbl.color; lbOffMat = offLbl.fontSharedMaterial; lbOffCol = offLbl.color; }
            for (int i = 0; i < 4; i++)
            {
                var tb = rh.Find(tabs[i]); bool on = i == k;
                tb.Find("Active").gameObject.SetActive(on); tb.Find("Passive").gameObject.SetActive(!on);
                var tm = FindDeep(tb, "TabName").GetComponent<TMPro.TextMeshProUGUI>();
                tm.fontSharedMaterial = on ? lbOnMat : lbOffMat; tm.color = on ? lbOnCol : lbOffCol;
            }
            bool friends = k == 0;
            FindDeep(lbPage, "FriendsInfoHolder").gameObject.SetActive(false);
            FindDeep(lbPage, "InviteFriendsTabHolder").gameObject.SetActive(friends);
            // podium: the top three, or only you on Friends (empty plates on the other two pillars)
            var podC = FindDeep(lbPage, "PodiumContent");
            for (int p = 0; p < 3; p++)
            {
                var pl = FindDeep(podC, "Place_" + (p + 1));
                var holder = FindDeep(pl, "ProfileAvatarHolder"); var nm = FindDeep(pl, "PlayerName");
                bool show = !friends || p == 0;
                if (holder != null) holder.gameObject.SetActive(show);
                string[] names = k == 2 ? LbCountry : LbWorld;
                if (show) LbSetAvatar(FindDeep(pl, "ProfileAvatar"), friends ? LbYouAvatar() : LbAvatar(p));
                if (nm != null) nm.GetComponent<TMPro.TextMeshProUGUI>().text = friends ? (p == 0 ? "You" : "") : names[p];
            }
            LbPlaceView();
            LbFill(k);
        }

        // white outlined text that floats up and fades (real "Coming soon" on the locked Teams tab)
        class FloatTextFx { public Label l; public Transform t; public Vector3 from; public float t0; }
        readonly List<FloatTextFx> floatTexts = new List<FloatTextFx>();
        void FloatText(string text, Vector3 at)
        {
            var l = MakeOutlinedLabel(CurrentScreen == GameScreen.Game ? uiRoot : lobbyRoot, text, 0.07f, 92, at);
            floatTexts.Add(new FloatTextFx { l = l, t = l.main.transform.parent, from = at, t0 = Now });
        }
        void UpdateFloatTexts()
        {
            for (int i = floatTexts.Count - 1; i >= 0; i--)
            {
                var f = floatTexts[i]; float u = (Now - f.t0) / 1.6f;
                if (f.t == null || u >= 1f) { if (f.t != null) Kill(f.t.gameObject); floatTexts.RemoveAt(i); continue; }
                f.t.position = f.from + new Vector3(0f, 1.1f * u, 0f);
                f.l.SetColor(new Color(1f, 1f, 1f, u < 0.7f ? 1f : 1f - (u - 0.7f) / 0.3f));
            }
        }
        Material lbOnMat, lbOffMat; Color lbOnCol, lbOffCol;

        void UpdateTabs()
        {
            if (navRoots[0] == null) return;
            float t = Mathf.Clamp01((Now - tabSwitchT) / TabAnim);
            LayoutTabs();
            float e = 1f - TabSlideLeft(Now - tabSwitchT);
            float w = cam.orthographicSize * 2f * cam.aspect;
            for (int i = 0; i < 5; i++)
            {
                var pg = tabPages[i]; if (pg == null) continue;
                float off;                                        // page position in screen widths
                if (i == activeTab) off = (i > prevTab ? 1f : -1f) * (1f - e);
                else if (i == prevTab && t < 1f) off = (i > activeTab ? 1f : -1f) * e;
                else { pg.gameObject.SetActive(false); continue; }
                pg.gameObject.SetActive(true);
                pg.parent.position = new Vector3(cam.transform.position.x + off * w, cam.transform.position.y, 0f);
            }
            bool home = activeTab == 2 || t < 1f && prevTab == 2;
            if (lobbyUi != null) lobbyUi.gameObject.SetActive(home);
        }

        GameObject nodeFx;
        const float NodeFxScale = 1f;
        void StartNodeParticles(Transform node)
        {
            Transform ps = null;
            foreach (var t in node.GetComponentsInChildren<Transform>(true)) if (t.name == "PS_GlowParticles") { ps = t; break; }
            if (ps == null) return;
            var cv = node.GetComponentInParent<Canvas>();
            int order = cv != null ? cv.sortingOrder : 0;
            foreach (var p in ps.GetComponentsInChildren<ParticleSystem>(true))
            {
                var r = p.GetComponent<ParticleSystemRenderer>(); if (r == null) continue;
                string m = p.name == "PS_Rays" ? "PS_Rays_Mat" : p.name == "PS_Frame" ? "PS_Frame_Mat" : "PS_Sparkles_Mat";
                r.sharedMaterial = Resources.Load<Material>("Art/Lobby/PS/" + m);
                r.sortingLayerID = 0;                                                  // original sorting layer ids don't exist here
                r.sortingOrder = order + (p.name == "PS_SparklesBurst_1" ? 2 : -1);   // rays / frame behind the card, sparkles over it
                if (p.name == "PS_Frame") p.transform.localScale = Vector3.one * 1.24f;   // halo reaches ~40 px past the card (now_state.png)
                if (p.name == "PS_Rays") p.transform.localScale = Vector3.one * 4.6f;     // rays stream out past the card edges
                var main = p.main; main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            }
            // the original's UIParticle component (stripped) rendered them at canvas scale x its own factor: undo the canvas
            // scale so particle sizes are in world units
            float ls = ps.parent.lossyScale.x;
            if (ls > 1e-6f) ps.localScale = Vector3.one * (NodeFxScale / ls);
            foreach (var r in ps.GetComponentsInChildren<ParticleSystemRenderer>(true)) r.enabled = r.name != "PS_GlowParticles";
            ps.gameObject.SetActive(true);
            foreach (var p in ps.GetComponentsInChildren<ParticleSystem>(true)) p.Play(true);
            nodeFx = ps.gameObject;
            if (lobbyGlow != null) lobbyGlow.enabled = false;
        }

        // ---- Shop and in-app offers (real-money screens: cloned for looks, purchases are not available) ---------------------
        // Frame: the original StoreScreen (header with coins, Close for the popup version). Cards, coin grid, More button and
        // the Ad-Free / Infinity Bank popups are cut from the BlueStacks captures (tools/cut_shop.py), laid out as measured:
        // list from y 190 px, first card top +15 px, card pitch 354 px, coin grid 360 px under the Master card.
        static readonly string[] ShopCards = { "Card_Welcome", "Card_Boost", "Card_Power", "Card_Mega", "Card_Ultra", "Card_Master" };
        static readonly float[] ShopCardInset = { 15f, 8f, 8f, 8f, 14f, 8f };     // crop top above each card's frame
        Transform shopPopupRoot;

        float ShopU(RectTransform canvas) { return Mathf.Min(canvas.rect.width / 900f, canvas.rect.height / 1600f); }

        RectTransform ShopImage(Transform parent, string sprite, float topPx, float u)
        {
            var sp = S("Art/Shop/" + sprite); if (sp == null) return null;
            var go = new GameObject(sprite, typeof(RectTransform)); var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f); rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(sp.rect.width, sp.rect.height) * u;
            rt.anchoredPosition = new Vector2(0f, -topPx * u);
            var im = go.AddComponent<UnityEngine.UI.Image>(); im.sprite = sp; im.raycastTarget = false;
            return rt;
        }

        void ShopBuy() { Toast("Purchases are not available in this version"); }

        void BuildShop(Transform page, bool popup, bool full)
        {
            var canvas = (RectTransform)page.parent;
            float u = ShopU(canvas);
            foreach (var n in new[] { "StoreController", "Background_Popup", "TopPanelWithoutSaleRectTransform", "TopPanelWithSaleRectTransform" }) { var t = FindDeep(page, n); if (t != null) t.gameObject.SetActive(false); }
            foreach (var t in page.GetComponentsInChildren<Transform>(true)) if (t.name == "container" || (t.name == "Container" && t.parent != null && t.parent.name == "Container")) t.gameObject.SetActive(false);
            var bg = FindDeep(page, "Background_Navigation"); var bgi = bg != null ? bg.GetComponent<UnityEngine.UI.Image>() : null;
            if (bgi != null) bgi.color = popup ? new Color(0f, 0.004f, 0.02f, 0.85f) : new Color(9 / 255f, 37 / 255f, 93 / 255f);
            SetDeepText(page, "CoinAmountText", coins.ToString("N0"));
            var close = FindDeep(page, "Close"); if (close != null) close.gameObject.SetActive(popup);
            if (popup && close != null) UiButtonT(close, ClearPopup);
            // scrolling list under the header
            var view = new GameObject("ShopView", typeof(RectTransform)).transform as RectTransform;
            view.SetParent(page, false);
            view.anchorMin = Vector2.zero; view.anchorMax = Vector2.one;
            view.offsetMax = new Vector2(0f, -190f * u); view.offsetMin = new Vector2(0f, popup ? 0f : 168f * u);
            view.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            var top = FindDeep(page, "TopPanel"); if (top != null) top.SetAsLastSibling();
            var content = new GameObject("ShopContent", typeof(RectTransform)).transform as RectTransform;
            content.SetParent(view, false);
            content.anchorMin = new Vector2(0f, 1f); content.anchorMax = new Vector2(1f, 1f); content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero; content.sizeDelta = Vector2.zero;
            int nCards = full ? ShopCards.Length : 3;
            float y = 0f;
            for (int i = 0; i < nCards; i++)
            {
                float cardTop = 15f + 354f * i;
                var c = ShopImage(content, ShopCards[i], cardTop - ShopCardInset[i], u);
                if (c != null) ShopTap(c, popup);
                y = cardTop + 354f;
            }
            if (full)
            {
                float gridTop = 15f + 354f * 5 + 360f;
                var g = ShopImage(content, "Coin_Grid", gridTop - 10f, u);
                if (g != null) ShopTap(g, popup);
                y = gridTop + 600f;
            }
            else
            {
                var more = ShopImage(content, "Btn_More", 15f + 354f * 3 + 8f, u);
                if (more != null) UiButtonT(more, () => { var root = uiPopup; ClearPopup(); ShowShopPopup(true); });
                y = 15f + 354f * 3 + 160f;
            }
            AddScroller(view, content, Mathf.Max(0f, y * u - view.rect.height));
        }

        void ShopTap(RectTransform rt, bool popup)
        {
            if (popup) UiButtonT(rt, ShopBuy);
            else lobbyUiButtons.Add(new KeyValuePair<RectTransform, Action>(rt, () => { if (activeTab == 1) { PressAnim(rt); ShopBuy(); } }));
        }

        void ShowShopPopup() { ShowShopPopup(false); }
        void ShowShopPopup(bool full)
        {
            var root = ShowOriginalPopup("UI/StoreScreen").transform;
            Canvas.ForceUpdateCanvases();
            BuildShop(root, true, full);
            if (!full) popupOpenT = -10f;          // real: the Shop popup appears without the pop tween (pop_coinplus.mp4)
        }

        // offers cut from the real popups; close and buy areas measured on the captures (900 x 1600)
        void ShowOfferPopup(string sprite, Vector2 centrePx, Vector2 closePx, Rect buyPx)
        {
            var root = ShowOriginalPopup("UI/StoreScreen").transform;
            foreach (Transform c in root) c.gameObject.SetActive(c.name == "Background_Navigation");
            var bgi = FindDeep(root, "Background_Navigation").GetComponent<UnityEngine.UI.Image>();
            bgi.color = new Color(0f, 0.004f, 0.02f, 0.85f); bgi.raycastTarget = false;
            var canvas = (RectTransform)root.parent; float u = ShopU(canvas);
            var sp = S("Art/Shop/" + sprite); if (sp == null) return;
            var go = new GameObject("Offer", typeof(RectTransform)); var rt = (RectTransform)go.transform;
            rt.SetParent(root, false); rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(sp.rect.width, sp.rect.height) * u;
            rt.anchoredPosition = new Vector2((centrePx.x - 450f) * u, (800f - centrePx.y) * u);
            var im = go.AddComponent<UnityEngine.UI.Image>(); im.sprite = sp; im.raycastTarget = false;
            Func<Vector2, Vector2, RectTransform> hit = (c, size) =>
            {
                var h = new GameObject("Hit", typeof(RectTransform)).transform as RectTransform; h.SetParent(rt, false);
                h.anchorMin = h.anchorMax = new Vector2(0.5f, 0.5f); h.sizeDelta = size * u;
                h.anchoredPosition = new Vector2((c.x - centrePx.x) * u, (centrePx.y - c.y) * u);
                return h;
            };
            UiButtonT(hit(closePx, new Vector2(110f, 110f)), ClearPopup);
            UiButtonT(hit(buyPx.center, buyPx.size), ShopBuy);
            AnimatePopupOpen(root, "Offer");
        }
        void ShowAdFree() { ShowOfferPopup("Popup_AdFree", new Vector2(457.5f, 805f), new Vector2(768f, 258f), new Rect(275f, 1300f, 350f, 105f)); }
        void ShowInfinityBank() { ShowOfferPopup("Popup_InfinityBank", new Vector2(460f, 805f), new Vector2(750f, 291f), new Rect(225f, 1160f, 360f, 120f)); }

        TMPro.TextMeshProUGUI topCoins, topLives, topLifeTimer;
        UnityEngine.UI.Image lobbyGlow;
        // real (lobby_idle_bottom.png): the halo behind the current level breathes, ~1.3 s per cycle
        void UpdateLobbyGlow()
        {
            if (lobbyGlow == null) return;
            float p = 0.5f + 0.5f * Mathf.Sin(Now * Mathf.PI * 2f / 1.3f);
            lobbyGlow.color = new Color(0.6f, 0.9f, 1f, Mathf.Lerp(0.65f, 1f, p));
            lobbyGlow.transform.localScale = Vector3.one * Mathf.Lerp(0.96f, 1.06f, p);
        }
        void PressSprite(Transform t) { PressAnim(t); }
        // piggy idle (lobby_idle10.mp4): every 3 s a coin pops up over the slot (0.1 s), holds, sinks in (0.2 s); ~0.6 s later
        // the piggy gives a small squash (7 % wider, 3 % lower, 0.15 s)
        SpriteRenderer lobbyPiggy, piggyCoin; Vector3 piggyBase, piggyCoinBase;
        void UpdatePiggy()
        {
            if (lobbyPiggy == null || piggyCoin == null) return;
            float t = Mathf.Repeat(Now, 3f), k = 0.010375f * UiK;
            Vector3 slot = lobbyPiggy.transform.position + new Vector3(0f, 0.5f * 0.010375f * 86f * UiK * 0.45f, 0f);
            float y, sc;
            if (t < 0.1f) { float u = t / 0.1f; y = 9f * u; sc = u; }
            else if (t < 0.2f) { y = 9f; sc = 1f; }
            else if (t < 0.4f) { float u = (t - 0.2f) / 0.2f; y = 9f - 22f * u * u; sc = 1f - 0.3f * u; }
            else { y = -20f; sc = 0f; }
            piggyCoin.enabled = sc > 0.01f;
            piggyCoin.transform.position = slot + new Vector3(0f, y * k, 0f);
            piggyCoin.transform.localScale = piggyCoinBase * sc;
            float q = t > 1.0f && t < 1.15f ? Mathf.Sin((t - 1.0f) / 0.15f * Mathf.PI) : 0f;
            lobbyPiggy.transform.localScale = new Vector3(piggyBase.x * (1f + 0.07f * q), piggyBase.y * (1f - 0.03f * q), piggyBase.z);
        }
        SpriteRenderer lobbyBadge;


        int lobbyMapLevel = -1;
        readonly Dictionary<int, LevelData> previewCache = new Dictionary<int, LevelData>();
        LevelData LevelForPreview(int n)
        {
            if (previewCache.TryGetValue(n, out var d)) return d;
            d = RealLevels.Load(n);
            if (d == null)
            {
                var tex = PictureLibrary.For(n);
                if (tex != null) d = LevelGenerator.FromTexture(tex, ParamsFor(n));
            }
            previewCache[n] = d;
            return d;
        }
        void RefreshOriginalLobbyMap()
        {
            if (lobbyUi == null || lobbyMapLevel == levelNum) return;
            lobbyMapLevel = levelNum;
            for (int i = 0; i < 5; i++)
            {
                var node = lobbyUi.Find(MapNodes + (i + 1) + "/Jelly_Lobby_Level_Map_Preview_Prefab_Revamp/Animator_Controller/ArtHolder");
                if (node == null) continue;
                int n = levelNum + i;
                var lt = node.Find("Level_Text_Holder/Level_Preview_Level_Text");
                if (lt != null) lt.GetComponent<TMPro.TextMeshProUGUI>().text = n.ToString();
                var img = node.Find("Level_Preview_Image_Holder/Level_Preview_Image");
                // preview = the level's own cell grid (real file, or the generated level the player will actually get)
                var real = LevelForPreview(n);
                if (img != null && real != null)
                {
                    var tex = RealLevels.Preview(real);
                    var im = img.GetComponent<UnityEngine.UI.Image>();
                    im.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    im.preserveAspect = true;
                }
            }
        }

        // a small point-sampled copy of the picture, like the pixel-art previews on the real level path
        static Texture2D PixelThumb(Texture2D src, int cols)
        {
            int w = Mathf.Clamp(cols, 8, 40);
            int h = Mathf.Max(1, Mathf.RoundToInt(w * (float)src.height / src.width));
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    t.SetPixel(x, y, src.GetPixelBilinear((x + 0.5f) / w, (y + 0.5f) / h));
            t.Apply();
            t.filterMode = FilterMode.Point;
            return t;
        }

        // vertical level path: the current level at the bottom (big), the next three above it
        void BuildLobbyPath()
        {
            for (int i = lobbyPathRoot.childCount - 1; i >= 0; i--) Kill(lobbyPathRoot.GetChild(i).gameObject);
            lobbyPathLevel = levelNum;
            float[] py = { 1000f, 727f, 465f, 197f };
            float[] sc = { 1.2f, 1f, 1f, 1f };
            for (int k = 3; k >= 0; k--)
            {
                int n = levelNum + k;
                Vector3 c = Px(450, py[k]);
                float s = sc[k];
                if (k < 3)
                {
                    // dark connector to the next card
                    var cn = MakeSprite(lobbyPathRoot, whiteSprite, (c + Px(450, py[k + 1])) * 0.5f, 1f, 14, new Color(0.04f, 0.06f, 0.22f, 0.95f));
                    cn.transform.localScale = new Vector3(0.45f, Mathf.Abs(c.y - Px(450, py[k + 1]).y), 1f);
                }
                float w = 1.92f * s, h = 2.12f * s;
                if (k == 0) MakeSprite(lobbyPathRoot, circleSprite, c, 4.2f / circleSprite.bounds.size.x, 12, new Color(0.5f, 0.85f, 1f, 0.22f));
                MakeRoundRect(lobbyPathRoot, c, w + 0.1f, h + 0.1f, 0.3f * s, new Color(0.03f, 0.14f, 0.62f), 20);
                MakeRoundRect(lobbyPathRoot, c, w, h, 0.28f * s, new Color(0.13f, 0.42f, 0.95f), 21);
                MakeRoundRect(lobbyPathRoot, c + new Vector3(0, h * 0.13f, 0), w - 0.3f * s, h * 0.62f, 0.12f * s, new Color(0.16f, 0.13f, 0.15f), 22);
                var tex0 = PictureLibrary.For(n);
                if (tex0 != null)
                {
                    var tex = PixelThumb(tex0, LevelParams.For(n).width);
                    var ps = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
                    float fit = Mathf.Min((w - 0.5f * s) / 1f, (h * 0.62f - 0.2f * s) / ((float)tex.height / tex.width));
                    MakeSprite(lobbyPathRoot, ps, c + new Vector3(0, h * 0.13f, 0), fit, 23);
                }
                MakeRoundRect(lobbyPathRoot, c + new Vector3(0, -h * 0.33f, 0), w - 0.3f * s, 0.55f * s, 0.14f * s, new Color(0.06f, 0.30f, 0.9f), 22);
                MakeLabel(lobbyPathRoot, n.ToString(), 0.085f * s, Color.white, 25, c + new Vector3(0, -h * 0.33f, 0));
            }
        }

        void ToggleSound()
        {
            soundOn = !soundOn;
            PlayerPrefs.SetInt("sound", soundOn ? 1 : 0);
            SoundBank.SetEnabled(soundOn);
            soundLabel.Set(soundOn ? "Sound: ON" : "Sound: OFF");
        }

        readonly List<Label> lobbyBoosterLabels = new List<Label>();

        public void ShowLobby()
        {
            ClearLevel();
            CurrentScreen = GameScreen.Lobby;
            camBase = new Vector3(0f, 0f, -10f); clawScrollNow = 0f;
            gstate = GState.Playing;
            staticRoot.gameObject.SetActive(false);
            uiRoot.gameObject.SetActive(false);
            if (boosterRoot != null) boosterRoot.gameObject.SetActive(false);
            lobbyRoot.gameObject.SetActive(true);
            SoundBank.SetMusic("LobbyMusic");
            RefreshLobby();
        }

        void StartLevel(int n)
        {
            CurrentScreen = GameScreen.Game;
            lobbyRoot.gameObject.SetActive(false);
            staticRoot.gameObject.SetActive(true);
            uiRoot.gameObject.SetActive(true);
            if (boosterRoot != null) boosterRoot.gameObject.SetActive(true);
            SoundBank.SetMusic("InLevelMusic");
            LoadLevel(n);
        }

        void OnPlayPressed()
        {
            if (Lives.Count <= 0) { ShowNoLives(); return; }
            GoToLevel(levelNum);
        }

        void RefreshLobby()
        {
            lobbyCoinLabel.Set(coins.ToString("N0"));
            if (lobbyUi != null) RefreshOriginalLobbyMap();
            else if (lobbyPathLevel != levelNum) BuildLobbyPath();
            lobbyLevelLabel.Set(levelNum > LevelParams.MaxLevel ? "Level " + levelNum + "  (endless)" : "Level " + levelNum + " / " + LevelParams.MaxLevel);
            int lives = Lives.Count;
            for (int i = 0; i < lobbyHearts.Count; i++)
                lobbyHearts[i].sprite = S(i < lives ? "Art/UI/Heart_Icon" : "Art/UI/Heart_Icon_Off");
            int sec = Lives.SecondsToNext;
            lobbyHeartCount.Set(lives.ToString());
            lobbyTimerLabel.Set(lives >= Lives.Max ? "Full" : Lives.Format(sec));
            if (topCoins != null) topCoins.text = coins.ToString();
            if (topLives != null) topLives.text = lives.ToString();
            if (topLifeTimer != null) topLifeTimer.text = lives >= Lives.Max ? "Full" : Lives.Format(sec);
            if (lobbyBadge != null) lobbyBadge.enabled = levelNum < 20;
            lobbyLivesLabel.Set(lives > 0 ? "" : "No lives left!");
            lobbyMetaLabel.Set((levelNum >= StreakUnlock ? "Streak " + Streak + "   |   " : "") + "Chest " + ChestProgress + "/" + ChestEvery);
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
        /// <summary>Test tap in rest-camera world coordinates: finishes the level slide-in first so HUD buttons are where tests expect.</summary>
        public void TapWorld(Vector3 wp) { if (Now - moveInStart < 0.4f) { moveInStart = -10f; UpdateLevelMove(); } popupOpenT = -10f; UpdatePopupAnim(); OnTap(wp); }
        /// <summary>Tap without first finishing running open animations (frame-sequence captures).</summary>
        public void TapNoFinish(Vector3 wp) { OnTap(wp); }
        public static Vector3 PausePos { get { return new Vector3(3.953f, 7.408f, 0f); } }
        public static Vector3 PopupClosePos { get { return Instance != null ? Instance.lastClosePos : new Vector3(3.1f, 3.3f, 0f); } }
        Vector3 lastClosePos = new Vector3(3.1f, 3.3f, 0f);
        public static Vector3 LobbyPlayPos { get { return Instance != null && Instance.uiLobbyPlay != null ? UiCenter(Instance.uiLobbyPlay) : new Vector3(0f, -4.67f, 0f); } }
        public static Vector3 PopupButtonPosN(int i) { if (Instance != null && Instance.pauseOpen) return UiCenter(Instance.uiButtons[4 + Mathf.Min(i, 1)].Key); if (Instance != null && Instance.uiPopup != null && Instance.uiMainButton != null && Instance.uiMainButton.gameObject.activeInHierarchy) return UiCenter(Instance.uiMainButton); if (Instance != null && Instance.uiPopup != null && Instance.uiPlayButton != null && Instance.uiPlayButton.gameObject.activeInHierarchy) return UiCenter(Instance.uiPlayButton); if (Instance != null && Instance.popupButtons.Count > 0) { var b = Instance.popupButtons[Mathf.Min(i, Instance.popupButtons.Count - 1)]; foreach (var bb in Instance.popupButtons) if (bb.sr != null && bb.sr.drawMode == SpriteDrawMode.Sliced) { if (i-- == 0) return bb.sr.transform.position; } } return new Vector3(0f, -0.25f - i * 1.3f, 0f); }
        public int Coins { get { return coins; } set { coins = value; PlayerPrefs.SetInt("coins", coins); } }
        public Vector3 HolderJellyPos(int slot) { return holder[slot].home; }
        public string HintText { get { return hintLabel.main.text; } }
        public string DebugHolder() { var sb = new System.Text.StringBuilder(); for (int i = 0; i < holder.Length; i++) sb.Append(holder[i] == null ? "-" : holder[i].state + "@" + holder[i].home.x.ToString("0.0")).Append(' '); return sb.ToString(); }
        public int HolderCount(int color) { int n = 0; foreach (var h in holder) if (h != null && h.color == color) n++; return n; }
        public int HolderAmmo(int color) { int n = 0; foreach (var h in holder) if (h != null && h.color == color) n += h.ammo; return n; }
        public void DebugAddHolder(int color, int ammo, int group) { for (int i = 0; i < holderCap; i++) if (holder[i] == null) { var j = NewJelly(color, ammo, group); j.state = JState.Holder; j.slot = i; holder[i] = j; j.home = HolderPos(i); j.t.position = j.home; j.t.localScale = Vector3.one * JellyHolderScale; return; } }
        public void DebugClearHolder() { for (int i = 0; i < holder.Length; i++) if (holder[i] != null) { var j = holder[i]; holder[i] = null; jellies.Remove(j); Kill(j.t.gameObject); } }
        public static Vector3 HintButtonPos { get { return new Vector3(2.55f, HudY, 0f); } }
        public static Vector3 SoundButtonPos { get { return new Vector3(4.03f, 6.93f, 0f); } }
        public bool SoundOn { get { return soundOn; } }
        public int HintCount { get { return hintTargets.Count; } }
        public Vector3 HintTargetPos(int i) { return hintTargets[i].t.position; }
        public int WallCount { get { return wallViews.Count; } }
        public int WallHpTotal { get { int n = 0; for (int k = 0; k < grid.walls.Length; k++) if (grid.wallHp[k] > 0) n += grid.wallHp[k]; return n; } }
        public int ConeCount { get { int n = 0; foreach (var j in jellies) if (j.cone > 0) n++; return n; } }
        public int ConeCounterSum { get { int n = 0; foreach (var j in jellies) if (j.cone > 0) n += j.cone; return n; } }
        public bool HeadIsCone(int col) { return columns[col].Count > 0 && columns[col][0].cone > 0; }
        public int IceCount { get { int n = 0; foreach (var j in jellies) if (j.ice > 0) n++; return n; } }
        public int IceCounterSum { get { int n = 0; foreach (var j in jellies) if (j.ice > 0) n += j.ice; return n; } }
        public bool HeadIsIce(int col) { return columns[col].Count > 0 && columns[col][0].ice > 0; }
        public Vector3 QueueHomePos(int col, int row) { return columns[col][row].home; }
        public int QueueLength(int col) { return columns[col].Count; }
        public bool IceAt(int col, int row) { return columns[col].Count > row && columns[col][row].ice > 0; }
        public void DebugRemoveAllJellies() { for (int i = jellies.Count - 1; i >= 0; i--) Kill(jellies[i].t.gameObject); jellies.Clear(); for (int c = 0; c < columns.Length; c++) columns[c].Clear(); for (int i = 0; i < holder.Length; i++) holder[i] = null; belt.Clear(); }
        public int PictureCount { get { return pictures != null ? pictures.Length : 0; } }
        public static Vector3 PreSlotPos(int i) { return Instance != null && Instance.uiSlots[i] != null ? UiCenter(Instance.uiSlots[i]) : P9(274 + i * 172, 858); }
        public static Vector3 PrePlayPos { get { return Instance != null && Instance.uiPlayButton != null ? UiCenter(Instance.uiPlayButton) : P9(448, 1096); } }
        public int PreStockOf(int i) { return PreStock(i); }
        public void SetPreStockForTest(int i, int v) { SetPreStock(i, v); }
        public int BeltCap { get { return BeltCapacity; } }
        public void DebugShowSettings() { ShowSettings(); }
        public Vector3 UiPopupButtonPos(string name) { var t = uiPopup != null ? FindDeep(uiPopup.transform, name) as RectTransform : null; return t != null ? UiCenter(t) : Vector3.zero; }
        public int FireworkQueued { get { int n = 0; foreach (var j in jellies) if (j.firework && j.state == JState.Queue) n++; return n; } }
        public Vector3 FireworkPos { get { foreach (var j in jellies) if (j.firework && j.state == JState.Queue) return j.home; return Vector3.zero; } }
        public void DebugFireworkToFront()
        {
            for (int c = 0; c < columns.Length; c++)
                for (int r = 0; r < columns[c].Count; r++)
                    if (columns[c][r].firework) { var j = columns[c][r]; columns[c].RemoveAt(r); columns[c].Insert(0, j); LayoutColumn(c, true); return; }
        }
        public int FireworkCount { get { int n = 0; foreach (var j in jellies) if (j.firework && j.state == JState.Holder) n++; return n; } }
        public int JokerCount { get { int n = 0; foreach (var j in jellies) if (j.color == BoardGrid.JOKER && j.state != JState.Gone) n++; return n; } }
        public Vector3 HolderItemPos(bool firework) { foreach (var j in jellies) if (j.state == JState.Holder && (j.firework == firework) && (firework || j.color == BoardGrid.JOKER)) return j.home; return Vector3.zero; }
        public void DebugGoToLevelForTest(int n) { GoToLevel(n); }
        public void DebugShowPause() { ShowPause(); }
        public void DebugClosePopup() { ClearPopup(); }
        public LevelData DebugLevel { get { return level; } }
        public bool DebugPlan(int budget, out bool fallback) { List<Jelly> u; bool ok = PlanLive(out u, budget, false); fallback = LevelGenerator.LastUsedFallback; return ok; }
        public string DebugMode { get { return mode.ToString() + " claw=" + clawView + " popups=" + popupButtons.Count; } }
        public float MaxArmLag { get { float m = 0f; foreach (var v in links.Values) m = Mathf.Max(m, (v.mid - v.lastTarget).magnitude); return m; } }
        public string DebugLinks() { var sb = new System.Text.StringBuilder(); foreach (var kv in links) sb.Append(kv.Key + ':' + kv.Value.mid.ToString("F2") + ' '); foreach (var j in jellies) if (j.group >= 0) sb.Append(" j" + j.group + '/' + j.state + j.t.position.ToString("F2")); return sb.ToString(); }
        public int ColumnTotal { get { return columns != null ? columns.Length : 0; } }
        public int MaxGroupSize { get { var n = new Dictionary<int, int>(); int best = 0; foreach (var j in jellies) if (j.group >= 0) { int c; n.TryGetValue(j.group, out c); n[j.group] = ++c; if (c > best) best = c; } return best; } }
        public void DebugFail() { Fail(); }
        public void DebugWin() { Win(); }
        public void DebugClaw() { OnBooster(1); }
        public void DebugStartFtue() { StartFtue(); }
        public int CoinsNow { get { return coins; } }
        public string DebugWinForTest(int level) { var r = ApplyWinMeta(level); coins += r.coins; return r.coins + "|" + r.streak + "|" + r.chest; }
        public void DebugLoseLifeForTest() { LoseLife(); }
        public bool PopupOpen { get { return AnyPopup; } }
        public void DebugFwTutorial() { ShowFireworkTutorial(); }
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
        public static Vector3 BoosterPos(int i) { return new Vector3((i - 1.5f) * BoosterDX, BoosterY, 0f); }
        public static Vector3 PopupButtonPos { get { return PopupButtonPosN(0); } }

        public string DebugState()
        {
            return string.Format("level={0} state={1} cellsLeft={2} jellies={3} belt={4} holder={5}/{6} auto={7}",
                levelNum, gstate, grid != null ? grid.remaining : -1, jellies.Count, BeltUsed(),
                System.Array.FindAll(holder, h => h != null).Length, holderCap, auto);
        }
    }
}
