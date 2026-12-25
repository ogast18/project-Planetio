using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Minigun model: the barrel cluster spins up while the turret is firing and winds down after it stops.
/// The barrels turn red as the gun heats up, and smoke rises from the muzzle while a hot gun rests.
/// Everything else (muzzle, optional recoil, flash) comes from TurretVisual.
/// </summary>
public class MinigunTurretVisual : TurretVisual
{
    [Header("Spinning barrels")]
    [Tooltip("The barrel cluster (Minigun_Barrels). It spins around the direction the turret points")]
    [SerializeField] Transform spinPart;
    [SerializeField] float maxSpinSpeed = 1080f;   // degrees per second
    [SerializeField] float spinUpTime = 0.4f;      // seconds to reach full speed
    [SerializeField] float spinDownTime = 0.8f;    // seconds to wind down after the last shot
    [Tooltip("Barrels keep spinning this long after a shot, so fast fire looks continuous")]
    [SerializeField] float keepSpinningFor = 0.2f;
    [SerializeField] bool invertSpin;

    [Header("Overheat glow")]
    [SerializeField] Color glowColor = new Color(0.45f, 0.012f, 0.006f);   // plain red: brighter values turn yellow with bloom
    [SerializeField, Range(0f, 1f), Tooltip("How much of the metal turns red at full heat")] float maxMix = 0.7f;

    // Light of the hot barrels.
    static readonly Color HeatLightColor = new Color(1f, 0.25f, 0.05f);
    const float HeatLightIntensity = 4f;
    const float HeatLightRange = 2.5f;
    GlowLight heatLight;

    static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    // The barrels' material slots and their own colours.
    List<(Renderer renderer, int slot, Color color)> barrels;
    MaterialPropertyBlock glowBlock;
    float shownGlow;

    ParticleSystem smoke;

    Quaternion spinStart;
    Vector3 spinAxis = Vector3.forward;
    float spinAngle, spinSpeed, lastShotTime = -999f;

    public override void Initialize(Transform turretRoot)
    {
        base.Initialize(turretRoot);

        if (spinPart)
        {
            // Spin around the way the turret points, worked out in the barrels' own space,
            // so it is right whatever way the model was imported.
            Transform parent = spinPart.parent;
            Vector3 fwd = Root.forward;
            spinStart = spinPart.localRotation;
            spinAxis = (parent ? parent.InverseTransformDirection(fwd) : fwd).normalized;
        }

        if (Muzzle)
        {
            heatLight = GlowLight.Add(transform, Muzzle.position + Vector3.up * 0.1f, HeatLightColor, HeatLightIntensity, HeatLightRange);
            heatLight.Level = 0f;   // cold
        }
    }

    public override void OnFire()
    {
        base.OnFire();
        lastShotTime = Time.time;
    }

    protected override void Update()
    {
        base.Update();   // recoil, if a recoil part is set
        Smoke();
        if (!spinPart || Root == null) return;
        Glow();

        bool firing = Time.time - lastShotTime < keepSpinningFor;
        float target = firing ? maxSpinSpeed : 0f;
        float rate = maxSpinSpeed / Mathf.Max(0.01f, firing ? spinUpTime : spinDownTime);
        spinSpeed = Mathf.MoveTowards(spinSpeed, target, rate * Time.deltaTime);

        spinAngle = Mathf.Repeat(spinAngle + (invertSpin ? -spinSpeed : spinSpeed) * Time.deltaTime, 360f);
        spinPart.localRotation = Quaternion.AngleAxis(spinAngle, spinAxis) * spinStart;
    }

    // The hotter the gun, the more of the metal is replaced by red: metal * (1 - mix) + red * mix.
    void Glow()
    {
        if (Weapon == null) return;
        float k = Weapon.Load01;
        if (k == shownGlow) return;
        shownGlow = k;
        if (heatLight) heatLight.Level = k * k;   // only a really hot gun lights its surroundings
        if (barrels == null) FindBarrels();

        float mix = maxMix * k;
        foreach (var b in barrels)
        {
            // Cold again: drop the block, so the barrels batch normally.
            if (k <= 0f) { b.renderer.SetPropertyBlock(null, b.slot); continue; }

            Color metal = b.color.linear * (1f - mix);
            metal.a = b.color.a;
            glowBlock.SetVector(BaseColorId, metal);                // plain vectors: mixed in linear space, as the shader sees them
            glowBlock.SetVector(EmissionColorId, glowColor * mix);
            b.renderer.SetPropertyBlock(glowBlock, b.slot);
        }
    }

    void FindBarrels()
    {
        barrels = new List<(Renderer, int, Color)>();
        glowBlock = new MaterialPropertyBlock();
        // The barrels' own emission map is black, which would hide any emission colour.
        glowBlock.SetTexture(EmissionMapId, Texture2D.whiteTexture);
        foreach (MeshRenderer r in spinPart.GetComponentsInChildren<MeshRenderer>(true))
        {
            Material[] materials = r.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
                if (materials[i] != null && materials[i].HasProperty(BaseColorId))
                    barrels.Add((r, i, materials[i].GetColor(BaseColorId)));
        }
    }

    // A hot gun that is not shooting smokes: the hotter it still is, the thicker the plume.
    void Smoke()
    {
        float heat = Weapon != null ? Weapon.Load01 : 0f;
        if (!Muzzle || heat <= 0.05f || Time.time - lastShotTime <= 0.15f) { StopSmoke(); return; }

        if (smoke == null)
        {
            smoke = Vfx.StartLoop(Vfx.Kind.BarrelSmoke, Muzzle, 1f);
            if (smoke == null) return;
            smoke.transform.localPosition = Vector3.zero;
        }

        var emission = smoke.emission;
        emission.rateOverTime = Vfx.DefaultRate(Vfx.Kind.BarrelSmoke) * heat;
        Color c = Vfx.DefaultColor(Vfx.Kind.BarrelSmoke);
        c.a *= heat;
        var main = smoke.main;
        main.startColor = c;
    }

    void StopSmoke()
    {
        if (smoke == null) return;
        Vfx.StopLoop(smoke);
        smoke = null;
    }

    public override void OnUnequip()
    {
        base.OnUnequip();
        StopSmoke();   // the pooled system must leave the muzzle before the model is destroyed
    }
}
