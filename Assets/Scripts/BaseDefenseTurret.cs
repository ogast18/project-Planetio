using UnityEngine;

// A gun on the roof of the player base: turns toward the nearest enemy in range and shoots it.
// It lives on a base attribute's visual prefab, which PlayerBase spawns under the base.
// All gun numbers come from a TurretStats asset (the same one a vehicle turret uses) at a fixed level.
public class BaseDefenseTurret : MonoBehaviour
{
    [Header("Gun")]
    [SerializeField, Tooltip("The gun's numbers: damage, fire rate, range, bullet...")] TurretStats stats;
    [SerializeField, Range(1, TurretStats.MaxLevel), Tooltip("Level of the stats to use (T1 = 1, T2 = 11, T3 = 21)")] int level = 1;
    [SerializeField, Min(0), Tooltip("Bullets prepared in advance so the first shots don't have to create any")] int prewarm = 10;

    [Header("Parts")]
    [SerializeField, Tooltip("The part that turns (yaw only)")] Transform head;
    [SerializeField, Tooltip("Where bullets and the flash appear")] Transform muzzle;
    [SerializeField, Tooltip("Turns the model so its barrels (local -Z) face the aim. Same idea as TurretVisual.modelYaw")] float modelYaw = 180f;

    [Header("Behaviour")]
    [SerializeField, Tooltip("Degrees per second of the slow scan while there is no target")] float idleTurnSpeed = 20f;
    [SerializeField, Tooltip("Aim this far above the target's position, so shots hit its body")] float aimHeight = 0.6f;
    [SerializeField, Min(0.05f), Tooltip("Seconds between target searches")] float retargetInterval = 0.2f;
    [SerializeField, Range(1f, 90f), Tooltip("Fires only when the head is within this many degrees of the target")] float fireAngle = 12f;

    TurretStats.Resolved s;
    PlayerBase playerBase;
    Health baseHealth;
    Health target;
    float yaw;                 // where the head aims, in world degrees (0 = world +Z)
    float cooldown;
    float nextSearch;

    void Start()
    {
        if (stats == null || stats.projectilePrefab == null || head == null || muzzle == null)
        {
            Debug.LogError("BaseDefenseTurret: needs stats with a projectile prefab, a head and a muzzle.", this);
            enabled = false;
            return;
        }

        s = stats.AtLevel(level);   // fixed level: resolved once
        playerBase = GetComponentInParent<PlayerBase>();
        baseHealth = playerBase != null ? playerBase.Health : null;
        yaw = head.eulerAngles.y - modelYaw;
        ProjectilePool.Prewarm(stats.projectilePrefab, prewarm);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        cooldown = Mathf.Max(0f, cooldown - dt);

        // The base is dead, or still landing: stay quiet.
        bool active = (baseHealth == null || baseHealth.IsAlive) && !(BasePlacement.Instance != null && BasePlacement.Instance.IsPlacing);
        if (!active) target = null;

        if (active && Time.time >= nextSearch)
        {
            nextSearch = Time.time + retargetInterval;
            target = FindTarget();
        }
        // Drop a target the moment it dies or walks out of range.
        if (target != null && (!target.IsAlive || FlatDistance(target.transform.position) > s.range)) target = null;

        float wanted = yaw;
        if (target != null)
        {
            Vector3 to = target.transform.position - head.position;
            wanted = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            yaw = Mathf.MoveTowardsAngle(yaw, wanted, s.turnSpeed * dt);
        }
        else yaw += idleTurnSpeed * dt;   // slow scan
        head.rotation = Quaternion.Euler(0f, yaw + modelYaw, 0f);

        if (target != null && cooldown <= 0f && Mathf.Abs(Mathf.DeltaAngle(yaw, wanted)) <= fireAngle)
        {
            Fire();
            cooldown = 1f / Mathf.Max(0.01f, s.fireRate);
        }
    }

    float FlatDistance(Vector3 p)
    {
        Vector3 d = p - head.position;
        d.y = 0f;
        return d.magnitude;
    }

    // The nearest living enemy inside the range.
    Health FindTarget()
    {
        Health best = null;
        float bestDist = s.range;
        foreach (Health h in Health.All)
        {
            if (h.team != Team.Enemy || !h.IsAlive || h.untouchable) continue;
            float d = FlatDistance(h.transform.position);
            if (d > bestDist) continue;
            bestDist = d;
            best = h;
        }
        return best;
    }

    void Fire()
    {
        // One bullet for most guns, several pellets for a shotgun. Each flies at its own random angle.
        int pellets = Mathf.Max(1, s.pelletsPerShot);
        for (int i = 0; i < pellets; i++) FireOne();

        // One sound and one flash per trigger pull, not per pellet.
        Audio.Play(stats.fireSound, muzzle.position, stats.fireVolume);
        Vfx.Play(Vfx.Kind.MuzzleFlash, muzzle.position);
    }

    void FireOne()
    {
        // 3D aim so it can shoot down from the roof; spread only turns it sideways.
        // shortcut: no line-of-sight check, it fires over walls from the roof; add a raycast if bullets waste themselves on walls
        Vector3 aimPoint = target.transform.position + Vector3.up * aimHeight;
        Vector3 dir = (aimPoint - muzzle.position).normalized;
        float half = s.coneAngle * 0.5f * s.spreadAmount;
        dir = Quaternion.Euler(0f, Random.Range(-half, half), 0f) * dir;

        Projectile p = ProjectilePool.Get(stats.projectilePrefab, muzzle.position, Quaternion.LookRotation(dir));
        // ignoreHealth = the base, so the bullet flies through the roof it leaves from.
        p.Launch(dir, s.projectileSpeed, s.damage, s.range, Team.Player, null, s.knockback, null, s.armorPenetration, s.damageFalloff, s.projectileSize, baseHealth);
    }
}
