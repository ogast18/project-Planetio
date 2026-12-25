using UnityEngine;

// Marks the hull leaves on the ground, built in code (no prefabs): fading track / wheel lines for ground hulls,
// and for the flying hull dust like under a landing helicopter: a ring around it, or a trail behind it when it moves.
// Everything is tinted with the planet's ground colour.
// Added by the hull visuals to the hull model object, so it is destroyed with the model when another hull is equipped.
// Needs the shared materials "TyreMark" / "TrackMark" (trails) in a Resources folder, and the Vfx smoke material for dust; without them nothing is shown.
// The material is shared and never instanced; colours go through the trail / particle colours instead.
public class GroundMarks : MonoBehaviour
{
    [Header("Trails (track and wheel marks)")]
    [Tooltip("Height of the marks above the ground (the ground top is at y = 0). Just above it, so they don't flicker")]
    [SerializeField] float groundY = 0.02f;
    [Tooltip("Seconds a mark takes to fade out")]
    [SerializeField] float trailTime = 4f;
    [Tooltip("Mark colour = ground colour times this. Smaller = darker marks")]
    [SerializeField, Range(0f, 1f)] float markDarken = 0.25f;
    [Tooltip("How visible a fresh mark is")]
    [SerializeField, Range(0f, 1f)] float markAlpha = 1f;

    [Header("Dust (flying hull)")]
    [Tooltip("How visible the dust is")]
    [SerializeField, Range(0f, 1f)] float dustAlpha = 0.85f;
    [Tooltip("Dust per second in the ring around a hovering hull (half on LOW)")]
    [SerializeField] float washRate = 46f;
    [Tooltip("Dust per second behind the hull at full speed (half on LOW)")]
    [SerializeField] float trailRate = 30f;
    [Tooltip("Speed (m/s) that counts as full speed for the dust")]
    [SerializeField] float dustFullSpeed = 6f;

    const float TeleportDistance = 3f;
    const float DustLife = 0.9f;
    const float DustHeight = 0.3f;        // above the ground, so the billboards are not cut in half by it
    const float WashRing = 1.3f;          // ring radius as a share of the hull's radius: just outside it
    const float WashFadeSpeed = 2f;       // the ring is gone at 1 / this of full speed, before the hull can drive over it
    const float TrailBehind = 1.2f;       // trail emitter distance behind the centre, in hull radii
    const float TrailSpread = 80f;        // degrees of the fan the trail is thrown into
    const float MoveThreshold = 0.2f;     // m/s below which the last direction is kept
    static readonly Color DefaultGround = new Color(0.62f, 0.52f, 0.38f);

    Transform root;
    Rigidbody rb;
    Vector3 lastPos;

    // trails: one object per contact point; points are in root-local space, in world metres
    Transform[] trailObjects;
    TrailRenderer[] trails;
    Vector3[] points;

    // dust
    ParticleSystem wash, trail;
    Vector3 moveDir = Vector3.forward;
    float hullRadius;

    // One line behind each contact point (wheel or track end). points are root-local (only x and z used),
    // width and tileLength are in world metres. The material's tread texture repeats every tileLength metres of ground.
    public static GroundMarks AddTrails(HullVisual owner, Transform root, Vector3[] points, float width, string materialName, float tileLength)
    {
        Material mat = Resources.Load<Material>(materialName);
        if (mat == null) return null;

        var marks = owner.gameObject.AddComponent<GroundMarks>();
        marks.root = root;
        marks.points = points;
        marks.lastPos = root.position;
        marks.trailObjects = new Transform[points.Length];
        marks.trails = new TrailRenderer[points.Length];

        Color c = marks.GroundColor() * marks.markDarken;
        for (int i = 0; i < points.Length; i++)
        {
            var go = new GameObject("Mark_" + i);
            go.transform.SetParent(owner.transform, false);
            var tr = go.AddComponent<TrailRenderer>();
            tr.alignment = LineAlignment.TransformZ;
            tr.time = marks.trailTime;
            tr.widthMultiplier = width;
            tr.minVertexDistance = 0.25f;
            tr.numCapVertices = 0;
            tr.textureMode = LineTextureMode.Static;   // the tread stays put on the ground instead of sliding with the head
            tr.textureScale = new Vector2(1f / tileLength, 1f);
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.sharedMaterial = mat;
            tr.startColor = new Color(c.r, c.g, c.b, marks.markAlpha);
            tr.endColor = new Color(c.r, c.g, c.b, 0f);
            tr.emitting = true;
            marks.trailObjects[i] = go.transform;
            marks.trails[i] = tr;
        }
        return marks;
    }

