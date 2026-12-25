using UnityEngine;

// Brings a new enemy into the arena by script: out of a cave or a nest (see Entrance), or out of a drop pod
// (DropPod). Meanwhile it is alive and counted but untouchable (in a cave: until it comes into view): its brain and
// colliders are off and its body is
// kinematic, so it walks through the barrier. EnemyVisual animates it from how it moves, as always.
// Added to a pooled enemy the first time it needs it and reused after that.
[DefaultExecutionOrder(-10)]                     // moves before EnemyVisual reads the position
public class Emerger : MonoBehaviour
{
    const float QueueGap = 0.4f;                 // free space behind the enemy in front, in the dark
    const float BlockedWait = 2f;                // at a blocked exit, before pushing out to another spot
    const float FreeTimeout = 6f;                // after this it is let go wherever it is
    const float MinSpeed = 0.5f;
    const float BossWait = 1f;                   // the rumble before the boss shows

    enum Mode { Off, Stowed, Lane, Free }

    Mode mode;
    Health health;
    EnemyController controller;
    Boss boss;
    Rigidbody body;
    Collider[] colliders;
    Renderer[] renderers;

    Entrance entrance;
    Vector3 start, forward, target;
    float travelled, holdAt, exitAt, exposeAt, speed, delay, waited, timer, height, startHeight;
    bool barShown, shown = true;

    // Changes every time the enemy is switched off, so a drop pod can tell its passenger is gone.
    public int Life { get; private set; }
    public float Radius => health.radius;
    public float Travelled => travelled;
    // Where it leaves its entrance or pod, inside the arena.
    public Vector3 ExitPoint => mode == Mode.Lane ? At(exitAt) : mode == Mode.Free ? target : transform.position;

    public static Emerger For(GameObject enemy)
    {
        if (!enemy.TryGetComponent(out Emerger e)) e = enemy.AddComponent<Emerger>();
        return e;
    }

    void Awake()
    {
        health = GetComponent<Health>();
        controller = GetComponent<EnemyController>();
        boss = GetComponent<Boss>();
        body = GetComponent<Rigidbody>();
        colliders = GetComponentsInChildren<Collider>();
        renderers = GetComponentsInChildren<Renderer>();
        enabled = false;
    }

    // Takes the enemy out of the game until Release.
    void Hold()
    {
        health.untouchable = health.emerging = true;
        controller.enabled = false;
        body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.None;   // moved through the transform
        foreach (Collider c in colliders) c.enabled = false;
        height = transform.position.y;
        waited = timer = 0f;
        enabled = true;
    }

    // Undoes Hold, except for switching the brain back on.
    void Restore()
    {
        mode = Mode.Off;
        enabled = false;
        if (entrance != null) entrance.Leave(this);
        entrance = null;
        Show(true);
        health.untouchable = health.emerging = false;
        body.isKinematic = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        foreach (Collider c in colliders) c.enabled = true;
    }

    void Release()
    {
        Vector3 p = transform.position;
        p.y = height;
        transform.position = p;
        body.position = p;
        body.rotation = transform.rotation;
        Restore();
        controller.enabled = true;   // starts fresh from here, facing the way it walked
    }

    // Also the pool switching it off (killed with the boss while still on the way).
    void OnDisable()
    {
        if (mode == Mode.Off) return;
        Life++;
        Restore();
        controller.enabled = true;
    }

    void OnDestroy() { if (entrance != null) entrance.Leave(this); }

    // ---- Out of a cave or a nest -----------------------------------------------------

    public void Walk(Entrance from, bool isBoss)
    {
        Hold();
        mode = Mode.Lane;
        entrance = from;
        forward = from.Forward;
        start = transform.position;
        transform.rotation = Quaternion.LookRotation(forward);
        travelled = 0f;
        holdAt = from.HoldDistance;
        exposeAt = from.ExposeDistance;
        exitAt = from.ExitDistance(health.radius);
        speed = controller.stats != null
            ? Mathf.Max(MinSpeed, controller.stats.Get(controller.healthMultiplier, controller.damageMultiplier).speed)
            : 2f;
        delay = isBoss ? BossWait : 0f;
        barShown = boss == null;
        if (boss != null) boss.ShowBar(false);
        Show(false);
        from.Enter(this, isBoss);
    }

