using System.Collections.Generic;
using UnityEngine;

// Small pooled particle effects, built in code (no prefabs to make). Vfx.Play(kind, position) and forget it:
// the effect plays once and goes back to the pool by itself when its particles are gone.
// Like ProjectilePool it makes a "Vfx Pool" object by itself and starts fresh whenever the scene is reloaded.
// Needs the shared material "VfxParticle" in a Resources folder; without it no effects are shown.
// Particle counts are kept very low on purpose (low-end phones).
public static class Vfx
{
    public enum Kind { Explosion, Death, HitSpark, MuzzleFlash, BossSlamRing }

    struct Recipe
    {
        public int count;
        public float life, size, speed, radius;   // size and speed are for scale 1; radius = size of the spawn shape
        public Color color;                       // the colour used when Play is called without one
        public bool flat;                         // lies on the ground and spreads outwards (the slam ring)
    }

    // Same order as Kind. For Explosion, Death and BossSlamRing the scale is a radius in metres; for the others use 1.
    static readonly Recipe[] Recipes =
    {
        new Recipe { count = 24, life = 0.5f,  size = 0.7f, speed = 2.5f, radius = 0.1f,  color = new Color(1f, 0.55f, 0.1f) },
        new Recipe { count = 12, life = 0.4f,  size = 0.6f, speed = 1.5f, radius = 0.1f,  color = new Color(0.8f, 0.8f, 0.8f) },
        new Recipe { count = 5,  life = 0.2f,  size = 0.1f, speed = 4f,   radius = 0.02f, color = new Color(1f, 0.9f, 0.3f) },
        new Recipe { count = 1,  life = 0.06f, size = 0.6f, speed = 0f,   radius = 0f,    color = new Color(1f, 0.95f, 0.7f) },
        new Recipe { count = 24, life = 0.5f,  size = 0.8f, speed = 2f,   radius = 0.1f,  color = new Color(0.8f, 0.7f, 0.5f), flat = true },
    };

    static Transform root;
    static Material material;
    static bool materialLoaded;
    static readonly ParticleSystem[] templates = new ParticleSystem[Recipes.Length];
    static readonly Stack<ParticleSystem>[] free = new Stack<ParticleSystem>[Recipes.Length];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        root = null;
        material = null;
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

        int k = (int)kind;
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

        ps.transform.position = position;
        ps.gameObject.SetActive(true);
        ps.Play();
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
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = r.life;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = 0f;
        main.maxParticles = r.count + 2;
        main.stopAction = ParticleSystemStopAction.Callback;   // VfxInstance.OnParticleSystemStopped gives it back to the pool

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)r.count) });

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
        }
        else shape.enabled = false;

        // Shrinks and fades out over its short life.
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        fade.color = g;

        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.sharedMaterial = material;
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