    // Dust kicked up by a hovering hull. radius is the hull's own, in metres.
    public static GroundMarks AddDust(HullVisual owner, Transform root, float radius)
    {
        Material mat = Vfx.SmokeMaterial;
        if (mat == null) return null;

        var marks = owner.gameObject.AddComponent<GroundMarks>();
        marks.root = root;
        marks.rb = root.GetComponent<Rigidbody>();
        marks.lastPos = root.position;
        marks.hullRadius = radius;

        // The wash: born on the edge of a circle around the hull and shot flat outwards.
        marks.wash = marks.NewDust("Dust Wash", mat, 48, 4f, 6f, 1f, 1.7f);
        var ring = marks.wash.shape;
        ring.radius = radius * WashRing;
        ring.radiusThickness = 0f;
        ring.rotation = new Vector3(-90f, 0f, 0f);   // the circle lies on the ground

        // The trail: a fan towards the emitter's back (-Z), which LateUpdate turns away from the way the hull moves.
        marks.trail = marks.NewDust("Dust Trail", mat, 32, 1.5f, 3.5f, 0.9f, 1.6f);
        var fan = marks.trail.shape;
        fan.radius = radius * 0.4f;
        fan.arc = TrailSpread;
        fan.rotation = new Vector3(-90f, 90f - TrailSpread * 0.5f, 0f);

        marks.wash.Play();
        marks.trail.Play();
        return marks;
    }

    // One dust system: thrown fast along the ground, braked hard, growing and fading as it spreads.
    ParticleSystem NewDust(string name, Material mat, int maxParticles, float minSpeed, float maxSpeed, float minSize, float maxSize)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);   // can't change duration while playing

        Color c = Color.Lerp(GroundColor(), Color.white, 0.45f);    // paler than the ground, so the dust reads against the sand it comes from
        var main = ps.main;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Local;   // the hull model is scaled; sizes here are already in metres
        main.maxParticles = maxParticles;
        main.startLifetime = DustLife;
        main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
        main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
        main.gravityModifier = 0f;
        main.startColor = new Color(c.r, c.g, c.b, dustAlpha);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        Vfx.UseTile(ps, Vfx.CloudTile);

        var emission = ps.emission;
        emission.rateOverTime = 0f;   // set every frame from the speed

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;

        var brake = ps.limitVelocityOverLifetime;
        brake.enabled = true;
        brake.limit = 0.3f;
        brake.dampen = 0.12f;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 2.2f));

        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });   // fades in, so puffs never pop
        fade.color = new ParticleSystem.MinMaxGradient(gradient);

        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.sharedMaterial = mat;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;
        return ps;
    }

    // shortcut: marks lie at a fixed ground height, fine while all maps are flat; raycast down when terrain gets height.
    void LateUpdate()
    {
        if (root == null) return;
        Vector3 pos = root.position;

        if (trails != null)
        {
            Quaternion flat = Quaternion.Euler(90f, 0f, 0f);   // ribbon lies flat on the ground
            Quaternion rot = root.rotation;
            for (int i = 0; i < trailObjects.Length; i++)
            {
                Vector3 p = pos + rot * points[i];
                trailObjects[i].SetPositionAndRotation(new Vector3(p.x, groundY, p.z), flat);
            }

            // Teleport (respawn, base landing): don't draw a line across the map.
            if ((pos - lastPos).sqrMagnitude > TeleportDistance * TeleportDistance)
            {
                for (int i = 0; i < trails.Length; i++) trails[i].Clear();
            }
        }

        if (wash != null) Dust(pos);

        lastPos = pos;
    }

    // The ring while slow, the trail behind the direction of travel (not of the nose) while moving.
    void Dust(Vector3 pos)
    {
        float dt = Time.deltaTime;
        Vector3 v = rb != null ? rb.linearVelocity : dt > 0f ? (pos - lastPos) / dt : Vector3.zero;
        v.y = 0f;
        float speed = v.magnitude;
        if (speed > MoveThreshold) moveDir = v / speed;
        float speed01 = Mathf.Clamp01(speed / Mathf.Max(0.01f, dustFullSpeed));

        float share = PerformanceSettings.CurrentGraphics == 0 ? 0.5f : 1f;
        Vector3 ground = new Vector3(pos.x, groundY + DustHeight, pos.z);

        wash.transform.SetPositionAndRotation(ground, Quaternion.identity);
        var emission = wash.emission;
        emission.rateOverTime = washRate * share * (1f - Mathf.Clamp01(speed01 * WashFadeSpeed));

        trail.transform.SetPositionAndRotation(ground - moveDir * (hullRadius * TrailBehind), Quaternion.LookRotation(moveDir));
        emission = trail.emission;
        emission.rateOverTime = trailRate * share * speed01;
    }

    // The planet's ground colour, or a sandy default when there is no planet yet.
    Color GroundColor()
    {
        PlanetDef planet = MapBuilder.CurrentPlanet();
        return planet != null ? planet.groundColor : DefaultGround;
    }
}
