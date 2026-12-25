using System;
using System.Collections.Generic;
using UnityEngine;

// Neutral: things both sides can damage but nobody targets, e.g. breakable walls.
public enum Team { Player, Enemy, Neutral }

// Hit points for anything that can be shot: enemies, the base, and the vehicle.
// Every Health registers itself in Health.All so turrets can find targets without layers or physics queries.
// It also gets a health bar (red for enemies, green for allies) and shows floating damage numbers.
public class Health : MonoBehaviour
{
    // All living things with Health right now.
    public static readonly List<Health> All = new List<Health>();

    [Header("Stats (tune these)")]
    public Team team = Team.Enemy;
    public float maxHealth = 100f;
    [Range(0f, 90f)] public float armorPercent = 0f;  // percentage of damage that is ignored
    public float radius = 0.6f;                       // rough size, used by turrets to judge "is it in my cone"
    [Tooltip("Solid for its own team's bullets and aim cone too (the base): they stop at it without hurting it")]
    public bool blocksFriendlyShots;

    [Header("Display")]
    public bool showBar = true;
    public float barOffset = 55f;      // how far above the object the bar floats (screen units, bigger objects need more)
    public float barWidth = 90f;       // bar width (screen units)
    public bool showDamageNumbers = true;
    public bool showHealNumbers = true;   // floating green "+amount" when healed (the base's repairs and regeneration)
    [Min(0.1f), Tooltip("Healing happens a little every frame, so it is added up and shown as one number every this many seconds")]
    public float healNumberInterval = 0.5f;

    [Header("Feedback")]
    public bool hitPunch = true;       // small scale pulse when hit (turn off for the vehicle and for enemies hit by fast-firing turrets)
    public bool destroyOnDeath = true;

    public float Current { get; private set; }
    // Set while an enemy is still coming out of its entrance (see Emerger): alive and counted, but nothing
    // targets it or can hurt it (Kill still does).
    [NonSerialized] public bool untouchable;
    // Set until it is really out. In the visible part of a cave it is still emerging, but can already be hurt.
    [NonSerialized] public bool emerging;
    public bool IsAlive => Current > 0f;
    public event Action<Health> Died;
    public event Action<float> Damaged;    // fires with the damage really applied (after armor), also on the killing hit
    public event Action<Vector3> Pushed;   // fires with the shove velocity when a hit has knockback

    Vector3 baseScale;
    float punch;
    float healPending;     // health restored since the last "+amount" number
    float healTimer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); }

    void Awake()
    {
        Current = maxHealth;
        baseScale = transform.localScale;
    }

    void OnEnable()
    {
        All.Add(this);

        // A dead enemy coming back from the GameObjectPool: start a fresh life. (On the very first enable Current
        // is already full, so nothing happens.)
        if (!IsAlive)
        {
            Current = maxHealth;
            punch = 0f;
            healPending = 0f;
            healTimer = 0f;
            transform.localScale = baseScale;
        }
    }
    void OnDisable() { All.Remove(this); untouchable = emerging = false; }

    void Start()
    {
        if (showBar) WorldUI.Instance.AddBar(this);
    }

    // Called by a stats asset (hull, later enemies) to set max health and armor.
    // Keeps the same health percentage, so leveling up mid-fight doesn't heal or hurt.
    public void Configure(float newMaxHealth, float newArmorPercent)
    {
        armorPercent = Mathf.Clamp(newArmorPercent, 0f, 90f);
        if (Mathf.Approximately(newMaxHealth, maxHealth)) return;

        float ratio = maxHealth > 0f ? Current / maxHealth : 1f;
        maxHealth = newMaxHealth;
        Current = Mathf.Min(maxHealth, ratio * maxHealth);
    }

    // hitDirection, knockback and armorPenetration are optional: TakeDamage(10) still works,
    // with no push and no penetration. armorPenetration is the fraction of this target's armor the hit ignores.
    public void TakeDamage(float amount, Vector3 hitDirection = default, float knockback = 0f, float armorPenetration = 0f)
    {
        if (!IsAlive || untouchable) return;

        float applied = DamageCalc.Apply(amount, armorPercent, armorPenetration);
        Current -= applied;
        punch = 1f;
        Damaged?.Invoke(applied);

        if (showDamageNumbers) WorldUI.Instance.ShowDamage(this, applied);

        if (Current <= 0f)
        {
            Die();
        }
        else if (knockback > 0f)
        {
            hitDirection.y = 0f;
            if (hitDirection.sqrMagnitude > 0.0001f)
                Pushed?.Invoke(hitDirection.normalized * knockback);
        }
    }

    // Restores health up to the maximum (used by the base's repairs between waves). Does nothing once dead.
    // What was really restored is added up and shown as a green "+amount" number now and then.
    public void Heal(float amount)
    {
        if (!IsAlive || amount <= 0f) return;

        float before = Current;
        Current = Mathf.Min(maxHealth, Current + amount);
        healPending += Current - before;
    }

    // Instant death with no armor and no damage number (e.g. a kamikaze enemy that explodes).
    public void Kill()
    {
        if (!IsAlive) return;
        Die();
    }

    void Die()
    {
        Current = 0f;
        Died?.Invoke(this);
        // Pooled enemies are switched off for reuse; anything else is destroyed. Died was invoked first, because
        // switching off is immediate (unlike Destroy).
        if (destroyOnDeath && !GameObjectPool.Release(gameObject)) Destroy(gameObject);
    }

    // Shows the healing added up so far as one number, about every healNumberInterval seconds.
    // Less than 1 point waits and keeps adding up, so slow healing doesn't make a stream of "+0.2".
    void UpdateHealNumber()
    {
        if (healPending <= 0f) { healTimer = 0f; return; }

        healTimer += Time.deltaTime;
        if (healTimer < healNumberInterval || healPending < 1f) return;

        if (showHealNumbers) WorldUI.Instance.ShowHeal(this, healPending);
        healPending = 0f;
        healTimer = 0f;
    }

    void Update()
    {
        UpdateHealNumber();

        if (!hitPunch || punch <= 0f) return;

        punch = Mathf.MoveTowards(punch, 0f, Time.deltaTime * 6f);
        transform.localScale = baseScale * (1f + 0.2f * punch);
    }
}
