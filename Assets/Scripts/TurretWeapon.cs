using System.Collections.Generic;
using UnityEngine;

// The cannon: fires automatically whenever an enemy is inside the firing cone and not hidden behind a wall.
// The cone is a pie slice in front of the turret (width = cone angle, length = range) that is cut off by walls.
// Every bullet flies at a random angle inside the cone, and the cone gets narrower
// (so aim gets better) while the vehicle stands still.
// Holding the fire button fires even when there is no target (for shooting walls).
// Put this on the same Turret object as TurretController. All numbers come from its TurretStats.
[RequireComponent(typeof(TurretController))]
public class TurretWeapon : MonoBehaviour
{
    [Header("References")]
    public Transform muzzle;               // drag the Muzzle object here
    public Projectile projectilePrefab;    // fallback bullet: only used if the turret's stats have none
    public Material coneMaterial;          // transparent material for the cone display (optional)
    public FireButton fireButton;          // optional: found automatically if left empty

    [Header("Setup")]
    public Team team = Team.Player;
    [Min(0), Tooltip("Bullets prepared in advance so the first shots don't have to create any. A fast turret needs more")]
    public int prewarm = 20;

    [Header("Walls")]
    public float coneSegmentAngle = 3f;    // degrees per cone slice: smaller = smoother cut at walls, more raycasts

    [Header("Cone display")]
    public bool showCone = true;
    public float groundHeight = 0.05f;     // height of the cone above the ground

    // The cone width right now (between the moving and the settled width).
    public float CurrentConeAngle { get; private set; }

    // Raised every time a Projectile turret fires a shot (for recoil, muzzle flash, sound).
    public event System.Action Fired;

    // Beam and Flame turrets are "firing" for as long as they are damaging things.
    public event System.Action FiringStarted;
    public event System.Action FiringStopped;
    public bool IsFiring { get; private set; }

    // Beam only: where the laser ends right now (nearest wall or first target), at muzzle height.
    public Vector3 BeamEnd { get; private set; }

    // Heat (minigun), used fuel (flame) or used battery (laser): 0 = fresh, 1 = overheated / empty.
    public float Load01 { get; private set; }
    // Set when the load hits 1: nothing fires, not even by hand, until it is down to the stats' resume load.
    public bool Overloaded { get; private set; }

    // Manual reload turrets (flamethrower): a new capsule is going in. Nothing fires until Reload01 reaches 1.
    public bool Reloading { get; private set; }
    public float Reload01 { get; private set; }

    // The range right now, for visuals that want to fit themselves to it.
    public float Range => s.range;

    // The bullet to fire: the one in the turret's stats, or this turret's own slot if the stats have none.
    Projectile BulletPrefab =>
        (controller != null && controller.stats != null && controller.stats.projectilePrefab != null)
            ? controller.stats.projectilePrefab
            : projectilePrefab;

    TurretController controller;
    TurretStats.Resolved s;                // this frame's stats (level applied)
    float cooldown;
    float sharpness;                       // 0 = moving (full cone), 1 = fully settled
    Rigidbody body;
    GameObject coneObject;
    Mesh coneMesh;
    Vector3[] coneVerts;
    int[] coneTris;
    int builtSegments = -1;
    const int MaxSegments = 180;
    readonly RaycastHit[] hitBuffer = new RaycastHit[16];
    Health wallHealth;                     // see WallDistance
    AudioSource loopSource;                // the looping fire sound (see SetLoop), made on first use
    float loopStopAt;                      // Projectile turrets: the loop stops when no shot came by this time
    TurretStats loadedStats;               // the turret the load belongs to
    float lastUseTime;                     // recovery waits a moment after the last use

    // Beam / flame state
    float tickTimer;
    float splashTimer;                     // laser: throttles the splash where the beam hits
    [SerializeField, Tooltip("Laser: colour of the splash where the beam hits")] Color beamSplashColor = new Color(0.3f, 0.9f, 1f);
    readonly Dictionary<Health, float> ramp = new Dictionary<Health, float>();   // flame: seconds each target has been in the flames
    readonly List<Health> inFlames = new List<Health>();

