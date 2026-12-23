using System.Collections.Generic;
using UnityEngine;

// The base's animations: the repair laser during breaks, the siren while the return zone is on, and the idle motion of
// the installed modules. PlayerBase adds it in code and calls Refresh after every rebuild of the model.
// Parts are found by name, so a model without them simply does nothing.
// Turns are applied around the base's up axis on top of each part's rest rotation, so the model's own node axes don't matter.
public class BaseAnimator : MonoBehaviour
{
    // Repair laser
    const float ToolDrop = 0.45f;            // metres Base_Tool sits below its rest (raised) pose while not in use
    const float ToolRaiseTime = 0.4f;
    const float TurnSpeed = 240f;            // degrees per second, tool and crane boom
    const float AimTolerance = 10f;          // degrees off at which the beam already shows
    const float BeamWidth = 0.12f;
    const float BeamPulse = 0.3f;            // share of the width
    const float SparkInterval = 0.2f;
    const float VehicleCentreHeight = 0.3f;  // above the vehicle's position
    const float Wander = 0.12f;
    const float SelfRadius = 1.9f;           // where the base repairs itself: points on its own roof edge
    const float SelfHeight = 2.6f;
    const float SelfSweepSpeed = 70f;        // degrees per second around the roof
    static readonly Color Green = new Color(0.3f, 1f, 0.45f, 1f);

    // Siren
    const float SirenSpin = 300f;            // degrees per second
    const float SirenFlashSpeed = 12f;
    const float SirenDim = 0.15f;            // emission while off, as a share of the material's
    const float SirenSoundInterval = 2f;
    const float SweepLength = 3f;
    const float LampHeight = 0.5f;           // of the lamp above Base_Siren's origin (the roof)
    static readonly Color Amber = new Color(1f, 0.65f, 0.2f, 0.7f);

    // Idle
    const float DishSpin = 40f;
    const float BeaconPeriod = 1.2f;

    static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

    struct Glow { public Renderer renderer; public int slot; public Color color; }

    PlayerBase playerBase;
    MaterialPropertyBlock block;
    Material lineMat;
    Texture2D lineTex;
    LineRenderer beam;
    Transform sweepPivot;

    // Parts of the current model and modules (null = not there).
    Transform tool, toolMuzzle, boom, boomMuzzle, siren, dish;
    Vector3 toolRestPos, toolDropLocal;
    Quaternion toolRest, boomRest, sirenRest;   // relative to the base
    readonly List<Glow> sirenGlow = new List<Glow>();
    readonly List<Glow> reactorGlow = new List<Glow>();
    readonly List<Glow> beaconGlow = new List<Glow>();

    float toolUp, toolYaw, boomYaw, sirenAngle, selfAngle;
    float nextSpark, nextSirenSound;
    bool sirenOn, glowing, beaconLit;

    void Awake()
    {
        playerBase = GetComponent<PlayerBase>();
        block = new MaterialPropertyBlock();
        BuildLines();
    }

    void OnDestroy()
    {
        if (lineMat != null) Destroy(lineMat);
        if (lineTex != null) Destroy(lineTex);
    }

    // ---- Parts -----------------------------------------------------------------

    // Looks the parts up again. Only the new instances are searched: the old ones stay in the hierarchy until the frame ends.
    public void Refresh(Transform model, List<GameObject> modules, List<BaseAttribute> attributes)
    {
        tool = toolMuzzle = boom = boomMuzzle = siren = dish = null;
        sirenGlow.Clear();
        reactorGlow.Clear();
        beaconGlow.Clear();
        toolUp = toolYaw = boomYaw = 0f;
        sirenOn = glowing = beaconLit = false;
        Quaternion inverse = Quaternion.Inverse(transform.rotation);

        if (model != null)
        {
            tool = LanderBaseVisual.FindDeep(model, "Base_Tool");
            siren = LanderBaseVisual.FindDeep(model, "Base_Siren");
        }
        if (tool != null)
        {
            toolMuzzle = LanderBaseVisual.FindDeep(tool, "Base_Tool_Muzzle");
            toolRest = inverse * tool.rotation;
            toolRestPos = tool.localPosition;
            toolDropLocal = tool.parent.InverseTransformVector(transform.up * ToolDrop);
            tool.localPosition = toolRestPos - toolDropLocal;
        }
        if (siren != null)
        {
            sirenRest = inverse * siren.rotation;
            AddGlow(siren, sirenGlow);
        }
        if (sweepPivot != null) sweepPivot.gameObject.SetActive(false);

        for (int i = 0; i < modules.Count; i++)
        {
            if (modules[i] == null) continue;
            Transform module = modules[i].transform;
            if (dish == null) dish = FindSuffix(module, "_Dish");
            if (boom == null)
            {
                boom = FindSuffix(module, "_Boom");
                if (boom != null)
                {
                    boomMuzzle = FindSuffix(boom, "_Muzzle");
                    boomRest = inverse * boom.rotation;
                }
            }
            if (attributes[i].idleGlow == BaseAttribute.IdleGlow.Reactor) AddGlow(module, reactorGlow);
            else if (attributes[i].idleGlow == BaseAttribute.IdleGlow.Beacon) AddGlow(module, beaconGlow);
        }
    }

