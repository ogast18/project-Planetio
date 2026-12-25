using UnityEngine;

// A simple bullet. It moves itself and checks what is in front of it every frame,
// so it needs no Rigidbody and no collider of its own.
public class Projectile : MonoBehaviour
{
    public float radius = 0.15f;   // how fat the bullet is for hit detection

    [SerializeField, Tooltip("How long the bullet trail lasts, in seconds")] float trailTime = 0.3f;
    [SerializeField, Tooltip("Thickness in metres that sets the trail width and how big the impact is (not the model's size)")]
    float visualSize = 0.2f;
    [SerializeField, Tooltip("Colour of the trail, and of the splash for alien shots")] Color glow = Vfx.PlayerFire;
    [SerializeField, Tooltip("Degrees per second the model turns around its flight direction (lumpy globs)")] float spin;

    static readonly Collider[] overlapBuffer = new Collider[16];
    static readonly RaycastHit[] sweepBuffer = new RaycastHit[16];

    Vector3 direction;
    float speed;
    float damage;
    float knockback;               // shove speed given to whatever it hits (0 = none)
    float armorPenetration;        // fraction of the target's armor this bullet ignores (0 to 1)
    AnimationCurve damageFalloff;  // damage multiplier along the flight (null = full damage all the way)
    float totalRange;              // how far it can fly, to turn distance travelled into 0..1 for the curve

    // The prefab's own size, so every launch can scale from it (a reused bullet may have had another size last time).
    Vector3 baseScale;
    float baseRadius;
    float[] baseTrailWidth;
    float hitRadius;               // how fat it is for hit detection right now (radius x size)
    float launchSize;              // visualSize at this launch's size, picks how big the impact explosion is
    System.Action<float, Vector3> onDamageDealt;   // told (damage, where it was fired from) when it hurts something
    Vector3 launchPosition;
    float remainingDistance;
    Team ownerTeam;
    Rigidbody ignoreBody;          // the shooter's own body, never hit by its own bullets
    Health ignoreHealth;           // a friendly solid thing the bullet flies through (the base, for shots from its roof)
    bool startChecked;
    TrailRenderer[] trails;

    // Set by the ProjectilePool, which owns the bullet's life.
    [System.NonSerialized] public Projectile PrefabKey;   // the prefab this bullet was made from
    [System.NonSerialized] public bool InPool;            // true while it is waiting unused

    void Awake()
    {
        // Prefabs have no trail of their own, so every bullet gets one here (once: bullets are pooled).
        if (GetComponentInChildren<TrailRenderer>(true) == null) AddTrail();
        trails = GetComponentsInChildren<TrailRenderer>(true);

        baseScale = transform.localScale;
        baseRadius = radius;
        hitRadius = radius;
        launchSize = visualSize;
        baseTrailWidth = new float[trails.Length];
        for (int i = 0; i < trails.Length; i++) baseTrailWidth[i] = trails[i].widthMultiplier;
    }

    void AddTrail()
    {
        Material mat = Vfx.TrailMaterial;
        if (mat == null) return;

        // A glowing streak, wider than the bullet, pale at its head and ending in a sharp point.
        var trail = gameObject.AddComponent<TrailRenderer>();
        trail.sharedMaterial = mat;
        trail.time = trailTime;
        trail.minVertexDistance = 0.05f;
        trail.numCapVertices = 0;
        trail.alignment = LineAlignment.View;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.widthMultiplier = visualSize * 1.8f;
        trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);

