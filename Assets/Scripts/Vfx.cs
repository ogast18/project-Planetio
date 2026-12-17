using System.Collections.Generic;
using UnityEngine;

// Small pooled particle effects, built in code (no prefabs to make). Vfx.Play(kind, position) and forget it:
// the effect plays once and goes back to the pool by itself when its particles are gone.
// Like ProjectilePool it makes a "Vfx Pool" object by itself and starts fresh whenever the scene is reloaded.
// Needs the shared material "VfxParticle" in a Resources folder; without it no effects are shown.
// Particle counts are kept very low on purpose (low-end phones).
public static class Vfx
{
    public enum Kind { Explosion, Death, HitSpark, MuzzleFlash, BossSlamRing, Fireball, Smoke, Debris, LaserSplash, Burn }

    struct Recipe
    {
        public int count;
        public float life, size, speed, radius;   // size and speed are for scale 1; radius = size of the spawn shape
        public Color color;                       // the colour used when Play is called without one
        public bool flat;                         // lies on the ground and spreads outwards (the slam ring)
        public bool smoke;                        // alpha-blend material, so it can be dark (smoke) instead of glowing
        public bool loop;                         // emits for as long as it is on (StartLoop / StopLoop) instead of one burst
        public float rate;                        // particles per second, for loop recipes
        public float gravity;                     // gravityModifier: positive falls, negative rises
        public float growEnd;                     // 0 = shrinks to nothing; else it grows to full size, then ends at this multiple
        public Color fadeTo;                      // colour tint at the end of life (alpha 0 = none)
    }

    // Same order as Kind. For Explosion, Death, BossSlamRing, Fireball, Smoke, Debris and Burn the scale is a radius in metres; for the others use 1.
    static readonly Recipe[] Recipes =
    {
        new Recipe { count = 24, life = 0.5f,  size = 0.7f, speed = 2.5f, radius = 0.1f,  color = new Color(1f, 0.55f, 0.1f) },
        new Recipe { count = 12, life = 0.4f,  size = 0.6f, speed = 1.5f, radius = 0.1f,  color = new Color(0.8f, 0.8f, 0.8f) },
        new Recipe { count = 5,  life = 0.2f,  size = 0.1f, speed = 4f,   radius = 0.02f, color = new Color(1f, 0.9f, 0.3f) },
        new Recipe { count = 1,  life = 0.06f, size = 0.6f, speed = 0f,   radius = 0f,    color = new Color(1f, 0.95f, 0.7f) },
        new Recipe { count = 24, life = 0.5f,  size = 0.8f, speed = 2f,   radius = 0.1f,  color = new Color(0.8f, 0.7f, 0.5f), flat = true },
        new Recipe { count = 12, life = 0.35f, size = 1.6f, speed = 2f,   radius = 0.15f, color = new Color(1f, 0.6f, 0.15f), growEnd = 0.7f },
        new Recipe { count = 10, life = 1.2f,  size = 1.5f, speed = 1.2f, radius = 0.25f, color = new Color(0.16f, 0.15f, 0.13f, 0.8f), smoke = true, gravity = -0.12f, growEnd = 1.6f },
        new Recipe { count = 8,  life = 0.5f,  size = 0.2f, speed = 6f,   radius = 0.1f,  color = new Color(1f, 0.8f, 0.3f), gravity = 1.5f },
        // shortcut: sprays in every direction (a sphere), not only away from the surface, upgrade with a hemisphere shape if it looks odd
        new Recipe { count = 12, life = 0.22f, size = 0.3f,  speed = 5f,   radius = 0.05f, color = new Color(0.3f, 0.9f, 1f) },
        new Recipe { life = 0.6f, size = 2.6f, speed = 0.3f, radius = 1f,   color = new Color(1f, 0.5f, 0.1f), loop = true, rate = 22f, gravity = -0.8f, growEnd = 0.3f, fadeTo = new Color(1f, 0.3f, 0.3f, 1f) },
    };

