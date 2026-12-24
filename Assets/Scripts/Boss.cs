using System.Collections.Generic;
using TMPro;
using UnityEngine;

// The abilities of the final boss. It walks and hits like any enemy (EnemyController does that); this adds:
//  - Slam: a red circle shows on the ground, and a moment later everything inside it takes damage and is shoved away.
//  - Summon: now and then, when the vehicle or the base is near, it calls a few weaker enemies around itself
//    (at most maxSummons alive). They die with the boss, so the level can end.
// It also shows a health bar at the top of the screen while it lives.
// Put this on the boss prefab (a scaled-up copy of an enemy prefab with its own EnemyStats asset).
[RequireComponent(typeof(EnemyController))]
public class Boss : MonoBehaviour
{
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    const float TelegraphY = 0.05f;        // shortcut: assumes the ground is at y = 0, change if levels get height
    const float TargetCheckInterval = 0.2f;

    [Header("Slam")]
    [Min(0.1f), Tooltip("Seconds between slams")] public float slamInterval = 6f;
    [Min(0.1f), Tooltip("Radius of the slam, measured to the edge of what it hits")] public float slamRadius = 4f;
    [Min(0f), Tooltip("Damage to everything of the other team (walls too) inside the radius")] public float slamDamage = 40f;
    [Min(0f), Tooltip("How hard it shoves what it hits")] public float slamKnockback = 8f;
    [Min(0.1f), Tooltip("Seconds the red circle shows before the hit. The boss stands still meanwhile")] public float slamWindup = 1.4f;
    [Min(0f), Tooltip("A slam only starts when the vehicle or the base edge is this close")] public float slamTriggerRange = 4.5f;

    [Header("Summon")]
    [Min(0.1f), Tooltip("Seconds between summons")] public float summonInterval = 12f;
    [Min(1), Tooltip("Enemies per summon")] public int summonCount = 2;
    [Tooltip("Enemy prefabs to pick from at random (e.g. Warrior, Detonator)")] public GameObject[] summonPrefabs;
    [Min(0f), Tooltip("Summoned enemies appear on a circle this far from the boss's centre (never inside its body)")] public float summonRadius = 3f;
    [Min(1), Tooltip("No new summons while this many of its summons are alive")] public int maxSummons = 4;
    [Min(0f), Tooltip("Only summons when the vehicle or the base edge is this close")] public float summonRange = 12f;
    [Range(0.1f, 1f), Tooltip("Summons get this share of the health a normal enemy has in this level")] public float summonHealthFactor = 0.5f;

    [Header("Body")]
    [Min(1f), Tooltip("Rigidbody mass. Far heavier than a normal enemy (1), so small ones cannot hold the boss back")]
    public float bodyMass = 50f;

    [Header("Phases (share of health left)")]
    [Range(0f, 1f), Tooltip("Summons start only once health is at or below this")] public float summonBelow = 0.75f;
    [Range(0f, 1f), Tooltip("At or below this the slam comes faster (Enraged Slam Interval)")] public float fastSlamBelow = 0.5f;
    [Min(0.1f), Tooltip("Seconds between slams once below Fast Slam Below")] public float enragedSlamInterval = 3.5f;
    [Range(0f, 1f), Tooltip("At or below this the boss walks faster")] public float fastWalkBelow = 0.25f;
    [Min(1f), Tooltip("Walking speed multiplier once below Fast Walk Below")] public float enragedSpeedMultiplier = 2f;

    [Header("Look")]
    [Tooltip("Plain untextured material for the red slam circle. Empty = borrows the boss's own material, which looks wrong if it is textured")]
    [SerializeField] Material telegraphMaterial;

    [Header("Health bar")]
    public string displayName = "Boss";

    EnemyController controller;
    Health health;
    Transform telegraph;

    float slamTimer, summonTimer, checkTimer;
    float windup;                          // seconds left of the slam windup; 0 = not winding up
    Vector3 slamCenter;
    readonly List<Health> summons = new List<Health>();

    RectTransform barRoot, barFill;

    void Awake()
    {
        controller = GetComponent<EnemyController>();
        health = GetComponent<Health>();
        // Only physics contacts feel this: shoves use Health.Pushed or VelocityChange, which ignore mass.
        GetComponent<Rigidbody>().mass = bodyMass;

        // Flat red disc, not parented: the boss prefab is scaled, and this one needs a world size.
        GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        disc.name = "Boss Slam Telegraph";
        Destroy(disc.GetComponent<Collider>());
        telegraph = disc.transform;
        Renderer r = disc.GetComponent<Renderer>();

        // A shared material, no transparency; only the color differs, through a property block.
        // Without telegraphMaterial it borrows the boss's own material.
        Renderer own = GetComponentInChildren<Renderer>();
        if (telegraphMaterial != null) r.sharedMaterial = telegraphMaterial;
        else if (own != null) r.sharedMaterial = own.sharedMaterial;
        var block = new MaterialPropertyBlock();
        block.SetColor(BaseColorId, new Color(0.9f, 0.1f, 0.05f));
        r.SetPropertyBlock(block);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        disc.SetActive(false);
    }