    // Flame only: where the flames that a wall turned aside are right now (the flame visual fills it every frame).
    // They burn too, although they are outside the cone.
    public readonly List<Vector3> SideFlames = new List<Vector3>(128);
    const float SideFlameRadius = 0.5f;   // metres; thinner than a wall, so nothing burns through one
    readonly List<Health> rampKeys = new List<Health>();

    void Start()
    {
        controller = GetComponent<TurretController>();
        body = GetComponentInParent<Rigidbody>();   // the vehicle's Rigidbody
        if (fireButton == null) fireButton = FindFirstObjectByType<FireButton>();

        if (controller.stats == null)
        {
            Debug.LogError("TurretWeapon: TurretController has no TurretStats assigned.", this);
            enabled = false;
            return;
        }

        s = controller.Current;
        CurrentConeAngle = s.coneAngle;
        ProjectilePool.Prewarm(BulletPrefab, prewarm);
        RefreshCone();
    }

    void Update()
    {
        s = controller.Current;            // read once per frame so Play Mode tuning is live
        UpdateConeAngle();
        if (fireButton != null && fireButton.ConsumeReload()) StartReload();
        Recover();

        bool manual = fireButton != null && fireButton.IsHeld;
        switch (s.fireMode)
        {
            case FireMode.Beam:  UpdateBeam(manual);  break;
            case FireMode.Flame: UpdateFlame(manual); break;
            default:             UpdateProjectile(manual); break;
        }

        if (fireButton != null)
        {
            // While reloading the bar shows the new capsule filling up.
            fireButton.ShowCharge(Reloading ? Reload01 : 1f - Load01, Overloaded || Reloading, s.fireTime > 0f);
            fireButton.ShowReload(controller.stats.manualReload, !Reloading && Load01 > 0f);
        }
        RefreshCone();
    }

    void SetFiring(bool firing)
    {
        if (firing == IsFiring) return;
        IsFiring = firing;
        SetLoop(firing);
        if (firing) FiringStarted?.Invoke();
        else FiringStopped?.Invoke();
    }

    void OnDisable()
    {
        if (loopSource != null) loopSource.Stop();
    }

    // Continuous weapons (minigun, laser, flamethrower) play one looping clip while they fire, instead of a sound per
    // shot. The source lives on this object, so it is paused with the game and goes away with the turret.
    void SetLoop(bool on)
    {
        AudioClip clip = controller != null && controller.stats != null ? controller.stats.fireLoop : null;
        if (clip == null) return;

        if (!on)
        {
            if (loopSource != null) loopSource.Stop();
            return;
        }

        if (loopSource == null)
        {
            loopSource = gameObject.AddComponent<AudioSource>();
            loopSource.playOnAwake = false;
            loopSource.loop = true;
            loopSource.spatialBlend = 0f;
        }
        loopSource.volume = controller.stats.fireVolume * Audio.SfxVolume;
        if (loopSource.clip != clip) loopSource.clip = clip;
        if (!loopSource.isPlaying) loopSource.Play();
    }

    void UpdateConeAngle()
    {
        bool still = body != null && body.linearVelocity.magnitude < s.stationarySpeed;

        float dt = Time.deltaTime;
        if (still) sharpness = Mathf.MoveTowards(sharpness, 1f, dt / Mathf.Max(0.01f, s.settleTime));
        else sharpness = Mathf.MoveTowards(sharpness, 0f, dt / Mathf.Max(0.01f, s.loosenTime));

        CurrentConeAngle = Mathf.Lerp(s.coneAngle, s.coneAngle * s.stationaryConeMultiplier, sharpness);
    }

    // ---- Heat / fuel / battery ---------------------------------------------

    public void StartReload()
    {
        if (!controller.stats.manualReload || Reloading || Load01 <= 0f) return;
        Reloading = true;
        Reload01 = 0f;
    }