    // ---- Out of a drop pod -------------------------------------------------------------

    // Waits unseen inside the pod until StepOut.
    public void Stow()
    {
        Hold();
        mode = Mode.Stowed;
        Show(false);
    }

    public void StepOut(Vector3 to, float floor)
    {
        if (!health.untouchable) return;
        Show(true);
        mode = Mode.Free;
        enabled = true;
        target = to;
        startHeight = floor;
        height = transform.position.y - floor;
        timer = 0f;
        speed = controller.stats != null ? Mathf.Max(MinSpeed, controller.stats.speed) : 2f;
        Vector3 d = to - transform.position;
        d.y = 0f;
        travelled = 0f;
        exitAt = Mathf.Max(0.01f, d.magnitude);
    }

    // ---- Moving --------------------------------------------------------------------------

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        if (mode == Mode.Lane) Lane(dt);
        else if (mode == Mode.Free) Free(dt);
    }

    void Lane(float dt)
    {
        if (!entrance.IsOpen) return;
        if (delay > 0f) { delay -= dt; return; }

        float limit = entrance.Limit(this, QueueGap);
        if (limit < 0f) return;                 // no room behind the one in front yet: stays unseen
        Show(true);

        float next = Mathf.Min(travelled + speed * dt, Mathf.Max(travelled, limit));

        // Waits just inside the mouth while something stands where it wants to go.
        if (travelled <= holdAt && next > holdAt && !EnemySpawner.IsClear(At(exitAt), health.radius))
        {
            next = holdAt;
            waited += dt;
            if (waited >= BlockedWait) { PushOut(At(exitAt)); return; }
        }
        travelled = next;
        transform.position = At(travelled);

        if (health.untouchable && travelled >= exposeAt)
        {
            health.untouchable = false;
            foreach (Collider c in colliders) c.enabled = true;   // still kinematic: bullets hit it, the barrier does not stop it
        }

        if (!barShown && travelled >= Mathf.Min(exposeAt, holdAt - 2.5f))
        {
            barShown = true;
            boss.ShowBar(true);
        }

        if (travelled < exitAt) return;
        if (EnemySpawner.IsClear(At(exitAt), health.radius)) Release();
        else PushOut(At(exitAt));
    }

    Vector3 At(float distance) => start + forward * distance;

    void PushOut(Vector3 wanted)
    {
        entrance.Leave(this);
        if (boss != null) boss.ShowBar(true);
        mode = Mode.Free;
        target = EnemySpawner.ClearSpawn(wanted, health.radius);
        target.y = start.y;
        startHeight = 0f;
        travelled = 0f;
        Vector3 d = target - transform.position;
        exitAt = Mathf.Max(0.01f, new Vector2(d.x, d.z).magnitude);
        timer = 0f;
    }

    // Straight to a spot, stepping down from a pod floor on the way.
    void Free(float dt)
    {
        timer += dt;
        Vector3 p = transform.position;
        var to = new Vector3(target.x - p.x, 0f, target.z - p.z);
        float left = to.magnitude, step = speed * dt;
        travelled += step;
        p += left > step ? to / left * step : to;
        p.y = height + startHeight * Mathf.Clamp01(1f - travelled / exitAt);
        transform.position = p;
        if (left > 0.05f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 720f * dt);

        if (left > step && timer < FreeTimeout) return;

        // Something may have driven onto the spot meanwhile (the vehicle).
        if (timer < FreeTimeout && !EnemySpawner.IsClear(p, health.radius))
        {
            // Only a spot it can walk straight to; otherwise it tries again next frame.
            Vector3 other = EnemySpawner.ClearSpawn(p, health.radius);
            if (EnemySpawner.HasClearWay(p, other, health.radius)) target = other;
            return;
        }
        Release();
    }

    void Show(bool show)
    {
        if (shown == show) return;
        shown = show;
        foreach (Renderer r in renderers) if (r != null) r.forceRenderingOff = !show;
    }
}
