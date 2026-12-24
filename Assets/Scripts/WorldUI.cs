using System.Collections.Generic;
using TMPro;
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
    public float flashTime = 0.15f;                                 // fill is white at the hit, back to normal after this long
    public float chipHoldTime = 0.25f;                              // the lost-health strip waits this long...
    public float chipShrinkTime = 0.3f;                             // ...then shrinks away (time for a full bar)
    public float shakeTime = 0.2f;

    [Header("Damage numbers")]
    public int fontSize = 36;
    public Color heavyDamageColor = new Color(1f, 0.3f, 0.12f);     // big hits on enemies
    [Range(0f, 1f), Tooltip("A hit of at least this share of the target's max health uses the heavy colour")]
    public float heavyHitFraction = 0.25f;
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
        public Image fillImg;
        public Color baseColor;
        public RectTransform chip;     // white strip behind the fill: the health that was just lost
        public bool chipOn;
        public float chipRatio, lastChip = -1f, chipHold;
        public float flashT, shakeT, shakeAmp, shakeSeed;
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
        public float max;          // target's max health, to judge how big the hit is
        public float popStart = 1f, popAge;
        public bool popping;
        public RectTransform rect;
        public TextMeshProUGUI text;
    }

    readonly List<Bar> bars = new List<Bar>();
    readonly List<Floating> floats = new List<Floating>();
    readonly Stack<Floating> pool = new Stack<Floating>();

    Canvas canvas;
    RectTransform barsLayer, numbersLayer;
    Camera cam;
    TMP_FontAsset numberFont;
    Material numberMaterial;   // one shared outlined material, so all numbers still batch

    void OnDestroy()
    {
        if (numberMaterial != null) Destroy(numberMaterial);
    }

    void Awake()
    {
        numberFont = Resources.Load<TMP_FontAsset>("Fonts/Barlow-SemiBold SDF");
        if (numberFont != null)
        {
            numberMaterial = new Material(numberFont.material);
            numberMaterial.EnableKeyword(ShaderUtilities.Keyword_Outline);
            numberMaterial.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.2f);
            numberMaterial.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0.05f, 0.05f, 0.05f, 1f));
        }

        canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -10;     // behind the sticks

        // Same scaling as the stick canvas, so sizes feel consistent.
        var scaler = GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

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

        // Created before the fill, so it draws behind it.
        RectTransform chip = SizeLikeFill(NewImage("Chip", rt, new Color(1f, 1f, 1f, 0.85f)).rectTransform);
        chip.gameObject.SetActive(false);

        Color baseColor = h.team == Team.Enemy ? enemyBarColor : h.team == Team.Neutral ? neutralBarColor : allyBarColor;
        Image fillImg = NewImage("Fill", rt, baseColor);
        RectTransform fr = SizeLikeFill(fillImg.rectTransform);

        bars.Add(new Bar { health = h, root = rt, fill = fr, fillImg = fillImg, baseColor = baseColor, chip = chip });
    }

    static RectTransform SizeLikeFill(RectTransform fr)
    {
        fr.anchorMin = Vector2.zero;
        fr.anchorMax = Vector2.one;
        fr.offsetMin = new Vector2(2f, 2f);
        fr.offsetMax = new Vector2(0f, -2f);
        return fr;
    }

    // White flash, lost-health strip and shake on the bar of a target that was just hit.
    void HitBar(Health h, float amount)
    {
        for (int i = 0; i < bars.Count; i++)
        {
            Bar b = bars[i];
            if (b.health != h) continue;

            b.flashT = flashTime;
            b.chipRatio = Mathf.Max(b.chipRatio, b.lastRatio);   // bar still shows the old ratio until the next LateUpdate
            b.chipHold = chipHoldTime;

            // Bigger share of max health = harder shake. Keep a stronger shake that is still running.
            float amp = h.maxHealth > 0f ? Mathf.Clamp(amount / h.maxHealth * 60f, 2f, 12f) : 2f;
            float running = b.shakeT > 0f ? b.shakeAmp * (b.shakeT / shakeTime) : 0f;
            b.shakeAmp = Mathf.Max(amp, running);
            b.shakeT = shakeTime;
            b.shakeSeed = Random.value * 6.28f;
            return;
        }
    }

    // ---- Damage numbers --------------------------------------------------

    public void ShowDamage(Health h, float amount)
    {
        if (h == null) return;
        HitBar(h, amount);
        Show(h, amount, false);
    }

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
                    Style(existing);
                    existing.popStart = 1.25f;   // small re-pop on every merged hit
                    existing.popAge = 0f;
                    existing.popping = true;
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
        f.max = h.maxHealth;
        f.popStart = 1.5f;
        f.popAge = 0f;
        f.popping = true;

        SetText(f);
        Style(f);
        f.rect.localScale = new Vector3(f.popStart, f.popStart, 1f);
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

    // Size and colour follow how big the hit is compared to the target's max health.
    void Style(Floating f)
    {
        float share = f.max > 0f ? f.total / f.max : 0f;
        f.text.fontSize = fontSize * Mathf.Lerp(0.85f, 1.6f, Mathf.Clamp01(share * 4f));
        // Neutral: the player's hits feel like hits
        f.text.color = f.heal ? healColor
            : f.owner != null && f.owner.team == Team.Player ? damageToAllyColor
            : share >= heavyHitFraction ? heavyDamageColor : damageToEnemyColor;
    }

    Floating CreateFloating()
    {
        TextMeshProUGUI text = UIKit.NewText(numbersLayer, "", fontSize, TextAnchor.MiddleCenter, UIKit.TextRole.Value, false);
        if (numberMaterial != null)
        {
            text.font = numberFont;
            text.fontSharedMaterial = numberMaterial;
        }
        text.name = "DamageText";
        text.richText = false;
        var rt = text.rectTransform;
        rt.sizeDelta = new Vector2(240f, 70f);

        return new Floating { rect = rt, text = text };
    }

    // ---- Per-frame update ------------------------------------------------

    void LateUpdate()
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return;

        float s = canvas.scaleFactor;
        float dt = Time.deltaTime;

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
            bool visible = sp.z > 0f && b.health.isActiveAndEnabled && !b.health.untouchable;
            if (visible != b.shown)
            {
                b.shown = visible;
                b.root.gameObject.SetActive(visible);
            }
            if (!visible) continue;

            // Only touch the UI when something actually changed.
            Vector2 p = new Vector2(sp.x, sp.y + b.health.barOffset * s);
            if (b.shakeT > 0f)
            {
                b.shakeT -= dt;
                if (b.shakeT > 0f)
                {
                    float k = b.shakeAmp * (b.shakeT / shakeTime) * s;   // decays to zero
                    float tm = Time.time * 70f + b.shakeSeed;
                    p.x += Mathf.Sin(tm) * k;
                    p.y += Mathf.Sin(tm * 1.3f + 1.7f) * k;
                }
            }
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

            if (b.flashT > 0f)
            {
                b.flashT -= dt;
                b.fillImg.color = Color.Lerp(b.baseColor, Color.white, Mathf.Max(0f, b.flashT) / flashTime);   // last frame lands exactly on baseColor
            }

            // Lost-health strip: waits, then shrinks down to the real ratio. Healing snaps it.
            if (b.chipRatio > ratio)
            {
                if (b.chipHold > 0f) b.chipHold -= dt;
                else b.chipRatio = Mathf.MoveTowards(b.chipRatio, ratio, dt / chipShrinkTime);
            }
            else b.chipRatio = ratio;

            bool chipOn = b.chipRatio > ratio + 0.001f;
            if (chipOn != b.chipOn)
            {
                b.chipOn = chipOn;
                b.chip.gameObject.SetActive(chipOn);
            }
            if (chipOn && !Mathf.Approximately(b.chipRatio, b.lastChip))
            {
                b.lastChip = b.chipRatio;
                b.chip.anchorMax = new Vector2(Mathf.Clamp01(b.chipRatio), 1f);
            }
        }

        for (int i = floats.Count - 1; i >= 0; i--)
        {
            Floating f = floats[i];
            f.age += dt;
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
            // The sideways jitter keeps growing a little while rising: a slight arc.
            f.rect.position = new Vector3(sp.x + f.xJitter * (1f + 0.8f * eased) * s, sp.y + (f.startOffset + rise) * s, 0f);

            if (f.popping)
            {
                f.popAge += dt;
                float k = Mathf.Clamp01(f.popAge / 0.12f);
                float sc = Mathf.Lerp(f.popStart, 1f, 1f - (1f - k) * (1f - k));   // ease out
                f.rect.localScale = new Vector3(sc, sc, 1f);
                if (k >= 1f) f.popping = false;
            }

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
