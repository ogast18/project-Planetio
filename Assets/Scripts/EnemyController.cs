using System.Collections.Generic;
using UnityEngine;

// A smarter enemy. It walks toward the base along a route that goes around walls (see NavGrid),
// keeps away from other enemies, and sidesteps and re-plans if it stops making progress.
// If the vehicle comes close it drops everything and goes after the vehicle instead,
// then returns to the base when the vehicle gets far away again.
// How it fights depends on its EnemyStats asset: Melee hits, Ranged shoots, Kamikaze explodes.
// It also learns: it tells the NavGrid where it dealt damage, where it died for nothing and where it got
// stuck, and plans its routes around that (how much it cares is Risk Aversion in its EnemyStats).
// Put this on the Enemy object (together with a Health component).
[RequireComponent(typeof(Rigidbody))]
public class EnemyController : MonoBehaviour
{
    static readonly List<EnemyController> All = new List<EnemyController>();
    const float BigEnough = 1.5f;           // this many times wider than another enemy = not pushed aside by it

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); }

    [Header("Stats")]
    public EnemyStats stats;                // drag the enemy's stats asset here (e.g. Warrior)
    [Tooltip("Wave / planet scaling. 1 = the asset's numbers")]
    public float healthMultiplier = 1f;
    public float damageMultiplier = 1f;

    [Header("Navigation (tune these)")]
    public float waypointReach = 0.5f;      // how close counts as "arrived" at a waypoint
    public float separationRadius = 1.2f;   // enemies closer than this push each other apart
    public float separationStrength = 0.8f;
    public float stuckTime = 0.8f;          // seconds without progress before it tries another way out
    public float baseRepathInterval = 1.5f; // how often it re-plans the route to the base
    public float chaseRepathInterval = 0.4f;// how often it re-plans while chasing the vehicle

    [Header("Knockback")]
    public float pushDeceleration = 30f;    // how fast a shove fades (units/sec²). Higher = shorter shove

    [Header("Effects and setup")]
    public float projectileHeight = 0.6f;   // height bullets fly at (Ranged enemies)

    Rigidbody rb;

    // For EnemyVisual: a melee hit landed or a ranged shot was fired (the animation plays at that moment).
    public event System.Action Attacked;
    public bool Chasing => chasing;

    // Set by abilities (the boss winding up its slam): stands still and does not attack meanwhile.
    [System.NonSerialized] public bool holdStill;
    // Set by abilities (the boss below 25% health): multiplies the walking speed.
    [System.NonSerialized] public float speedMultiplier = 1f;
    Health health;
    EnemyStats.Resolved s;                  // this step's stats (multipliers applied)
    Vector3 pushVelocity;
    float yaw;
    float attackTimer;
    bool exploded;
    bool wasBlocked;                        // was a wall blocking the shot last step?

    // Learning
    float damageDealt;                      // total damage this enemy has dealt in its life
    float idleTimer;                        // seconds standing still without being able to attack
    Vector3 prevPos;
    System.Action<float, Vector3> reportHit;   // handed to our bullets so they can tell us when they hurt something

    VehicleController vehicle;
    Health vehicleHealth;
    float nextVehicleSearch;
    bool chasing;
    Health currentTarget;

    readonly List<Vector3> path = new List<Vector3>();
    int pathIndex;
    float repathTimer;

    Vector3 lastProgressPos;
    float progressTimer;
    float escapeTimer;
    Vector3 escapeDir;

    readonly RaycastHit[] hitBuffer = new RaycastHit[16];

    Team MyTeam => health != null ? health.team : Team.Enemy;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        health = GetComponent<Health>();
        reportHit = CreditDamage;
        // For good, not per enable: it can be killed while Emerger has this script switched off.
        if (health != null)
        {
            health.Pushed += OnPushed;
            health.Died += OnDied;
        }
        if (stats != null && stats.mechanical) DamageSmoke.Attach(health, health.radius, health.radius);

        // Set here so you don't have to configure the Rigidbody by hand.
        rb.useGravity = false;
        rb.constraints = RigidbodyConstraints.FreezePositionY
                       | RigidbodyConstraints.FreezeRotationX
                       | RigidbodyConstraints.FreezeRotationZ;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.linearDamping = 0f;
        rb.angularDamping = 0f;

        if (stats == null)
            Debug.LogError("EnemyController has no EnemyStats assigned, so this enemy will not act.", this);
        RefreshStats();
    }

    // Everything that belongs to one life. Runs on every enable, so an enemy reused from the GameObjectPool starts clean.
    void ResetState()
    {
        yaw = transform.eulerAngles.y;
        holdStill = false;
        speedMultiplier = 1f;
        attackTimer = stats != null ? s.attackInterval : 1f;
        repathTimer = Random.value * baseRepathInterval;   // so enemies don't all plan on the same frame
        lastProgressPos = transform.position;
        prevPos = transform.position;
        exploded = false;
        wasBlocked = false;
        damageDealt = 0f;
        idleTimer = 0f;
        pushVelocity = Vector3.zero;
        chasing = false;
        currentTarget = null;
        path.Clear();
        pathIndex = 0;
        progressTimer = 0f;
        escapeTimer = 0f;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
    }

    void OnEnable()
    {
        ResetState();
        All.Add(this);
    }

    void OnDisable()
    {
        All.Remove(this);
    }

    void OnPushed(Vector3 velocity) { pushVelocity = velocity * (1f - s.knockbackResistance); }

    // Died without dealing damage = a bad place to go. The NavGrid works out how bad.
    void OnDied(Health h)
    {
        if (stats == null || health.untouchable) return;   // unseen: killed with the boss before it came out

        // Shot inside a cave: the loot lies in front of it, where the vehicle can reach it.
        Vector3 ground = health.emerging ? Emerger.For(gameObject).ExitPoint : transform.position;
        NavGrid.Instance.RecordDeath(ground, damageDealt, s.damage);
        LootPickup.Drop(stats, ground);   // also when a kamikaze blew itself up: it still died

        // A kamikaze that blew itself up already played its explosion.
        if (exploded) return;
        Vector3 pos = transform.position;
        Audio.Play(stats.deathSound != null && stats.deathSound.Length > 0 ? stats.deathSound : SoundBank.Instance.enemyDeathAlien, pos);
        Vfx.Play(Vfx.Kind.Death, pos, stats.deathColor, health.radius * 1.8f);
        if (stats.mechanical) Vfx.Blast(pos, health.radius * 1.6f);   // machines blow up, living enemies just fall
    }

    // Kamikaze: touching the vehicle or the base sets it off, whatever the distance check says. Without this, a big
    // collider can hold it just outside its explode range, so it sits on the target without ever blowing up.
    void OnCollisionEnter(Collision c) { ExplodeOnContact(c); }
    void OnCollisionStay(Collision c) { ExplodeOnContact(c); }

    void ExplodeOnContact(Collision c)
    {
        if (!enabled || stats == null || exploded || s.attackType != EnemyStats.AttackType.Kamikaze) return;

        Health other = c.collider.GetComponentInParent<Health>();
        // Neutral things (breakable walls) don't set it off: only the vehicle and the base do. The blast itself
        // still hurts a wall inside its radius.
        if (other != null && other != health && other.team != MyTeam && other.team != Team.Neutral && other.IsAlive)
            Explode();
    }

    // Called whenever this enemy (or one of its bullets) deals damage.
    void CreditDamage(float amount, Vector3 from)
    {
        damageDealt += amount;
        NavGrid.Instance.RecordDamage(from, amount);
    }

    // For the spawner: make this enemy stronger (e.g. later waves, boosted planets).
    public void SetScaling(float health, float damage)
    {
        healthMultiplier = health;
        damageMultiplier = damage;
        RefreshStats();
    }

    // Reads the asset (so Play Mode tuning is live) and gives Health its max health and armor.
    void RefreshStats()
    {
        if (stats == null) return;
        s = stats.Get(healthMultiplier, damageMultiplier);
        if (health != null) health.Configure(s.maxHealth, s.armorPercent);
    }

    void FixedUpdate()
    {
        if (stats == null) return;
        RefreshStats();

        float dt = Time.fixedDeltaTime;

        if (holdStill)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            return;
        }

        // The current shove (fades out over time). Added on top of normal movement below.
        Vector3 push = pushVelocity;
        pushVelocity = Vector3.MoveTowards(pushVelocity, Vector3.zero, pushDeceleration * dt);

        Health target = PickTarget();
        if (target == null)
        {
            // Nothing left to attack.
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            return;
        }

        // New target: forget the old route.
        if (target != currentTarget)
        {
            currentTarget = target;
            path.Clear();
            pathIndex = 0;
            repathTimer = 0f;
        }

        bool targetIsVehicle = target == vehicleHealth;
        Vector3 pos = transform.position;
        Vector3 targetPos = target.transform.position;
        Vector3 to = targetPos - pos;
        to.y = 0f;
        float dist = to.magnitude;
        float stopDistance = target.radius + s.attackRange;

        // How fast it actually moved since the last step (used to notice it is stuck).
        float speedNow = (pos - prevPos).magnitude / dt;
        prevPos = pos;

        // Walking speed right now: mud slows it. The "am I stuck" checks use the same number, so a slow walk
        // through mud is not mistaken for being stuck.
        float speed = (MudZone.IsMud(pos) ? s.speed * s.mudSpeedMultiplier : s.speed) * speedMultiplier;

        // Shooters need a clear line even to the base; everyone needs one to reach the vehicle.
        bool needsLineOfSight = targetIsVehicle || s.attackType == EnemyStats.AttackType.Ranged;

        // In range but a wall is in the way: it cannot attack from here, it has to move to find a clear line.
        bool inRange = dist <= stopDistance;
        bool blocked = inRange && needsLineOfSight && StaticBlocked(pos, targetPos, target);

        if (blocked && !wasBlocked) repathTimer = 0f;   // plan a new route right away
        wasBlocked = blocked;

        // In range, and (when needed) no wall between us: attack.
        if (inRange && !blocked)
        {
            rb.linearVelocity = push;
            Face(to, dt);
            idleTimer = 0f;

            if (s.attackType == EnemyStats.AttackType.Kamikaze)
            {
                Explode();
                return;
            }

            attackTimer -= dt;
            if (attackTimer <= 0f)
            {
                attackTimer = s.attackInterval;
                if (s.attackType == EnemyStats.AttackType.Ranged)
                {
                    Shoot(to, dist);
                }
                else
                {
                    Audio.Play(stats.attackSound, pos);
                    target.TakeDamage(s.damage);
                    CreditDamage(s.damage, pos);
                }
                Attacked?.Invoke();
            }

            progressTimer = 0f;
            lastProgressPos = pos;
            return;
        }

        // Standing around unable to attack (stuck behind a wall, for example) is a bad place to be.
        if (speedNow < speed * 0.2f)
        {
            idleTimer += dt;
            if (idleTimer >= NavGrid.Instance.IdleSeconds)
            {
                idleTimer = 0f;
                NavGrid.Instance.RecordFruitless(pos);
            }
        }
        else
        {
            idleTimer = 0f;
        }

        // Plan a route now and then.
        repathTimer -= dt;
        if (repathTimer <= 0f)
        {
            repathTimer = targetIsVehicle ? chaseRepathInterval : baseRepathInterval;

            // The route ends where the enemy is in range AND (for shooters and when chasing) has a clear line.
            // lineEndIgnore: the target's own size, so a big target like the base doesn't block its own view.
            float lineEndIgnore = Mathf.Max(1.2f, target.radius + 0.6f);

            if (!NavGrid.Instance.FindPath(pos, targetPos, stopDistance * 0.85f, needsLineOfSight, path,
                                           lineEndIgnore, s.riskAversion, 1f / s.mudSpeedMultiplier))
                path.Clear();
            pathIndex = 0;
        }

        // A detonator beeps while it chases the vehicle, as a warning: twice per attack interval at the edge of its chase
        // range, and faster as it closes in, up to about 12 beeps a second right before it blows up.
        // The beep rate follows the distance every step (not only at each beep), because the chase lasts only a
        // second or two: a gap chosen when it was still far away would last until it explodes.
        if (chasing && s.attackType == EnemyStats.AttackType.Kamikaze)
        {
            float near = Mathf.Clamp01((dist - stopDistance) / Mathf.Max(0.1f, s.chaseRange - stopDistance));   // 0 = touching
            attackTimer -= dt / Mathf.Lerp(0.08f, s.attackInterval * 0.5f, near);
            if (attackTimer <= 0f)
            {
                attackTimer = 1f;
                Audio.Play(stats.attackSound, pos);
            }
        }

        Vector3 desired = FollowPath(pos, to);
        Vector3 move = desired;

        if (escapeTimer > 0f)
        {
            // Sidestepping out of a jam.
            escapeTimer -= dt;
            move = (escapeDir + desired * 0.2f).normalized;
        }
        else
        {
            move += Separation(pos) * separationStrength;
        }

        if (move.sqrMagnitude > 0.0001f) move.Normalize();

        rb.linearVelocity = move * speed + push;
        Face(move, dt);
        CheckStuck(pos, desired, speed, dt);
    }

    // ---- Attacks ------------------------------------------------------------------

    // Ranged: fires one projectile toward the target, with a random spread.
    void Shoot(Vector3 toTarget, float distance)
    {
        if (stats.projectilePrefab == null)
        {
            Debug.LogWarning("Ranged enemy has no Projectile Prefab in its EnemyStats.", this);
            return;
        }
        if (toTarget.sqrMagnitude < 0.0001f) return;

        float half = s.projectileSpread * 0.5f;
        Vector3 dir = Quaternion.Euler(0f, Random.Range(-half, half), 0f) * toTarget.normalized;

        float bodyRadius = health != null ? health.radius : 0.5f;
        Vector3 center = transform.position;
        center.y = projectileHeight;
        Vector3 spawn = center + dir * (bodyRadius + 0.2f);

        Projectile p = ProjectilePool.Get(stats.projectilePrefab, spawn, Quaternion.LookRotation(dir));
        p.Launch(dir, s.projectileSpeed, s.damage, distance + 4f, MyTeam, rb, 0f, reportHit, 0f, null, s.projectileSize);
        Audio.Play(stats.attackSound, spawn);
    }

    // Kamikaze: damages everything of the other team inside the blast, then dies.
    void Explode()
    {
        if (exploded) return;
        exploded = true;

        Vector3 center = transform.position;
        float dealt = 0f;

        for (int i = Health.All.Count - 1; i >= 0; i--)
        {
            Health h = Health.All[i];
            if (h == health || h.team == MyTeam || !h.IsAlive || h.untouchable) continue;

            Vector3 d = h.transform.position - center;
            d.y = 0f;
            if (d.magnitude - h.radius <= s.explosionRadius)
            {
                if (h == vehicleHealth) Haptics.Pulse(60);   // before the damage, so it wins over the vehicle's own short pulse
                h.TakeDamage(s.damage);
                dealt += s.damage;
            }
        }

        // Counted before dying, so a detonator that blew up on its target is not treated as wasted.
        if (dealt > 0f) CreditDamage(dealt, center);

        Audio.Play(SoundBank.Instance.explosion, center);
        Vfx.Blast(center, s.explosionRadius);

        if (health != null) health.Kill();
        else Destroy(gameObject);
    }

    // ---- Choosing who to go after ------------------------------------------------

    Health PickTarget()
    {
        PlayerBase b = PlayerBase.Instance;
        Health baseHealth = (b != null && b.Health.IsAlive) ? b.Health : null;

        // Find the vehicle (a few times a second at most, until we have it).
        if (vehicle == null && Time.time >= nextVehicleSearch)
        {
            nextVehicleSearch = Time.time + 1f;
            vehicle = FindFirstObjectByType<VehicleController>();
            vehicleHealth = vehicle != null ? vehicle.GetComponent<Health>() : null;
        }

        if (vehicleHealth != null && vehicleHealth.IsAlive)
        {
            Vector3 d = vehicleHealth.transform.position - transform.position;
            d.y = 0f;
            float dist = d.magnitude;

            // Two distances (start / give up) so it doesn't flicker between targets at the edge.
            if (!chasing && dist <= s.chaseRange) chasing = true;
            else if (chasing && dist > s.loseRange) chasing = false;
        }
        else
        {
            chasing = false;
        }

        return chasing ? vehicleHealth : baseHealth;
    }

    // ---- Moving --------------------------------------------------------------------

    Vector3 FollowPath(Vector3 pos, Vector3 toTarget)
    {
        while (pathIndex < path.Count)
        {
            Vector3 w = path[pathIndex] - pos;
            w.y = 0f;
            if (w.magnitude < waypointReach) { pathIndex++; continue; }
            return w.normalized;
        }

        // No route (or it is finished): walk straight at the target.
        return toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : Vector3.zero;
    }

    // Pushes away from other enemies that are too close, so they spread out instead of piling up.
    // The real sizes count, so small ones keep clear of the boss, and a much bigger one does not give way to them.
    Vector3 Separation(Vector3 pos)
    {
        Vector3 push = Vector3.zero;
        float mine = health != null ? health.radius : 0.6f;
        for (int i = 0; i < All.Count; i++)
        {
            EnemyController e = All[i];
            if (e == this) continue;

            float theirs = e.health != null ? e.health.radius : 0.6f;
            if (mine > theirs * BigEnough) continue;

            Vector3 d = pos - e.transform.position;
            d.y = 0f;
            float m = d.magnitude;
            float range = Mathf.Max(separationRadius, mine + theirs);
            if (m > 0.001f && m < range)
                push += d / m * (1f - m / range);
        }
        return push;
    }

    // If it hasn't gone anywhere for a while, sidestep one way for a moment and plan a new route.
    void CheckStuck(Vector3 pos, Vector3 desired, float speed, float dt)
    {
        progressTimer += dt;
        if (progressTimer < stuckTime) return;

        float moved = Vector3.Distance(pos, lastProgressPos);
        progressTimer = 0f;
        lastProgressPos = pos;

        if (moved < speed * stuckTime * 0.25f)
        {
            Vector3 side = new Vector3(desired.z, 0f, -desired.x) * (Random.value < 0.5f ? 1f : -1f);
            escapeDir = (side - desired * 0.3f).normalized;
            escapeTimer = 0.6f;
            repathTimer = 0f;
        }
    }

    void Face(Vector3 dir, float dt)
    {
        if (dir.sqrMagnitude > 0.0001f)
        {
            float targetYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            yaw = Mathf.MoveTowardsAngle(yaw, targetYaw, s.turnSpeed * dt);
        }
        rb.MoveRotation(Quaternion.Euler(0f, yaw, 0f));
        rb.angularVelocity = Vector3.zero;
    }

    // True if a fixed wall or obstacle is between two points (moving things don't count).
    // The target itself never counts as a wall (the base has no Rigidbody, so it would otherwise block its own attackers).
    bool StaticBlocked(Vector3 a, Vector3 b, Health ignore)
    {
        a.y = 0.6f;
        b.y = 0.6f;
        Vector3 d = b - a;
        float len = d.magnitude;
        if (len < 0.01f) return false;

        int n = Physics.RaycastNonAlloc(a, d / len, hitBuffer, len, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);   // sight crosses drops
        for (int i = 0; i < n; i++)
        {
            Collider c = hitBuffer[i].collider;
            if (c.attachedRigidbody != null) continue;
            if (ignore != null && c.GetComponentInParent<Health>() == ignore) continue;
            return true;
        }
        return false;
    }
}
