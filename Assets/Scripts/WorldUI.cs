using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Draws health bars and floating damage numbers over objects in the world.
// It creates its own overlay canvas the first time something needs it, so there is nothing to set up.
// Everything is drawn behind your sticks and never blocks touches.
// Built to be cheap on phones: bars and numbers live on separate sub-canvases (so moving numbers
// never force the bars to rebuild), numbers are pooled, and values are only written when they change.
// Hits on the same target that land close together (shotgun pellets, minigun bursts) add up into ONE number.
public class WorldUI : MonoBehaviour
{
    static WorldUI instance;

    public static WorldUI Instance
    {
        get
        {
            if (instance == null)
            {
                var go = new GameObject("WorldUI", typeof(Canvas), typeof(CanvasScaler));
                instance = go.AddComponent<WorldUI>();
            }
            return instance;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; }

    [Header("Health bar")]
    public float barHeight = 14f;                                   // canvas units
    public Color enemyBarColor = new Color(0.90f, 0.20f, 0.20f);    // red
    public Color allyBarColor = new Color(0.25f, 0.85f, 0.35f);     // green
    public Color neutralBarColor = new Color(0.75f, 0.75f, 0.75f);  // grey (breakable walls)
    public Color barBackColor = new Color(0f, 0f, 0f, 0.65f);

    [Header("Damage numbers")]
    public int fontSize = 36;
    public float lifetime = 0.9f;                                   // seconds
    public float riseDistance = 70f;                                // canvas units
    public Color damageToEnemyColor = new Color(1f, 0.92f, 0.3f);   // yellow
    public Color damageToAllyColor = new Color(1f, 0.45f, 0.25f);   // orange-red
    public Color healColor = new Color(0.35f, 1f, 0.45f);           // green "+amount"
    [Min(0f), Tooltip("Hits on the same target within this many seconds of a number appearing are added to that number instead of making a new one. 0 = every hit gets its own number")]
    public float mergeWindow = 0.25f;

    class Bar
    {
        public Health health;
        public RectTransform root;
        public RectTransform fill;
        public float lastRatio = -1f;
        public Vector2 lastPos = new Vector2(-99999f, -99999f);
        public bool shown = true;
    }

    class Floating
    {
        public Health owner;
        public Vector3 lastPos;
        public float startOffset;
        public float xJitter;
        public float age;
        public bool heal;          // a green "+" healing number instead of a "-" damage number
        public float total;        // damage (or healing) added up in this number
        public RectTransform rect;
        public Text text;
    }

    readonly List<Bar> bars = new List<Bar>();
    readonly List<Floating> floats = new List<Floating>();
    readonly Stack<Floating> pool = new Stack<Floating>();

    Canvas canvas;
    RectTransform barsLayer, numbersLayer;
    Camera cam;
    Font font;

    void Awake()
    {
        canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -10;     // behind the sticks

        // Same scaling as the stick canvas, so sizes feel consistent.
        var scaler = GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        // Separate sub-canvases rebuild independently of each other.
        barsLayer = NewLayer("Bars");
        numbersLayer = NewLayer("Numbers");
    }

    // ---- Health bars -----------------------------------------------------

    public void AddBar(Health h)
    {
        var root = new GameObject("HealthBar", typeof(RectTransform));
        root.transform.SetParent(barsLayer, false);
        var rt = (RectTransform)root.transform;
        rt.sizeDelta = new Vector2(h.barWidth, barHeight);

        Image back = NewImage("Back", rt, barBackColor);
        Stretch(back.rectTransform);

        Image fillImg = NewImage("Fill", rt, h.team == Team.Enemy ? enemyBarColor : h.team == Team.Neutral ? neutralBarColor : allyBarColor);
        RectTransform fr = fillImg.rectTransform;
        fr.anchorMin = Vector2.zero;
        fr.anchorMax = Vector2.one;
        fr.offsetMin = new Vector2(2f, 2f);
        fr.offsetMax = new Vector2(0f, -2f);

        bars.Add(new Bar { health = h, root = rt, fill = fr });
    }

    // ---- Damage numbers --------------------------------------------------

    public void ShowDamage(Health h, float amount) { Show(h, amount, false); }

    // Green "+amount" over something that was healed.
    public void ShowHeal(Health h, float amount) { Show(h, amount, true); }

    void Show(Health h, float amount, bool heal)
    {
        if (h == null) return;

        // A fresh number of the same kind on the same target? Add to it instead of stacking another one on top.
        // (8 shotgun pellets land together and read as one number.)
        if (mergeWindow > 0f)
        {
            for (int i = floats.Count - 1; i >= 0; i--)
            {
                Floating existing = floats[i];
                if (existing.owner == h && existing.heal == heal && existing.age < mergeWindow)
                {
                    existing.total += amount;
                    SetText(existing);
                    return;
                }
            }
        }

        Floating f = pool.Count > 0 ? pool.Pop() : CreateFloating();

        f.owner = h;
        f.heal = heal;
        f.lastPos = h.transform.position;
        f.startOffset = h.barOffset + 32f;               // starts just above the health bar
        f.xJitter = Random.Range(-18f, 18f);             // so numbers from fast hits don't sit exactly on top of each other
        f.age = 0f;
        f.total = amount;

        SetText(f);
        f.text.color = heal ? healColor : (h.team == Team.Player ? damageToAllyColor : damageToEnemyColor);   // Neutral: the player's hits feel like hits
        f.text.canvasRenderer.SetAlpha(1f);
        f.rect.gameObject.SetActive(true);

        floats.Add(f);
    }

    // Ready-made "-N" and "+N" strings, filled the first time a value is needed, so frequent hits make no garbage.
    // Safe without a reset between play sessions: strings never change, so a cached one is always still right.
    const int CachedMax = 1000;
    static readonly string[] damageStrings = new string[CachedMax];
    static readonly string[] healStrings = new string[CachedMax];

    static void SetText(Floating f)
    {
        float v = f.total;
        if (v >= 1f && v < CachedMax - 0.5f)
        {
            int n = Mathf.RoundToInt(v);
            string[] cache = f.heal ? healStrings : damageStrings;
            f.text.text = cache[n] ?? (cache[n] = (f.heal ? "+" : "-") + n.ToString());
            return;
        }

        string number = v >= 1f ? Mathf.RoundToInt(v).ToString() : v.ToString("0.#");
        f.text.text = (f.heal ? "+" : "-") + number;
    }

    Floating CreateFloating()
    {
        var go = new GameObject("DamageText", typeof(RectTransform));
        go.transform.SetParent(numbersLayer, false);
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = new Vector2(240f, 70f);

        var text = go.AddComponent<Text>();
        text.font = font;
        text.fontSize = fontSize;
        text.fontStyle = FontStyle.Bold;
        text.alignment = TextAnchor.MiddleCenter;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.supportRichText = false;
        text.raycastTarget = false;

        var outline = go.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
        outline.effectDistance = new Vector2(2f, -2f);

        return new Floating { rect = rt, text = text };
    }

    // ---- Per-frame update ------------------------------------------------

    void LateUpdate()
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return;

        float s = canvas.scaleFactor;

        for (int i = bars.Count - 1; i >= 0; i--)
        {
            Bar b = bars[i];
            if (b.health == null)
            {
                Destroy(b.root.gameObject);
                bars.RemoveAt(i);
                continue;
            }

            // A pooled enemy that died is only switched off, not destroyed: hide its bar until it comes back.
            Vector3 sp = cam.WorldToScreenPoint(b.health.transform.position);
            bool visible = sp.z > 0f && b.health.isActiveAndEnabled;
            if (visible != b.shown)
            {
                b.shown = visible;
                b.root.gameObject.SetActive(visible);
            }
            if (!visible) continue;

            // Only touch the UI when something actually changed.
            Vector2 p = new Vector2(sp.x, sp.y + b.health.barOffset * s);
            if ((p - b.lastPos).sqrMagnitude > 0.01f)
            {
                b.lastPos = p;
                b.root.position = new Vector3(p.x, p.y, 0f);
            }

            float ratio = b.health.maxHealth > 0f ? b.health.Current / b.health.maxHealth : 0f;
            if (!Mathf.Approximately(ratio, b.lastRatio))
            {
                b.lastRatio = ratio;
                b.fill.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
                b.fill.gameObject.SetActive(ratio > 0.03f);
            }
        }

        for (int i = floats.Count - 1; i >= 0; i--)
        {
            Floating f = floats[i];
            f.age += Time.deltaTime;
            float t = f.age / lifetime;

            if (t >= 1f)
            {
                f.rect.gameObject.SetActive(false);
                pool.Push(f);
                floats.RemoveAt(i);
                continue;
            }

            // Follow the target while it lives; stay where it died otherwise.
            if (f.owner != null && f.owner.IsAlive) f.lastPos = f.owner.transform.position;

            Vector3 sp = cam.WorldToScreenPoint(f.lastPos);
            f.rect.gameObject.SetActive(sp.z > 0f);

            float eased = 1f - (1f - t) * (1f - t);                 // fast start, slow finish
            float rise = riseDistance * eased;
            f.rect.position = new Vector3(sp.x + f.xJitter * s, sp.y + (f.startOffset + rise) * s, 0f);

            // CanvasRenderer alpha is much cheaper than changing the text colour every frame.
            f.text.canvasRenderer.SetAlpha(t < 0.5f ? 1f : 1f - (t - 0.5f) / 0.5f);
        }
    }

    // ---- Helpers ---------------------------------------------------------

    RectTransform NewLayer(string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(transform, false);
        var rt = (RectTransform)go.transform;
        Stretch(rt);
        return rt;
    }

    static Image NewImage(string name, RectTransform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}
