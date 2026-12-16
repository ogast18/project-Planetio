using UnityEngine;

// Marks the hull leaves on the ground, built in code (no prefabs): fading track / wheel lines for ground hulls,
// and a small dust cloud for the flying hull. Everything is tinted with the planet's ground colour.
// Added by the hull visuals to the hull model object, so it is destroyed with the model when another hull is equipped.
// Needs the shared materials "TyreMark" / "TrackMark" (trails) and "GroundFx" (dust) in a Resources folder; without them nothing is shown.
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
    [Tooltip("Dust per second when hovering")]
    [SerializeField] float dustIdleRate = 20f;
    [Tooltip("Dust per second at full speed")]
    [SerializeField] float dustMoveRate = 40f;
    [Tooltip("Speed (m/s) that counts as full speed for the dust")]
    [SerializeField] float dustFullSpeed = 6f;

    const float TeleportDistance = 3f;
    static readonly Color DefaultGround = new Color(0.62f, 0.52f, 0.38f);

    Transform root;
    Rigidbody rb;
    Vector3 lastPos;

    // trails: one object per contact point; points are in root-local space, in world metres
    Transform[] trailObjects;
    TrailRenderer[] trails;
    Vector3[] points;

    // dust
    ParticleSystem dust;
    Transform dustObject;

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

    // A dust cloud kicked up from the ground under the vehicle; stronger when it moves.
    public static GroundMarks AddDust(HullVisual owner, Transform root, float radius)
    {
        Material mat = Resources.Load<Material>("GroundFx");
        if (mat == null) return null;

        var marks = owner.gameObject.AddComponent<GroundMarks>();
        marks.root = root;
        marks.rb = root.GetComponent<Rigidbody>();
        marks.lastPos = root.position;

        var go = new GameObject("Dust");
        go.transform.SetParent(owner.transform, false);
        go.transform.rotation = Quaternion.identity;
        marks.dustObject = go.transform;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);   // can't change duration while playing
        marks.dust = ps;

        Color c = marks.GroundColor();
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Local;   // the hull model is scaled; radius is already in metres
        main.maxParticles = 48;
        main.startLifetime = 1.2f;
        main.startSize = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1f, 2.5f);
        main.gravityModifier = 0f;
        c = Color.Lerp(c, Color.white, 0.6f);    // paler than the ground, so the dust reads against the sand it comes from
        main.startColor = new Color(c.r, c.g, c.b, marks.dustAlpha);

        var emission = ps.emission;
        emission.rateOverTime = marks.dustIdleRate;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = radius;
        shape.rotation = new Vector3(-90f, 0f, 0f);   // the circle lies on the ground, so particles spread outwards along it

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 1.8f));

        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
        fade.color = new ParticleSystem.MinMaxGradient(gradient);

        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.sharedMaterial = mat;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;

        ps.Play();
        return marks;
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

        if (dust != null)
        {
            float dt = Time.deltaTime;
            float speed;
            if (rb != null) { Vector3 v = rb.linearVelocity; speed = Mathf.Sqrt(v.x * v.x + v.z * v.z); }
            else { Vector3 d = pos - lastPos; speed = dt > 0f ? Mathf.Sqrt(d.x * d.x + d.z * d.z) / dt : 0f; }
            float speed01 = Mathf.Clamp01(speed / Mathf.Max(0.01f, dustFullSpeed));

            dustObject.position = new Vector3(pos.x, groundY + 0.4f, pos.z);   // above the ground, so the billboards are not cut in half by it
            var em = dust.emission;
            em.rateOverTimeMultiplier = Mathf.Lerp(dustIdleRate, dustMoveRate, speed01);
        }

        lastPos = pos;
    }

    // The planet's ground colour, or a sandy default when there is no planet yet.
    Color GroundColor()
    {
        PlanetDef planet = MapBuilder.CurrentPlanet();
        return planet != null ? planet.groundColor : DefaultGround;
    }
}
