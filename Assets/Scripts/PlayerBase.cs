using System.Collections.Generic;
using UnityEngine;

// Marks the object as THE base that enemies walk toward.
// Put this on the Base object. It uses the Health component for hit points and its health bar.
// Its numbers come from a BaseStats asset (the tier) plus any installed BaseAttribute upgrades.
// During the breaks between waves it repairs itself, and the vehicle when it is parked close by.
[RequireComponent(typeof(Health))]
public class PlayerBase : MonoBehaviour
{
    public static PlayerBase Instance { get; private set; }
    public Health Health { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    [Header("Stats")]
    public BaseStats stats;                 // drag the base's stats asset here
    [Range(1, BaseStats.MaxTier)] public int tier = 1;

    [Header("Attributes (upgrades)")]
    [Tooltip("Installed upgrades, each one once. Their effects are added to the tier's numbers")]
    public List<BaseAttribute> attributes = new List<BaseAttribute>();
    [Tooltip("Where attribute visuals appear. Empty = the base itself")]
    public Transform visualAnchor;

    // The numbers in use right now: tier + attributes.
    public BaseStats.Resolved Current { get; private set; }

    // What is being repaired this frame, for the animations: the vehicle first, else the base itself, else null.
    public Health RepairTarget { get; private set; }
    public bool HealingSelf { get; private set; }
    // The current tier's model (null if the tier has none).
    public Transform Model => model != null ? model.transform : null;

    Health vehicleHealth;
    HealGlow baseGlow, vehicleGlow;
    float nextVehicleSearch;
    float nextHitHaptic;                    // the base is hit all the time in a fight: buzz at most twice a second
    BaseAnimator animator;
    // What is on screen. The three lists follow the slots of "attributes" (a null module = not shown).
    GameObject model, shownModel;
    readonly List<GameObject> modules = new List<GameObject>();
    readonly List<BaseAttribute> shownAttributes = new List<BaseAttribute>();
    readonly List<GameObject> shownPrefabs = new List<GameObject>();

    void Awake()
    {
        Instance = this;
        Health = GetComponent<Health>();
        DamageSmoke.Attach(Health, 2.5f, 2f, 2.5f);
        Health.Damaged += OnDamaged;

        // The base is always on the player's side: green bar, and the turret never targets it.
        Health.team = Team.Player;
        // ...but it is still a solid building: the vehicle can't shoot or aim through it.
        Health.blocksFriendlyShots = true;

        animator = gameObject.AddComponent<BaseAnimator>();

        // The tier built in the hangar replaces the scene's one.
        if (stats != null && Progression.Level(stats) >= 1) tier = Mathf.Clamp(Progression.Level(stats), 1, BaseStats.MaxTier);

        // The attributes of the chosen loadout replace the scene's list (only unlocked ones, as many as the base has slots).
        // Index = slot, so an empty slot stays in the list as null.
        if (Progression.HasAttributes())
        {
            attributes.Clear();
            int slots = Progression.BaseSlots();
            List<string> ids = GameSession.Loadout.attributes;
            for (int i = 0; i < slots && i < ids.Count; i++)
            {
                BaseAttribute a = Progression.Loadout<BaseAttribute>(ids[i], out _);
                attributes.Add(attributes.Contains(a) ? null : a);
            }
        }

        if (stats == null)
        {
            Debug.LogError("PlayerBase has no BaseStats assigned, so it keeps the Health component's own numbers and does not repair.", this);
            return;
        }

        Current = Resolve();
        Health.Configure(Current.maxHealth, Current.armorPercent);

        // Built here, before the pathfinding grid is measured, so visuals with colliders count as obstacles.
        SyncVisuals();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (Health != null) Health.Damaged -= OnDamaged;
    }

    void OnDamaged(float amount)
    {
        Audio.Play(SoundBank.Instance.baseHit, transform.position, 1f, 0.3f);
        if (Time.unscaledTime < nextHitHaptic) return;
        nextHitHaptic = Time.unscaledTime + 0.5f;
        Haptics.Pulse(40);
    }

    void Update()
    {
        if (stats == null) return;

        // Every frame, so changing the tier, an attribute or the asset in Play Mode is live.
        Current = Resolve();
        Health.Configure(Current.maxHealth, Current.armorPercent);
        SyncVisuals();

        RepairTarget = null;
        HealingSelf = false;
        if (WaveManager.Instance != null && WaveManager.Instance.IsBreak)
            RepairDuringBreak(Time.deltaTime);
    }

    // An attribute's level is its tier. A scene attribute with no save level counts as tier 1.
    static int AttributeTier(BaseAttribute a) => Mathf.Clamp(Progression.Level(a), 1, BaseAttribute.MaxTier);

    // The tier's numbers with every installed attribute added on top.
    BaseStats.Resolved Resolve()
    {
        BaseStats.Resolved r = stats.AtTier(tier);

        foreach (BaseAttribute a in attributes)
        {
            if (a == null) continue;
            BaseAttribute.Tier t = a.At(AttributeTier(a));
            if (t == null) continue;
            r.maxHealth *= t.maxHealthMultiplier;
            r.armorPercent += t.armorBonus;
            r.breakRegenPercentPerSecond += t.breakRegenBonus;
            r.vehicleRepairPercentPerSecond += t.vehicleRepairBonus;
            r.repairRange += t.repairRangeBonus;
            r.lootChanceMultiplier *= t.lootChanceMultiplier;
        }

        r.armorPercent = Mathf.Clamp(r.armorPercent, 0f, 90f);
        return r;
    }

    // ---- Repairs -------------------------------------------------------------

    void RepairDuringBreak(float dt)
    {
        // The base itself.
        if (Current.breakRegenPercentPerSecond > 0f && Health.Current < Health.maxHealth)
        {
            Health.Heal(Health.maxHealth * Current.breakRegenPercentPerSecond * 0.01f * dt);
            if (baseGlow == null) baseGlow = HealGlow.For(gameObject);
            baseGlow.Pulse();
            RepairTarget = Health;
            HealingSelf = true;
        }

        // The vehicle, if it is close enough.
        if (Current.vehicleRepairPercentPerSecond <= 0f) return;

        if (vehicleHealth == null && Time.time >= nextVehicleSearch)
        {
            nextVehicleSearch = Time.time + 1f;
            VehicleController v = FindFirstObjectByType<VehicleController>();
            vehicleHealth = v != null ? v.GetComponent<Health>() : null;
        }
        if (vehicleHealth == null || !vehicleHealth.IsAlive) return;

        Vector3 d = vehicleHealth.transform.position - transform.position;
        d.y = 0f;
        if (d.magnitude <= Current.repairRange && vehicleHealth.Current < vehicleHealth.maxHealth)
        {
            vehicleHealth.Heal(vehicleHealth.maxHealth * Current.vehicleRepairPercentPerSecond * 0.01f * dt);
            if (vehicleGlow == null || vehicleGlow.gameObject != vehicleHealth.gameObject) vehicleGlow = HealGlow.For(vehicleHealth.gameObject);
            vehicleGlow.Pulse();
            RepairTarget = vehicleHealth;
        }
    }

    // ---- Visuals (tier model and attribute modules) -----------------------------

    // The visual prefab of an attribute's current tier (null if none).
    static GameObject CurrentVisual(BaseAttribute a)
    {
        if (a == null) return null;
        BaseAttribute.Tier t = a.At(AttributeTier(a));
        return t != null ? t.visualPrefab : null;
    }

    GameObject CurrentModel()
    {
        if (stats.tiers == null || stats.tiers.Length == 0) return null;
        return stats.tiers[Mathf.Clamp(tier - 1, 0, stats.tiers.Length - 1)].visualPrefab;
    }

    // Rebuilds everything when what is shown differs from what is wanted (another tier, or an attribute added, removed,
    // moved or upgraded). The check itself allocates nothing.
    void SyncVisuals()
    {
        GameObject wanted = CurrentModel();
        bool same = wanted == shownModel && attributes.Count == shownAttributes.Count;
        for (int i = 0; same && i < attributes.Count; i++)
            same = attributes[i] == shownAttributes[i] && CurrentVisual(attributes[i]) == shownPrefabs[i];
        if (!same) Rebuild(wanted);
    }

    void Rebuild(GameObject wanted)
    {
        foreach (GameObject module in modules) Remove(module);
        Remove(model);
        modules.Clear();
        shownAttributes.Clear();
        shownPrefabs.Clear();

        shownModel = wanted;
        model = wanted != null ? Instantiate(wanted, transform) : null;
        Transform modelRoot = model != null ? model.transform : null;
        Transform anchor = visualAnchor != null ? visualAnchor : transform;

        // Attribute i belongs to slot i (null = empty slot); on a model without that slot it is not shown.
        for (int i = 0; i < attributes.Count; i++)
        {
            BaseAttribute a = attributes[i];
            GameObject prefab = CurrentVisual(a);
            Transform slot = modelRoot != null ? LanderBaseVisual.FindDeep(modelRoot, "Base_Slot_" + (i + 1)) : null;
            GameObject module = null;
            if (prefab != null && slot != null)
            {
                if (a.ownSpot) module = Instantiate(prefab, anchor);
                else
                {
                    module = Instantiate(prefab, slot);
                    module.transform.localPosition = Vector3.zero;
                }
            }
            modules.Add(module);
            shownAttributes.Add(a);
            shownPrefabs.Add(prefab);
        }

        // A lid on the slot of an attribute that sits elsewhere; an unused slot stays open.
        for (int i = 0; modelRoot != null && i < BaseStats.MaxTier; i++)
        {
            Transform cap = LanderBaseVisual.FindDeep(modelRoot, "Base_Cap_" + (i + 1));
            if (cap != null) cap.gameObject.SetActive(i < attributes.Count && attributes[i] != null && attributes[i].ownSpot);
        }

        // Others that cache parts of the model.
        LanderBaseVisual lander = GetComponentInChildren<LanderBaseVisual>(true);
        if (lander != null) lander.Forget();
        if (baseGlow != null) baseGlow.Recache();
        animator.Refresh(modelRoot, modules, shownAttributes);
    }

    // Hidden at once, because Destroy only happens at the end of the frame.
    static void Remove(GameObject go)
    {
        if (go == null) return;
        go.SetActive(false);
        Destroy(go);
    }
}