    void Recover()
    {
        TurretStats ts = controller.stats;
        if (ts != loadedStats)   // another turret was equipped (hangar): it starts fresh
        {
            loadedStats = ts;
            Load01 = Reload01 = 0f;
            Overloaded = Reloading = false;
        }
        if (s.fireTime <= 0f) return;

        if (ts.manualReload)
        {
            if (Overloaded) StartReload();   // an empty capsule is replaced without being asked
            if (!Reloading) return;          // the used fuel stays used

            Reload01 = Mathf.MoveTowards(Reload01, 1f, Time.deltaTime / Mathf.Max(0.1f, ts.reloadSeconds));
            if (Reload01 < 1f) return;
            Reloading = false;
            Reload01 = Load01 = 0f;
            Overloaded = false;
            return;
        }

        if (Time.time - lastUseTime >= ts.recoverDelay)
            Load01 = Mathf.MoveTowards(Load01, 0f, Time.deltaTime / Mathf.Max(0.1f, ts.recoverSeconds));
        if (Overloaded && Load01 <= ts.resumeLoad) Overloaded = false;
    }

    // seconds: how much non-stop fire this use counts as.
    void AddLoad(float seconds)
    {
        float sustain = s.fireTime;
        if (sustain <= 0f) return;

        lastUseTime = Time.time;
        Load01 = Mathf.Min(1f, Load01 + seconds / sustain);
        if (Load01 >= 1f) Overloaded = true;
    }

    // ---- Walls -------------------------------------------------------------

    // Bullets fly at the height of the muzzle, so walls are checked at that height.
    Vector3 AimOrigin()
    {
        Vector3 o = transform.position;
        if (muzzle != null) o.y = muzzle.position.y;
        return o;
    }

    Vector3 FlatForward()
    {
        Vector3 f = transform.forward;
        f.y = 0f;
        return f.normalized;
    }

    // A wall is anything solid that is not a Health object (enemies and allies don't cut the cone) and not part of
    // our own vehicle. A Neutral Health (a breakable wall) counts as a wall: it cuts the cone and hides what is behind it.
    // ownSolid: our own solid things (the base) cut the cone like a plain wall, but are never hit.
    bool IsWall(Collider c, Health ignore, out Health owner, out bool ownSolid)
    {
        owner = null;
        ownSolid = false;
        if (body != null && c.attachedRigidbody == body) return false;
        owner = c.GetComponentInParent<Health>();
        ownSolid = owner != null && owner.team == team && owner.blocksFriendlyShots;
        return owner == null || ownSolid || (owner.team == Team.Neutral && owner != ignore);
    }

    // For the flame visual: the flames flow around whatever cuts the cone.
    public bool StopsFlames(Collider c) => !c.isTrigger && IsWall(c, null, out _, out _);