        var fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.Lerp(glow, Color.white, 0.35f), 0f), new GradientColorKey(glow, 0.25f), new GradientColorKey(glow, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.5f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = fade;
    }

    // The pool calls this every time the bullet is handed out, so a reused bullet starts clean.
    public void OnSpawned()
    {
        InPool = false;
        startChecked = false;
        for (int i = 0; i < trails.Length; i++) trails[i].Clear();   // no streak from where it was last
    }

    // The pool calls this when the bullet goes back, so it doesn't hold on to the shooter.
    public void OnDespawned()
    {
        InPool = true;
        onDamageDealt = null;
        ignoreBody = null;
        ignoreHealth = null;
    }

    // Instead of Destroy: gives the bullet back to the pool.
    void Despawn() { ProjectilePool.Release(this); }

    // The damage this bullet would deal right now: full damage, scaled by the falloff curve for how far it has flown.
    float DamageNow()
    {
        if (damageFalloff == null || damageFalloff.length == 0 || totalRange <= 0f) return damage;

        float flown = Mathf.Clamp01((totalRange - remainingDistance) / totalRange);
        return damage * Mathf.Max(0f, damageFalloff.Evaluate(flown));
    }

    public void Launch(Vector3 dir, float speed, float damage, float range, Team ownerTeam, Rigidbody ignoreBody = null, float knockback = 0f,
                       System.Action<float, Vector3> onDamageDealt = null, float armorPenetration = 0f,
                       AnimationCurve damageFalloff = null, float size = 1f, Health ignoreHealth = null)
    {
        this.ignoreHealth = ignoreHealth;
        this.onDamageDealt = onDamageDealt;
        this.armorPenetration = armorPenetration;
        this.damageFalloff = damageFalloff;

        // Size: scales the look, the trail and how wide it hits. Always from the prefab's own size.
        float scale = Mathf.Max(0.05f, size);
        transform.localScale = baseScale * scale;
        hitRadius = baseRadius * scale;
        launchSize = visualSize * scale;
        for (int i = 0; i < trails.Length; i++) trails[i].widthMultiplier = baseTrailWidth[i] * scale;
        launchPosition = transform.position;
        direction = dir.normalized;
        this.speed = speed;
        this.damage = damage;
        this.remainingDistance = range;
        totalRange = range;
        this.ownerTeam = ownerTeam;
        this.ignoreBody = ignoreBody;
        this.knockback = knockback;
    }

    void Update()
    {
        if (spin != 0f) transform.Rotate(0f, 0f, spin * Time.deltaTime);   // direction is kept apart, so this is only looks

        // Sweeps ignore anything the bullet already starts inside of. That let bullets fly straight
        // through an enemy or wall they were fired from point blank, so check the start position first.
        if (!startChecked)
        {
            startChecked = true;
            if (HitSomethingAtStart()) return;
        }

        float step = speed * Time.deltaTime;

        // Every hit along the step, not only the first: if the first is something the bullet flies through (the shooter,
        // a friend), an enemy right behind it must not be skipped. Colliders the bullet is already inside (an enemy that
        // walked into it between frames) come back too, at distance 0.
        int n = Physics.SphereCastNonAlloc(transform.position, hitRadius, direction, sweepBuffer, step,
                                           Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);   // flies on over drops
        int nearest = -1;
        Health health = null;
        for (int i = 0; i < n; i++)
        {
            if (nearest >= 0 && sweepBuffer[i].distance >= sweepBuffer[nearest].distance) continue;

            Collider c = sweepBuffer[i].collider;
            if (ignoreBody != null && c.attachedRigidbody == ignoreBody) continue;

            // Same team: fly through, unless it is solid for friends (the base). Anything else stops the bullet.
            Health h = c.GetComponentInParent<Health>();
            if (h != null && (h == ignoreHealth || (h.team == ownerTeam && !h.blocksFriendlyShots))) continue;

            nearest = i;
            health = h;
        }

        if (nearest >= 0)
        {
            if (health != null && health.team != ownerTeam)
            {
                float dealt = DamageNow();
                health.TakeDamage(dealt, direction, knockback, armorPenetration);
                onDamageDealt?.Invoke(dealt, launchPosition);
            }
            Impact(health, transform.position + direction * sweepBuffer[nearest].distance);
            Despawn();
            return;
        }

        transform.position += direction * step;
        remainingDistance -= step;
        if (remainingDistance <= 0f) Despawn();
    }

    // Hit sound and sparks. Aliens (Enemy team) squelch, everything else (armour, vehicles, walls, the base) clanks.
    // A hit on a friendly solid thing or a plain wall passes null or a friendly Health, so it clanks too.
    void Impact(Health target, Vector3 point)
    {
        SoundBank bank = SoundBank.Instance;
        Audio.Play(target != null && target.team == Team.Enemy ? bank.bulletHitFlesh : bank.bulletHitMetal, point, bank.hitVolume);
        // Alien shots splash in their own colour instead of exploding.
        if (ownerTeam == Team.Enemy)
        {
            Vfx.Play(Vfx.Kind.HitSpark, point, glow);
            Vfx.Play(Vfx.Kind.Death, point, glow, launchSize * 5f);
            return;
        }
        Vfx.Play(Vfx.Kind.HitSpark, point);
        // Small bullets (minigun) only pop; bigger ones explode, sized by the bullet.
        if (launchSize < 0.25f) Vfx.Play(Vfx.Kind.Fireball, point, launchSize * 3f);
        else Vfx.Blast(point, Mathf.Clamp(launchSize * 4f, 0.7f, 2.4f));
    }

    // True if the bullet was already touching something when it appeared (and was used up by it).
    bool HitSomethingAtStart()
    {
        int n = Physics.OverlapSphereNonAlloc(transform.position, hitRadius, overlapBuffer, Physics.DefaultRaycastLayers,
                                              QueryTriggerInteraction.Ignore);
        Health target = null;
        bool blocked = false;

        for (int i = 0; i < n; i++)
        {
            Collider c = overlapBuffer[i];
            if (ignoreBody != null && c.attachedRigidbody == ignoreBody) continue;

            Health h = c.GetComponentInParent<Health>();
            if (h != null && h == ignoreHealth) continue;                                 // the base it was fired from
            if (h != null && h.team == ownerTeam && !h.blocksFriendlyShots) continue;     // friendly: ignore
            if (h != null && h.team == ownerTeam) { blocked = true; continue; }          // friendly but solid (the base)

            if (h != null) target = h;     // an enemy wins over a wall it is standing against
            else blocked = true;
        }

        if (target != null)
        {
            float dealt = DamageNow();
            target.TakeDamage(dealt, direction, knockback, armorPenetration);
            onDamageDealt?.Invoke(dealt, launchPosition);
        }
        if (target != null || blocked)
        {
            Impact(target, transform.position);
            Despawn();
            return true;
        }
        return false;
    }
}