    static Transform root;
    static Material material;
    static Material smokeMaterial;   // alpha-blend, for recipes with smoke = true
    static bool materialLoaded;
    static readonly ParticleSystem[] templates = new ParticleSystem[Recipes.Length];
    static readonly Stack<ParticleSystem>[] free = new Stack<ParticleSystem>[Recipes.Length];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        root = null;
        material = null;
        smokeMaterial = null;
        materialLoaded = false;
        for (int i = 0; i < templates.Length; i++) { templates[i] = null; free[i] = null; }
    }

    // The effect's own default colour.
    public static void Play(Kind kind, Vector3 position, float scale = 1f)
    {
        Play(kind, position, Recipes[(int)kind].color, scale);
    }

    public static void Play(Kind kind, Vector3 position, Color color, float scale = 1f)
    {
        if (!Ready()) return;

        ParticleSystem ps = Take((int)kind, color, scale);
        ps.transform.position = position;
        ps.gameObject.SetActive(true);
        ps.Play();
    }

    // One call for every explosion: fireball and smoke always, flying sparks only for the bigger ones.
    public static void Blast(Vector3 position, float radius)
    {
        Play(Kind.Fireball, position, radius);
        Play(Kind.Smoke, position, radius);
        if (radius >= 0.6f) Play(Kind.Debris, position, radius);
    }

    // A looping effect that follows a transform (flames on a burning enemy). Give the result back with StopLoop.
    public static ParticleSystem StartLoop(Kind kind, Transform follow, float scale)
    {
        if (!Ready()) return null;

        ParticleSystem ps = Take((int)kind, Recipes[(int)kind].color, scale);
        ps.transform.SetParent(follow, false);
        ps.transform.localPosition = Vector3.up * (0.3f * scale);   // a little above the centre
        ps.gameObject.SetActive(true);
        ps.Play();
        return ps;
    }

    // Stops emitting and goes back to the pool root. The pool takes it once its last particles are gone.
    public static void StopLoop(ParticleSystem ps)
    {
        if (ps == null || root == null) return;
        ps.transform.SetParent(root, true);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }

    // A pooled system of this kind, with size, speed and colour set for this play.
    static ParticleSystem Take(int k, Color color, float scale)
    {
        Recipe r = Recipes[k];
        Stack<ParticleSystem> stack = free[k];

        ParticleSystem ps = null;
        while (ps == null && stack.Count > 0) ps = stack.Pop();   // skips any that no longer exist
        if (ps == null)
        {
            ps = Object.Instantiate(Template(k), root);
            ps.GetComponent<VfxInstance>().kind = k;
        }

        // Size, speed and colour are set on every play, because one pooled system serves every scale and colour.
        var main = ps.main;
        main.startSize = new ParticleSystem.MinMaxCurve(r.size * scale * 0.4f, r.size * scale);
        main.startSpeed = new ParticleSystem.MinMaxCurve(r.speed * scale * 0.5f, r.speed * scale);
        main.startColor = color;

        if (r.loop)
        {
            var shape = ps.shape;
            shape.radius = r.radius * scale;
        }
        return ps;
    }

    // Called by VfxInstance when the particles are all gone.
    internal static void Release(ParticleSystem ps, int kind)
    {
        if (root == null) return;   // the scene is going away
        ps.gameObject.SetActive(false);
        free[kind].Push(ps);
    }

    // The pool object and the material. If the scene was reloaded the pool object is gone, and so are the effects in it.
    static bool Ready()
    {
        if (!materialLoaded)
        {
            materialLoaded = true;
            material = Resources.Load<Material>("VfxParticle");
            smokeMaterial = Resources.Load<Material>("GroundFx");
        }
        if (material == null) return false;

        if (root == null)
        {
            root = new GameObject("Vfx Pool").transform;
            for (int i = 0; i < templates.Length; i++) { templates[i] = null; free[i] = new Stack<ParticleSystem>(); }
        }
        return true;
    }

    static ParticleSystem Template(int k)
    {
        if (templates[k] == null) templates[k] = Build(Recipes[k]);
        return templates[k];
    }

    // One switched-off particle system per kind; the pool copies it. Runs once per kind.
    static ParticleSystem Build(Recipe r)
    {
        var go = new GameObject("Vfx Template");
        go.transform.SetParent(root, false);
        go.SetActive(false);
        go.AddComponent<VfxInstance>();

        var ps = go.AddComponent<ParticleSystem>();

        var main = ps.main;
        main.duration = r.life;
        main.loop = r.loop;
        main.playOnAwake = false;
        main.startLifetime = r.life;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = r.gravity;
        main.maxParticles = r.loop ? Mathf.CeilToInt(r.rate * r.life) + 4 : r.count + 2;
        main.stopAction = ParticleSystemStopAction.Callback;   // VfxInstance.OnParticleSystemStopped gives it back to the pool

        var emission = ps.emission;
        if (r.loop) emission.rateOverTime = r.rate;
        else
        {
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)r.count) });
        }

        var shape = ps.shape;
        if (r.radius > 0f)
        {
            shape.shapeType = r.flat ? ParticleSystemShapeType.Circle : ParticleSystemShapeType.Sphere;
            shape.radius = r.radius;
            if (r.flat)
            {
                shape.radiusThickness = 0f;                 // only the edge, so it becomes a ring
                shape.rotation = new Vector3(-90f, 0f, 0f); // the circle lies on the ground
            }
            else if (r.loop) shape.radiusThickness = 0f;    // flames start on the body's surface, not hidden inside it
        }
        else shape.enabled = false;

        // Shrinks (or, with growEnd, grows then settles) and fades out over its short life.
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, r.growEnd > 0f
            ? new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(0.4f, 1f), new Keyframe(1f, r.growEnd))
            : AnimationCurve.Linear(0f, 1f, 1f, 0f));

        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(r.fadeTo.a > 0f ? r.fadeTo : Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        fade.color = g;

        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.sharedMaterial = r.smoke && smokeMaterial != null ? smokeMaterial : material;
        rend.renderMode = r.flat ? ParticleSystemRenderMode.HorizontalBillboard : ParticleSystemRenderMode.Billboard;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;
        return ps;
    }
}

// On every pooled effect: hands it back to the pool when its particles have all died.
public class VfxInstance : MonoBehaviour
{
    [System.NonSerialized] public int kind;

    ParticleSystem ps;

    void Awake() { ps = GetComponent<ParticleSystem>(); }

    void OnParticleSystemStopped() { Vfx.Release(ps, kind); }
}