    void OnDestroy()
    {
        if (telegraph != null) Destroy(telegraph.gameObject);
        if (barRoot != null) Destroy(barRoot.gameObject);
    }

    // Runs on every spawn, so a boss reused from the GameObjectPool starts clean.
    void OnEnable()
    {
        slamTimer = slamInterval;
        summonTimer = 0f;   // the first summon comes as soon as health drops to Summon Below
        checkTimer = 0f;
        windup = 0f;
        summons.Clear();

        Audio.PlayUI(SoundBank.Instance.bossRoar);   // heard wherever the camera is: the boss arrival is an event

        if (health != null)
        {
            health.Damaged += OnDamaged;
            health.Died += OnDied;
        }
        BuildBar();
    }

    void OnDisable()
    {
        if (health != null)
        {
            health.Damaged -= OnDamaged;
            health.Died -= OnDied;
        }
        if (telegraph != null) telegraph.gameObject.SetActive(false);
        if (barRoot != null) Destroy(barRoot.gameObject);
        barRoot = barFill = null;
    }

    void OnDied(Health h)
    {
        windup = 0f;
        telegraph.gameObject.SetActive(false);

        // Backwards: each Kill removes that entry from the list through OnSummonDied.
        for (int i = summons.Count - 1; i >= 0; i--) summons[i].Kill();
        summons.Clear();
    }

    void OnSummonDied(Health h)
    {
        h.Died -= OnSummonDied;
        summons.Remove(h);
    }

    void Update()
    {
        if (health == null || !health.IsAlive || health.untouchable) return;   // still walking out of its cave

        float dt = Time.deltaTime;

        if (windup > 0f)
        {
            windup -= dt;
            float t = 1f - Mathf.Max(0f, windup) / slamWindup;   // 0 -> 1: the circle grows until the hit
            float size = slamRadius * 2f * t;
            telegraph.localScale = new Vector3(size, 0.01f, size);
            if (windup <= 0f) Slam();
        }
        else
        {
            slamTimer -= dt;
            if (slamTimer <= 0f)
            {
                checkTimer -= dt;
                if (checkTimer <= 0f)
                {
                    checkTimer = TargetCheckInterval;
                    if (TargetInRange(slamTriggerRange)) StartSlam();
                }
            }
        }

        // Phases: checked every frame, they are only a division and two compares.
        float left = health.maxHealth > 0f ? health.Current / health.maxHealth : 1f;
        controller.speedMultiplier = left <= fastWalkBelow ? enragedSpeedMultiplier : 1f;
        if (left > summonBelow) return;

        summonTimer -= dt;
        if (summonTimer <= 0f)
        {
            // Not near anything, or enough summons alive: look again shortly instead of every frame.
            if (summons.Count < maxSummons && TargetInRange(summonRange)) { summonTimer = summonInterval; Summon(); }
            else summonTimer = TargetCheckInterval;
        }
    }

    // ---- Slam ----------------------------------------------------------------------

    // The vehicle or the base (anything of the other team that is not neutral) close enough, edge to edge.
    bool TargetInRange(float range)
    {
        Vector3 center = transform.position;
        for (int i = 0; i < Health.All.Count; i++)
        {
            Health h = Health.All[i];
            if (h == health || h.team == health.team || h.team == Team.Neutral || !h.IsAlive) continue;

            Vector3 d = h.transform.position - center;
            d.y = 0f;
            if (d.magnitude - h.radius <= range) return true;
        }
        return false;
    }

    void StartSlam()
    {
        windup = slamWindup;
        controller.holdStill = true;
        slamCenter = transform.position;
        telegraph.SetPositionAndRotation(new Vector3(slamCenter.x, TelegraphY, slamCenter.z), Quaternion.identity);
        telegraph.localScale = new Vector3(0f, 0.01f, 0f);
        telegraph.gameObject.SetActive(true);
    }