    // Distance to the nearest wall along a direction (see IsWall).
    // ignore: one Health that does not count (the target being tested, so a breakable wall doesn't hide itself).
    // wallHealth is set to the breakable wall that ended the line (null if it ended on a plain wall or nothing),
    // so the beam knows what it hit.
    float WallDistance(Vector3 origin, Vector3 dir, float maxDistance, Health ignore = null)
    {
        int n = Physics.RaycastNonAlloc(origin, dir, hitBuffer, maxDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float best = maxDistance;
        wallHealth = null;

        for (int i = 0; i < n; i++)
        {
            if (hitBuffer[i].distance >= best) continue;

            if (!IsWall(hitBuffer[i].collider, ignore, out Health owner, out bool ownSolid)) continue;

            best = hitBuffer[i].distance;
            wallHealth = ownSolid ? null : owner;
        }
        return best;
    }

    // How far the cone reaches in the direction yawOffset degrees away from straight ahead.
    float ClipDistance(Vector3 origin, Vector3 flatForward, float yawOffset, Health ignore = null)
    {
        Vector3 dir = Quaternion.Euler(0f, yawOffset, 0f) * flatForward;
        return WallDistance(origin, dir, s.range, ignore);
    }

    // True if anything a bullet could hit (wall, obstacle, enemy) is within a short distance ahead.
    // Our own vehicle and friendly things don't count.
    bool SolidAhead(Vector3 origin, Vector3 dir, float maxDistance)
    {
        int n = Physics.RaycastNonAlloc(origin, dir, hitBuffer, maxDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < n; i++)
        {
            Collider c = hitBuffer[i].collider;
            if (body != null && c.attachedRigidbody == body) continue;

            Health h = c.GetComponentInParent<Health>();
            if (h != null && h.team == team && !h.blocksFriendlyShots) continue;

            return true;
        }
        return false;
    }

    // ---- Targeting and firing ----------------------------------------------

    // True if this enemy touches the firing cone and no wall is in the way.
    // includeNeutral: also count Neutral things (breakable walls). Auto-fire never does; the flame does, because
    // it burns everything in the cone.
    bool EnemyInCone(Health h, Vector3 origin, Vector3 forward, float half, bool includeNeutral)
    {
        if (h.team == team || !h.IsAlive || h.untouchable) return false;
        if (h.team == Team.Neutral && !includeNeutral) return false;

        Vector3 to = h.transform.position - transform.position;
        to.y = 0f;
        float dist = to.magnitude;
        if (dist - h.radius > s.range) return false;

        // Counts as inside if any part of the target (its radius) touches the cone.
        float signed = Vector3.SignedAngle(forward, to, Vector3.up);
        float margin = dist > 0.01f ? Mathf.Asin(Mathf.Clamp01(h.radius / dist)) * Mathf.Rad2Deg : 180f;
        if (Mathf.Abs(signed) - margin > half) return false;

        // A wall in the way means the shot could never hit, so don't fire.
        float offset = Mathf.Clamp(signed, -half, half);
        if (ClipDistance(origin, forward, offset, h) < dist - h.radius) return false;

        return true;
    }

    bool HasTargetInCone()
    {
        Vector3 origin = AimOrigin();
        Vector3 forward = FlatForward();
        float half = CurrentConeAngle * 0.5f;

        foreach (Health h in Health.All)
            if (EnemyInCone(h, origin, forward, half, false)) return true;
        return false;
    }

    // ---- Projectile turrets (cannon, minigun, shotgun) ---------------------

    void UpdateProjectile(bool manual)
    {
        SetFiring(false);
        cooldown = Mathf.Max(0f, cooldown - Time.deltaTime);

        // A fast turret with a fire loop (minigun) keeps it going between shots and stops it when the shooting stops.
        if (loopSource != null && loopSource.isPlaying && Time.time >= loopStopAt) SetLoop(false);

        if (!Overloaded && !Reloading && cooldown <= 0f && (manual || HasTargetInCone()))
        {
            Fire();
            cooldown = 1f / Mathf.Max(0.01f, s.fireRate);
            AddLoad(cooldown);
        }
    }

    // ---- Beam turret (laser) ------------------------------------------------

    // A thin straight line along the turret's aim. It damages the first enemy it touches (walls stop it),
    // a little every tick. The cone is only used to decide when to start; make it very narrow in the stats.
    void UpdateBeam(bool manual)
    {
        Vector3 origin = AimOrigin();
        Vector3 dir = FlatForward();

        bool want = !Overloaded && !Reloading && (manual || HasTargetInCone());
        SetFiring(want);
        if (!want) { tickTimer = 0f; return; }
        AddLoad(Time.deltaTime);

        // Where the beam stops: the nearest wall, or the first enemy in front of it. Neutral things (breakable walls)
        // count here too, since only our own team is skipped: the beam hits them when it is fired.
        float stopAt = WallDistance(origin, dir, s.range);
        Health target = wallHealth;   // a breakable wall that stops the beam is hit like anything else
        Vector3 sideDir = new Vector3(dir.z, 0f, -dir.x);

        foreach (Health h in Health.All)
        {
            if (h.team == team || !h.IsAlive || h.untouchable) continue;

            Vector3 to = h.transform.position - origin;
            to.y = 0f;
            float along = Vector3.Dot(to, dir);
            if (along < -h.radius || along - h.radius > stopAt) continue;

            float side = Mathf.Abs(Vector3.Dot(to, sideDir));
            if (side > h.radius + s.beamWidth * 0.5f) continue;

            float hitDist = Mathf.Max(0f, along - h.radius);
            if (hitDist < stopAt) { stopAt = hitDist; target = h; }
        }

        BeamEnd = origin + dir * stopAt;

        if (target == null) { tickTimer = 0f; return; }

        splashTimer -= Time.deltaTime;
        if (splashTimer <= 0f)
        {
            splashTimer = 0.08f;
            Vfx.Play(Vfx.Kind.LaserSplash, BeamEnd, beamSplashColor);
        }

        float interval = 1f / Mathf.Max(0.1f, s.ticksPerSecond);
        tickTimer += Time.deltaTime;
        while (tickTimer >= interval)
        {
            tickTimer -= interval;
            target.TakeDamage(s.damage * interval, dir, 0f, s.armorPenetration);
        }
    }

    // ---- Flame turret ---------------------------------------------------------

    // Hurts every enemy inside the cone (walls cut it) a little every tick. The longer the same enemy
    // stays in the flames, the more damage it takes. Everything hit is set burning.
    void UpdateFlame(bool manual)
    {
        Vector3 origin = AimOrigin();
        Vector3 forward = FlatForward();
        float half = CurrentConeAngle * 0.5f;
        float dt = Time.deltaTime;

        bool want = !Overloaded && !Reloading && (manual || HasTargetInCone());
        SetFiring(want);
        if (want) AddLoad(dt);

        // Who is in the flames this frame.
        inFlames.Clear();
        if (want)
        {
            foreach (Health h in Health.All)
                if (EnemyInCone(h, origin, forward, half, true) || InSideFlames(h)) inFlames.Add(h);
        }

        UpdateRamp(dt);

        if (!want) { tickTimer = 0f; return; }

        float interval = 1f / Mathf.Max(0.1f, s.ticksPerSecond);
        tickTimer += dt;
        while (tickTimer >= interval)
        {
            tickTimer -= interval;
            ApplyFlameTick(interval, forward);
        }
    }

    // Targets in the flames build up their bonus, the others lose it.
    // Enemies only: a breakable wall already burns through the cone when the flames hit it.
    bool InSideFlames(Health h)
    {
        if (SideFlames.Count == 0 || h.team == team || h.team == Team.Neutral || !h.IsAlive || h.untouchable) return false;

        Vector3 at = h.transform.position;
        float reach = h.radius + SideFlameRadius;
        for (int i = 0; i < SideFlames.Count; i++)
        {
            float x = SideFlames[i].x - at.x, z = SideFlames[i].z - at.z;
            if (x * x + z * z <= reach * reach) return true;
        }
        return false;
    }

    void UpdateRamp(float dt)
    {
        foreach (Health h in inFlames)
        {
            ramp.TryGetValue(h, out float t);
            ramp[h] = Mathf.Min(s.rampTime, t + dt);
        }

        rampKeys.Clear();
        rampKeys.AddRange(ramp.Keys);
        float fade = dt * s.rampTime / Mathf.Max(0.01f, s.rampDecayTime);
        foreach (Health h in rampKeys)
        {
            if (h == null || !h.IsAlive) { ramp.Remove(h); continue; }
            if (inFlames.Contains(h)) continue;

            float t = ramp[h] - fade;
            if (t <= 0f) ramp.Remove(h);
            else ramp[h] = t;
        }
    }

    void ApplyFlameTick(float interval, Vector3 forward)
    {
        foreach (Health h in inFlames)
        {
            ramp.TryGetValue(h, out float t);
            float rampMultiplier = Mathf.Lerp(1f, s.rampMaxMultiplier, Mathf.Clamp01(t / Mathf.Max(0.01f, s.rampTime)));

            h.TakeDamage(s.damage * interval * rampMultiplier, forward, 0f, s.armorPenetration);

            if (s.burnDamageFraction > 0f && s.burnDuration > 0f)
                BurnEffect.Apply(h, s.damage * s.burnDamageFraction, s.burnDuration);
        }
    }

    void Fire()
    {
        if (BulletPrefab == null || muzzle == null) return;

        // One bullet for most turrets, several pellets for a shotgun. Each flies at its own random angle.
        int pellets = Mathf.Max(1, s.pelletsPerShot);
        for (int i = 0; i < pellets; i++) FireOne();
        Fired?.Invoke();

        // One sound and one flash per trigger pull, not per pellet.
        TurretStats ts = controller.stats;
        if (ts.fireLoop != null)
        {
            SetLoop(true);
            loopStopAt = Time.time + Mathf.Max(0.15f, 1.5f / s.fireRate);
        }
        else Audio.Play(ts.fireSound, muzzle.position, ts.fireVolume);
        Vfx.Play(Vfx.Kind.MuzzleFlash, muzzle.position);
        if (ts.muzzleBlast > 0f)   // the big guns also throw a fireball and smoke
        {
            Vfx.Play(Vfx.Kind.Fireball, muzzle.position, ts.muzzleBlast);
            Vfx.Play(Vfx.Kind.Smoke, muzzle.position, ts.muzzleBlast);
        }
    }

    void FireOne()
    {
        // Random direction inside the cone.
        float half = CurrentConeAngle * 0.5f * s.spreadAmount;
        Vector3 dir = Quaternion.Euler(0f, Random.Range(-half, half), 0f) * FlatForward();

        // If a wall or an enemy sits between the turret centre and the muzzle (pressed up against it),
        // start the bullet at the centre so it hits that thing instead of starting beyond or inside it.
        Vector3 origin = AimOrigin();
        Vector3 spawn = muzzle.position;
        float toMuzzle = Vector3.Distance(origin, new Vector3(spawn.x, origin.y, spawn.z));
        if (SolidAhead(origin, dir, toMuzzle + 0.2f)) spawn = origin;

        Projectile p = ProjectilePool.Get(BulletPrefab, spawn, Quaternion.LookRotation(dir));
        p.Launch(dir, s.projectileSpeed, s.damage, s.range, team, body, s.knockback, null, s.armorPenetration, s.damageFalloff, s.projectileSize);
    }

    // ---- Cone display ------------------------------------------------------

    void RefreshCone()
    {
        if (coneMaterial == null) return;

        if (coneObject == null)
        {
            coneObject = new GameObject("FiringCone");
            coneObject.transform.SetParent(transform, false);
            coneObject.AddComponent<MeshFilter>();
            var mr = coneObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = coneMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            coneMesh = new Mesh { name = "FiringCone" };
            coneObject.GetComponent<MeshFilter>().sharedMesh = coneMesh;

            // Sized for the most slices there can be (180), once. A narrower cone just uses the first part of them,
            // so changing the cone width never allocates.
            coneVerts = new Vector3[MaxSegments + 2];
            coneTris = new int[MaxSegments * 3];
            for (int i = 0; i < MaxSegments; i++)
            {
                coneTris[i * 3] = 0;
                coneTris[i * 3 + 1] = i + 1;
                coneTris[i * 3 + 2] = i + 2;
            }
        }

        coneObject.SetActive(showCone);
        if (!showCone) return;

        // Lay it on the ground every frame, whatever height the turret sits at. The turret moves up and down when
        // the hull model is spawned or swapped, so a height worked out once could leave the cone under the floor.
        Vector3 tp = transform.position;
        coneObject.transform.position = new Vector3(tp.x, groundHeight, tp.z);

        float half = CurrentConeAngle * 0.5f;
        int segments = Mathf.Clamp(Mathf.CeilToInt(CurrentConeAngle / Mathf.Max(0.5f, coneSegmentAngle)), 2, MaxSegments);

        // Only rebuild the triangle list when the number of slices changes.
        if (segments != builtSegments)
        {
            builtSegments = segments;
            coneMesh.Clear();
            coneMesh.SetVertices(coneVerts, 0, segments + 2);
            coneMesh.SetTriangles(coneTris, 0, segments * 3, 0);
        }

        // The outline is re-measured every frame, so it follows walls as you drive and aim.
        Vector3 origin = AimOrigin();
        Vector3 forward = FlatForward();

        coneVerts[0] = Vector3.zero;
        for (int i = 0; i <= segments; i++)
        {
            float offset = Mathf.Lerp(-half, half, i / (float)segments);
            float d = ClipDistance(origin, forward, offset);
            float a = offset * Mathf.Deg2Rad;
            coneVerts[i + 1] = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * d;
        }

        coneMesh.SetVertices(coneVerts, 0, segments + 2);
        coneMesh.RecalculateBounds();
    }
}
