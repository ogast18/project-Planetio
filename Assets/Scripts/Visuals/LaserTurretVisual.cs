using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Laser model: shows the beam while the weapon is firing, from the muzzle to wherever the beam stops
/// (a wall or the first enemy). The glow fades as the battery drains, and small zaps crackle
/// over the turret while it is overheated. Set the beam's look (material, colour, width) on the LineRenderer in the editor.
/// </summary>
public class LaserTurretVisual : TurretVisual
{
    [Header("Beam")]
    [Tooltip("A LineRenderer (on a child object of the model) with your beam material. Its positions are set by this script")]
    [SerializeField] LineRenderer beam;
    [Tooltip("Optional particles played where the beam ends")]
    [SerializeField] ParticleSystem impact;
    [SerializeField] float pulseSpeed = 30f;
    [SerializeField, Range(0f, 0.5f)] float pulseAmount = 0.15f;

    float baseWidth = 1f;

    // Light where the beam hits.
    const float HitLightIntensity = 3f;
    const float HitLightRange = 3f;
    const float HitLightPullBack = 0.3f;   // metres back towards the muzzle, so it lights the face of what is hit
    GlowLight hitLight;

    // For DimWithCharge: the glowing material slots of the model and their own colours.
    List<(MeshRenderer renderer, int slot, Color color)> glowing;
    MaterialPropertyBlock dimBlock;
    float shownLoad;

    // Zaps while overheated.
    const int ZapPoints = 7;
    static readonly Color ZapColor = new Color(0.75f, 1f, 1f);
    readonly LineRenderer[] zaps = new LineRenderer[4];
    float zapTimer;

    public override void Initialize(Transform turretRoot)
    {
        base.Initialize(turretRoot);

        if (beam)
        {
            beam.useWorldSpace = true;
            beam.positionCount = 2;
            baseWidth = beam.widthMultiplier;
            beam.enabled = false;
            for (int i = 0; i < zaps.Length; i++) zaps[i] = NewZap();

            hitLight = GlowLight.Add(transform, transform.position, Vfx.Energy, HitLightIntensity, HitLightRange);
            hitLight.Level = 0f;
        }
    }

    LineRenderer NewZap()
    {
        var go = new GameObject("Zap");
        go.layer = beam.gameObject.layer;
        go.transform.SetParent(transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = beam.sharedMaterial;
        line.useWorldSpace = true;
        line.positionCount = ZapPoints;
        line.widthMultiplier = 0.012f;
        line.startColor = line.endColor = ZapColor;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.enabled = false;
        return line;
    }

    public override void OnFireStop()
    {
        base.OnFireStop();
        if (beam) beam.enabled = false;
        if (hitLight) hitLight.Level = 0f;
        if (impact) impact.Stop();
    }

    protected override void Update()
    {
        base.Update();
        DimWithCharge();
        if (!beam || Weapon == null) return;
        Zap();

        if (!Weapon.IsFiring)
        {
            if (beam.enabled) beam.enabled = false;
            hitLight.Level = 0f;
            return;
        }

        beam.enabled = true;
        Vector3 start = Muzzle ? Muzzle.position : transform.position;
        Vector3 end = Weapon.BeamEnd;
        end.y = start.y;
        beam.SetPosition(0, start);
        beam.SetPosition(1, end);
        beam.widthMultiplier = baseWidth * (1f + Mathf.Sin(Time.time * pulseSpeed) * pulseAmount);

        hitLight.transform.position = Vector3.MoveTowards(end, start, HitLightPullBack);
        hitLight.Level = 1f;

        if (impact)
        {
            impact.transform.position = end;
            if (!impact.isPlaying) impact.Play();
        }
    }

    // Overheated: short, jagged sparks between random points around the body-to-muzzle line.
    void Zap()
    {
        if (!Weapon.Overloaded)
        {
            foreach (LineRenderer z in zaps)
                if (z.enabled) z.enabled = false;
            zapTimer = 0f;
            return;
        }

        zapTimer -= Time.deltaTime;
        if (zapTimer > 0f) return;
        zapTimer = 0.05f;

        Vector3 to = Muzzle ? Muzzle.position : transform.position;
        Vector3 from = new Vector3(transform.position.x, to.y + 0.15f, transform.position.z);   // above the body, or the zaps would be hidden inside it
        foreach (LineRenderer z in zaps)
        {
            z.enabled = Random.value < 0.6f;
            if (!z.enabled) continue;

            float a = Random.value, b = Random.value;
            for (int i = 0; i < ZapPoints; i++)
                z.SetPosition(i, Vector3.Lerp(from, to, Mathf.Lerp(a, b, i / (ZapPoints - 1f))) + Random.insideUnitSphere * 0.13f);
        }

        if (Random.value < 0.15f)
            Vfx.Play(Vfx.Kind.LaserSplash, Vector3.Lerp(from, to, Random.value) + Random.insideUnitSphere * 0.2f, 0.3f);
    }

    // The glowing parts fade as the battery drains.
    void DimWithCharge()
    {
        if (Weapon == null || Weapon.Load01 == shownLoad) return;
        shownLoad = Weapon.Load01;
        if (glowing == null) FindGlowing();

        float k = Mathf.Lerp(0.1f, 1f, 1f - shownLoad);
        foreach (var g in glowing)
        {
            // Full again: drop the block, so the renderer batches normally.
            if (shownLoad <= 0f) { g.renderer.SetPropertyBlock(null, g.slot); continue; }
            dimBlock.SetVector(EmissionColorId, g.color * k);   // SetColor would convert the HDR value to linear and change its brightness
            g.renderer.SetPropertyBlock(dimBlock, g.slot);
        }
    }

    // Runs once, the first time something drains. Particles and the beam line are not MeshRenderers.
    void FindGlowing()
    {
        glowing = new List<(MeshRenderer, int, Color)>();
        dimBlock = new MaterialPropertyBlock();
        foreach (MeshRenderer r in GetComponentsInChildren<MeshRenderer>(true))
        {
            Material[] materials = r.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
                if (materials[i] != null && materials[i].HasProperty(EmissionColorId))
                    glowing.Add((r, i, materials[i].GetColor(EmissionColorId)));
        }
    }
}