    // Same distance math as EnemyController.Explode: everything not on our team, walls included.
    void Slam()
    {
        telegraph.gameObject.SetActive(false);
        controller.holdStill = false;
        slamTimer = health.Current <= health.maxHealth * fastSlamBelow ? enragedSlamInterval : slamInterval;

        Audio.Play(SoundBank.Instance.bossSlam, slamCenter);
        Vfx.Play(Vfx.Kind.BossSlamRing, new Vector3(slamCenter.x, TelegraphY, slamCenter.z), slamRadius);

        for (int i = Health.All.Count - 1; i >= 0; i--)
        {
            Health h = Health.All[i];
            if (h == health || h.team == health.team || !h.IsAlive) continue;

            Vector3 d = h.transform.position - slamCenter;
            d.y = 0f;
            float dist = d.magnitude;
            if (dist - h.radius > slamRadius) continue;

            // The vehicle ignores the Pushed event, so shove any free Rigidbody directly. Done before the damage,
            // because a killing hit may switch the object off.
            // shortcut: TryGetComponent on each hit object, fine because a slam is rare.
            if (dist > 0.001f && h.TryGetComponent(out Rigidbody rb) && !rb.isKinematic)
                rb.AddForce(d / dist * slamKnockback, ForceMode.VelocityChange);

            // Before the damage, so it wins over the vehicle's own short hit pulse.
            if (h.TryGetComponent<VehicleController>(out _)) Haptics.Pulse(90);

            h.TakeDamage(slamDamage, d, slamKnockback);
        }
    }

    // ---- Summon --------------------------------------------------------------------

    void Summon()
    {
        if (summonPrefabs == null || summonPrefabs.Length == 0) return;

        Audio.Play(SoundBank.Instance.summon, transform.position);

        // Spread evenly on a ring, from a random side. ClearSpawn keeps them out of the body and everything else.
        float start = Random.value * Mathf.PI * 2f;
        for (int n = 0; n < summonCount && summons.Count < maxSummons; n++)
        {
            GameObject prefab = summonPrefabs[Random.Range(0, summonPrefabs.Length)];
            if (prefab == null) continue;

            float a = start + n * Mathf.PI * 2f / summonCount;
            Vector3 pos = new Vector3(transform.position.x + Mathf.Cos(a) * summonRadius, prefab.transform.position.y,
                                      transform.position.z + Mathf.Sin(a) * summonRadius);
            // With entrances in the level they land in drop pods, and are untouchable until they step out.
            bool pods = DropPod.Ready;
            GameObject go = GameObjectPool.Get(prefab, pods ? EnemySpawner.ClearSpawn(pos, DropPod.Radius) : EnemySpawner.ClearSpawn(pos, prefab),
                                               Quaternion.identity);

            if (go.TryGetComponent(out EnemyController ec)) ec.SetScaling(controller.healthMultiplier * summonHealthFactor, controller.damageMultiplier);

            if (go.TryGetComponent(out Health h))
            {
                h.Died += OnSummonDied;
                summons.Add(h);
            }
            if (pods) DropPod.Launch(go, transform.position);
        }
    }

    // ---- Health bar (built in code, updated only when the boss is hit) -----------------------

    void BuildBar()
    {
        // No clicks anywhere: NewPanel and NewText leave raycastTarget off.
        barRoot = UIKit.NewCanvas("Boss Bar", null, 80);

        RectTransform safe = UIKit.NewSafeArea(barRoot);   // the bar is centered, but keep it off notches on narrow screens
        RectTransform back = UIKit.NewPanel(safe, "Back", UIKit.Dark);
        // Fixed reference pixels under GameManager's "Enemies left" text, so no screen shape makes them meet.
        TopStrip(back, 118f, 132f);
        barFill = UIKit.NewPanel(back, "Fill", UIKit.Amber);

        TextMeshProUGUI label = UIKit.NewText(safe, displayName, 32, TextAnchor.LowerCenter, UIKit.TextRole.Label);
        label.color = UIKit.Amber;
        TopStrip(label.rectTransform, 84f, 116f);

        UpdateBar();
    }

    // The middle half of the screen, between two distances from the top.
    static void TopStrip(RectTransform rt, float from, float to)
    {
        UIKit.Anchor(rt, 0.25f, 1f, 0.75f, 1f);
        rt.offsetMin = new Vector2(0f, -to);
        rt.offsetMax = new Vector2(0f, -from);
    }

    // Hidden while the boss is still deep in its cave.
    public void ShowBar(bool show)
    {
        if (barRoot != null) barRoot.gameObject.SetActive(show);
    }

    void OnDamaged(float amount) { UpdateBar(); }

    void UpdateBar()
    {
        if (barFill == null || health == null) return;
        float f = health.maxHealth > 0f ? Mathf.Clamp01(health.Current / health.maxHealth) : 0f;
        barFill.anchorMax = new Vector2(f, 1f);
    }
}