    static Transform FindSuffix(Transform root, string suffix)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name.EndsWith(suffix, System.StringComparison.Ordinal)) return t;
        return null;
    }

    // The material slots that really glow (a black emission stays black however it is scaled).
    static void AddGlow(Transform root, List<Glow> list)
    {
        foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null || !mats[i].HasProperty(EmissionColorId)) continue;
                Color c = mats[i].GetColor(EmissionColorId);
                if (c.maxColorComponent > 0.01f) list.Add(new Glow { renderer = r, slot = i, color = c });
            }
        }
    }

    void SetGlow(List<Glow> list, float k)
    {
        for (int i = 0; i < list.Count; i++)
        {
            Glow g = list[i];
            if (g.renderer == null) continue;
            block.SetVector(EmissionColorId, g.color * k);   // SetColor would convert the HDR value to linear and change its brightness
            g.renderer.SetPropertyBlock(block, g.slot);
        }
    }

    // Back to the material, so the renderer batches again.
    static void ClearGlow(List<Glow> list)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i].renderer != null) list[i].renderer.SetPropertyBlock(null, list[i].slot);
    }

    // ---- Lines -----------------------------------------------------------------

    // The beam and the two siren sweeps, made once. Additive like the other effects, with a soft edge across the line.
    void BuildLines()
    {
        Material fx = Resources.Load<Material>("VfxParticle");
        if (fx == null) return;

        lineTex = new Texture2D(1, 8, TextureFormat.RGBA32, false) { name = "BaseLine", wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 8; y++)
            lineTex.SetPixel(0, y, new Color(1f, 1f, 1f, Mathf.Sin((y + 0.5f) / 8f * Mathf.PI)));
        lineTex.Apply(false, true);
        lineMat = new Material(fx) { name = "BaseLine" };
        lineMat.SetTexture(BaseMapId, lineTex);

        beam = NewLine("RepairBeam", transform);
        beam.useWorldSpace = true;
        beam.startColor = beam.endColor = Green;
        beam.enabled = false;

        sweepPivot = new GameObject("SirenSweeps").transform;
        sweepPivot.SetParent(transform, false);
        for (int side = -1; side <= 1; side += 2)
        {
            LineRenderer sweep = NewLine("Sweep", sweepPivot);
            sweep.useWorldSpace = false;
            sweep.SetPosition(1, new Vector3(0f, 0f, side * SweepLength));
            sweep.widthCurve = AnimationCurve.Linear(0f, 0.1f, 1f, 0.9f);
            sweep.startColor = Amber;
            sweep.endColor = new Color(Amber.r, Amber.g, Amber.b, 0f);
        }
        sweepPivot.gameObject.SetActive(false);
    }

    LineRenderer NewLine(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = lineMat;
        line.positionCount = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line;
    }

    // ---- Per frame -------------------------------------------------------------

    void Update()
    {
        float dt = Time.deltaTime;
        bool alive = playerBase.Health.IsAlive;
        Siren(alive && RepairZoneDisplay.ReturnZoneOn, dt);

        if (!alive)
        {
            if (beam != null) beam.enabled = false;
            if (glowing)
            {
                ClearGlow(reactorGlow);
                ClearGlow(beaconGlow);
                glowing = beaconLit = false;
            }
            return;
        }

        Repair(dt);
        Idle(dt);
    }

    void Repair(float dt)
    {
        BasePlacement bp = BasePlacement.Instance;
        bool flying = bp != null && (bp.IsPlacing || bp.IsDeparting);
        Health target = flying ? null : playerBase.RepairTarget;
        if (target != null && !target.IsAlive) target = null;

        Vector3 end = default;
        if (target != null)
        {
            float t = Time.time;
            if (target == playerBase.Health)
            {
                selfAngle += SelfSweepSpeed * dt;
                end = transform.position + transform.up * SelfHeight + Quaternion.AngleAxis(selfAngle, transform.up) * transform.forward * SelfRadius;
            }
            else
                end = target.transform.position + Vector3.up * VehicleCentreHeight
                      + new Vector3(Mathf.Sin(t * 7f), Mathf.Sin(t * 11f), Mathf.Sin(t * 9f)) * Wander;
        }

        // The crane does the work when it is installed, else the hull's own tool.
        bool crane = boom != null;
        bool aimed = false;
        if (crane) aimed = Turn(boom, boomRest, ref boomYaw, target != null, end, dt);
        if (tool != null)
        {
            bool use = !crane && target != null;
            float up = Mathf.MoveTowards(toolUp, use ? 1f : 0f, dt / ToolRaiseTime);
            if (up != toolUp)
            {
                toolUp = up;
                tool.localPosition = toolRestPos - toolDropLocal * (1f - Mathf.SmoothStep(0f, 1f, up));
            }
            // It turns only while in use, so it goes down the way it was facing.
            if (use) aimed = Turn(tool, toolRest, ref toolYaw, true, end, dt) && toolUp >= 1f;
        }

        if (beam == null) return;
        Transform emitter = crane ? (boomMuzzle != null ? boomMuzzle : boom) : (toolMuzzle != null ? toolMuzzle : tool);
        bool on = target != null && aimed && emitter != null;
        if (beam.enabled != on) beam.enabled = on;
        if (!on) return;

        beam.SetPosition(0, emitter.position);
        beam.SetPosition(1, end);
        beam.widthMultiplier = BeamWidth * (1f + Mathf.Sin(Time.time * 25f) * BeamPulse);
        if (Time.time >= nextSpark)
        {
            nextSpark = Time.time + SparkInterval;
            Vfx.Play(Vfx.Kind.HitSpark, end, Green);
        }
    }

    // Turns a part (yaw only) so its front (the base's -Z at rest) faces the point, or back to rest. True when roughly aimed.
    bool Turn(Transform part, Quaternion rest, ref float yaw, bool hasTarget, Vector3 point, float dt)
    {
        float wanted = 0f;
        if (hasTarget)
        {
            Vector3 d = transform.InverseTransformDirection(point - part.position);
            wanted = Mathf.Atan2(-d.x, -d.z) * Mathf.Rad2Deg;
        }
        float next = Mathf.MoveTowardsAngle(yaw, wanted, TurnSpeed * dt);
        if (next != yaw)
        {
            yaw = next;
            part.rotation = transform.rotation * Quaternion.Euler(0f, yaw, 0f) * rest;
        }
        return Mathf.Abs(Mathf.DeltaAngle(yaw, wanted)) <= AimTolerance;
    }

    void Siren(bool on, float dt)
    {
        if (siren == null) return;
        if (on != sirenOn)
        {
            sirenOn = on;
            if (sweepPivot != null) sweepPivot.gameObject.SetActive(on);
            nextSirenSound = 0f;
        }
        if (!on)
        {
            SetGlow(sirenGlow, SirenDim);   // every frame: HealGlow clears the block when a heal ends, which would light the lamp
            return;
        }

        sirenAngle += SirenSpin * dt;
        Quaternion spin = transform.rotation * Quaternion.Euler(0f, sirenAngle, 0f);
        siren.rotation = spin * sirenRest;
        if (sweepPivot != null) sweepPivot.SetPositionAndRotation(siren.position + transform.up * LampHeight, spin);
        SetGlow(sirenGlow, 1f + 1.5f * Mathf.Max(0f, Mathf.Sin(Time.time * SirenFlashSpeed)));

        if (Time.time >= nextSirenSound)
        {
            nextSirenSound = Time.time + SirenSoundInterval;
            Audio.Play(SoundBank.Instance.baseSiren, transform.position);
        }
    }

    void Idle(float dt)
    {
        if (dish != null) dish.Rotate(transform.up, DishSpin * dt, Space.World);

        float t = Time.time;
        SetGlow(reactorGlow, playerBase.HealingSelf ? 1.6f + 0.5f * Mathf.Sin(t * 6f) : 1f + 0.3f * Mathf.Sin(t * 1.5f));

        // Written only when it switches (and once at the start).
        bool lit = t % BeaconPeriod < BeaconPeriod * 0.5f;
        if (lit != beaconLit || !glowing) SetGlow(beaconGlow, lit ? 1.6f : 0.15f);
        beaconLit = lit;
        glowing = true;
    }
}
