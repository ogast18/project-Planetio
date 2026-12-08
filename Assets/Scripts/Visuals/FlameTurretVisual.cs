using UnityEngine;

/// <summary>
/// Flamethrower model: plays a flame particle effect for as long as the weapon is firing. The flame is fitted to the
/// turret's range and cone, so it reaches as far as the damage does. While the weapon fires, the flame is kept
/// running: if the particle system stops by itself (a non-looping system, or a swap in the middle of firing),
/// it is started again.
/// </summary>
public class FlameTurretVisual : TurretVisual
{
    [Header("Flame")]
    [Tooltip("A ParticleSystem on a child object at the nozzle, pointing forward (use a Cone shape)")]
    [SerializeField] ParticleSystem flame;
    [Tooltip("Sets the flame's lifetime from the turret's range and its cone angle from the turret's cone, each time it starts")]
    [SerializeField] bool fitToStats = true;

    public override void Initialize(Transform turretRoot)
    {
        base.Initialize(turretRoot);
        if (!flame) return;

        // Looping on, so it can never run out by itself while the turret keeps firing. Off until the weapon starts.
        var main = flame.main;
        main.loop = true;
        main.playOnAwake = false;
        flame.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    public override void OnFireStart()
    {
        base.OnFireStart();
        StartFlame();
    }

    public override void OnFireStop()
    {
        base.OnFireStop();
        if (flame) flame.Stop(true, ParticleSystemStopBehavior.StopEmitting);   // no new flames, the ones out fade away
    }

    void StartFlame()
    {
        if (!flame) return;
        if (fitToStats) Fit();

        var main = flame.main;
        main.loop = true;
        flame.Play(true);
    }

    // The flame always points the way the turret aims, whatever way the model was imported, and is kept alive
    // for as long as the weapon is firing.
    protected override void Update()
    {
        base.Update();
        if (!flame || Root == null || Weapon == null || !Weapon.IsFiring) return;

        flame.transform.rotation = Quaternion.LookRotation(Root.forward, Vector3.up);
        if (!flame.isEmitting) flame.Play(true);
    }

    void Fit()
    {
        if (Weapon == null) return;

        var main = flame.main;
        float speed = main.startSpeed.constant;
        if (speed > 0.01f) main.startLifetime = Weapon.Range / speed;

        var shape = flame.shape;
        if (shape.shapeType == ParticleSystemShapeType.Cone)
            shape.angle = Weapon.CurrentConeAngle * 0.5f;
    }
}
