using System.Collections.Generic;
using UnityEngine;

// Small pooled particle effects, built in code (no prefabs to make). Vfx.Play(kind, position) and forget it:
// the effect plays once and goes back to the pool by itself when its particles are gone.
// Like ProjectilePool it makes a "Vfx Pool" object by itself and starts fresh whenever the scene is reloaded.
// Needs the shared materials "VfxFire" and "VfxSmoke" (shader Planetio/Vfx) in a Resources folder; without them no
// effects are shown. All of them draw from one small atlas made here, so every effect looks like one family.
// Particle counts are kept very low on purpose (low-end phones).
public static class Vfx
{
    public enum Kind { Rubble, Death, HitSpark, MuzzleFlash, BossSlamRing, Fireball, Smoke, Debris, LaserSplash, Burn, BarrelSmoke, Dust, DustRing, RoofDust, Flash, BlastRing }

    // One palette, one language: our shots and fires are orange, alien shots acid green, energy weapons cyan.
    public static readonly Color PlayerFire = new Color(1f, 0.55f, 0.08f);
    public static readonly Color AlienAcid = new Color(0.45f, 1f, 0.15f);
    public static readonly Color Energy = new Color(0.3f, 0.9f, 1f);
    public static readonly Color DustColor = new Color(0.95f, 0.85f, 0.68f);
    public static readonly Color SmokeColor = new Color(0.16f, 0.13f, 0.11f);

    // Tiles of the 2x2 atlas. CloudTile stands for both clouds (tiles 0 and 1), picked at random per particle.
    public const int CloudTile = 0, FlameTile = 2, GlowTile = 3;

    struct Recipe
    {
        public int count;
        public float life, size, speed, radius;   // size and speed are for scale 1; radius = size of the spawn shape
        public Color color;                       // the colour used when Play is called without one
        public bool flat;                         // lies on the ground and spreads outwards (the rings)
        public bool smoke;                        // covering material, so it can be dark (smoke) instead of glowing
        public bool loop;                         // emits for as long as it is on (StartLoop / StopLoop) instead of one burst
        public float rate;                        // particles per second, for loop recipes
        public float gravity;                     // gravityModifier: positive falls, negative rises
        public float growEnd;                     // 0 = shrinks to nothing; else it grows to full size, then ends at this multiple
        public Color fadeTo;                      // colour tint at the end of life (alpha 0 = none)
        public int tile;                          // which atlas picture
        public float turn;                        // random start angle, radians either way
        public float minSize;                     // smallest particle as a share of size (0 = 0.4)
        public float alpha;                       // multiplies the colour's alpha, so dust stays thick on pale sand (0 = 1)
        public bool blast;                        // part of an explosion: the spawn shape grows with it, half the particles on LOW
        public bool stretch;                      // drawn as a streak along its flight (sparks)
    }

    // Same order as Kind. For Rubble, Death, BossSlamRing, Fireball, Smoke, Debris, Burn, Flash, BlastRing and the dusts
    // the scale is a radius in metres; for the others use 1.
    static readonly Recipe[] Recipes =
    {
        // A breaking wall: stone chunks, not fire.
        new Recipe { count = 16, life = 0.8f,  size = 0.45f, speed = 4f,  radius = 0.3f,  color = new Color(0.36f, 0.29f, 0.22f), smoke = true, gravity = 1.6f, turn = Mathf.PI },
        new Recipe { count = 16, life = 0.5f,  size = 0.75f, speed = 1.6f, radius = 0.15f, color = new Color(0.8f, 0.8f, 0.8f), smoke = true, growEnd = 1.3f, turn = Mathf.PI },
        new Recipe { count = 7,  life = 0.2f,  size = 0.22f, speed = 6f,  radius = 0.02f, color = new Color(1f, 0.85f, 0.25f), tile = GlowTile, stretch = true },
        new Recipe { count = 2,  life = 0.08f, size = 1.3f,  speed = 0f,  radius = 0f,    color = new Color(1f, 0.7f, 0.2f), tile = FlameTile, turn = Mathf.PI, minSize = 0.75f },
        new Recipe { count = 32, life = 0.5f,  size = 0.6f,  speed = 2f,  radius = 0.1f,  color = DustColor, flat = true, smoke = true, growEnd = 1.2f, turn = Mathf.PI },
        new Recipe { count = 12, life = 0.4f,  size = 1.3f,  speed = 1.2f, radius = 0.3f, color = PlayerFire, growEnd = 0.8f, fadeTo = new Color(0.4f, 0.4f, 0.9f), turn = Mathf.PI, blast = true },
        new Recipe { count = 9,  life = 1.3f,  size = 1.8f,  speed = 0.7f, radius = 0.35f, color = new Color(SmokeColor.r, SmokeColor.g, SmokeColor.b, 0.8f), smoke = true, gravity = -0.12f, growEnd = 1.5f, turn = Mathf.PI, blast = true },
        new Recipe { count = 10, life = 0.45f, size = 0.22f, speed = 7f,  radius = 0.1f,  color = new Color(1f, 0.75f, 0.25f), gravity = 1.5f, tile = GlowTile, stretch = true, blast = true },
        // shortcut: sprays in every direction (a sphere), not only away from the surface, upgrade with a hemisphere shape if it looks odd
        new Recipe { count = 10, life = 0.22f, size = 0.45f, speed = 5f,  radius = 0.05f, color = Energy, tile = GlowTile },
        new Recipe { life = 0.6f, size = 2.4f, speed = 0.3f, radius = 1f,   color = PlayerFire, loop = true, rate = 22f, gravity = -0.8f, growEnd = 0.3f, fadeTo = new Color(0.8f, 0.3f, 0.3f), tile = FlameTile, turn = 0.35f },
        // Many faint puffs on top of each other, so they read as one plume from a hot barrel.
        new Recipe { life = 1.4f, size = 0.6f, speed = 0.2f, radius = 0.04f, color = new Color(0.85f, 0.85f, 0.85f, 0.4f), smoke = true, loop = true, rate = 28f, gravity = -0.12f, growEnd = 2f, turn = Mathf.PI },
        // Sand kicked up at the entrances: a low puff, a ring running outwards and grit falling off a cave roof.
        new Recipe { count = 16, life = 1.3f,  size = 1.7f,  speed = 0.9f, radius = 0.8f, color = new Color(DustColor.r, DustColor.g, DustColor.b, 0.65f), smoke = true, growEnd = 1.5f, turn = Mathf.PI, alpha = 1.4f },
        new Recipe { count = 24, life = 0.8f,  size = 0.9f,  speed = 3f,  radius = 0.5f,  color = new Color(DustColor.r, DustColor.g, DustColor.b, 0.65f), smoke = true, flat = true, growEnd = 1.6f, turn = Mathf.PI, alpha = 1.4f },
        new Recipe { count = 14, life = 0.8f,  size = 0.35f, speed = 0.1f, radius = 0.9f, color = new Color(0.55f, 0.43f, 0.3f, 0.75f), smoke = true, gravity = 0.55f, turn = Mathf.PI, alpha = 1.2f },
        // The first instant of an explosion, and the dust it drives along the ground.
        new Recipe { count = 2,  life = 0.09f, size = 2.6f,  speed = 0f,  radius = 0f,    color = new Color(1f, 0.75f, 0.3f), tile = GlowTile, minSize = 0.8f, blast = true },
        new Recipe { count = 12, life = 0.5f,  size = 0.6f,  speed = 1f,   radius = 0.5f, color = new Color(DustColor.r, DustColor.g, DustColor.b, 0.85f), smoke = true, flat = true, growEnd = 1.4f, turn = Mathf.PI, blast = true },
    };

    static Transform root;
    static Material material;
    static Material smokeMaterial;   // covering, for recipes with smoke = true
    static Material trailMaterial;   // the fire material, showing only a slice through the soft dot
    static bool materialLoaded;
    static readonly BlastLight[] blastLights = new BlastLight[3];   // the oldest is taken over when all are busy
    static int nextBlastLight;
    static readonly ParticleSystem[] templates = new ParticleSystem[Recipes.Length];
    static readonly Stack<ParticleSystem>[] free = new Stack<ParticleSystem>[Recipes.Length];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        root = null;
        material = null;
        smokeMaterial = null;
        trailMaterial = null;
        materialLoaded = false;
        nextBlastLight = 0;
        System.Array.Clear(blastLights, 0, blastLights.Length);
        for (int i = 0; i < templates.Length; i++) { templates[i] = null; free[i] = null; }
    }

    // A loop recipe's own numbers, for callers that scale them while it runs.
    public static Color DefaultColor(Kind kind) => Recipes[(int)kind].color;
    public static float DefaultRate(Kind kind) => Recipes[(int)kind].rate;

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

    // One call for every explosion: flash, fireball and smoke always, sparks and a dust ring only for the bigger ones.
    public static void Blast(Vector3 position, float radius)
    {
        if (PerformanceSettings.CurrentGraphics == 2 && Ready()) LightBlast(position, radius);   // HIGH only
        Play(Kind.Flash, position, radius);
        Play(Kind.Fireball, position, radius);
        Play(Kind.Smoke, position, radius);
        if (radius < 0.6f) return;
        Play(Kind.Debris, position, radius);
        Play(Kind.BlastRing, new Vector3(position.x, 0.15f, position.z), radius);   // all maps are flat, the ground is at 0
    }

    // All blasts last the same, so taking the lights in turn always steals the oldest.
    static void LightBlast(Vector3 position, float radius)
    {
        BlastLight light = blastLights[nextBlastLight];
        if (light == null)
        {
            var go = new GameObject("Blast Light");
            go.transform.SetParent(root, false);
            light = blastLights[nextBlastLight] = go.AddComponent<BlastLight>();
        }
        nextBlastLight = (nextBlastLight + 1) % blastLights.Length;
        light.Flash(position, radius);
    }

    // Makes some ready ahead of time, so the first play does not allocate.
    public static void Prewarm(Kind kind, int count)
    {
        if (!Ready()) return;
        var made = new ParticleSystem[count];
        for (int i = 0; i < count; i++) made[i] = Take((int)kind, Recipes[(int)kind].color, 1f);
        foreach (ParticleSystem ps in made) free[(int)kind].Push(ps);
    }

    // A looping effect that follows a transform (flames on a burning enemy). Give the result back with StopLoop.
    public static ParticleSystem StartLoop(Kind kind, Transform follow, float scale)
    {
        if (!Ready()) return null;

        ParticleSystem ps = Take((int)kind, Recipes[(int)kind].color, scale);
        ps.transform.SetParent(follow, false);
        ps.transform.localScale = Vector3.one;   // StopLoop keeps the world scale of the last thing it followed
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
        main.startSize = new ParticleSystem.MinMaxCurve(r.size * scale * (r.minSize > 0f ? r.minSize : 0.4f), r.size * scale);
        // A flat ring keeps its particles almost equally fast, so its edge is clear (it marks the slam's reach).
        main.startSpeed = new ParticleSystem.MinMaxCurve(r.speed * scale * (r.flat ? 0.85f : 0.5f), r.speed * scale);
        if (r.alpha > 0f) color.a = Mathf.Clamp01(color.a * r.alpha);
        main.startColor = color;

        if (r.loop || r.blast)
        {
            var shape = ps.shape;
            shape.radius = r.radius * scale;
        }
        // Set here and not in the template: the graphics level can change while the game runs.
        if (r.blast) ps.emission.SetBurst(0, new ParticleSystem.Burst(0f, (short)(PerformanceSettings.CurrentGraphics == 0 ? (r.count + 1) / 2 : r.count)));
        return ps;
    }

    // Called by VfxInstance when the particles are all gone.
    internal static void Release(ParticleSystem ps, int kind)
    {
        if (root == null) return;   // the scene is going away
        ps.gameObject.SetActive(false);
        free[kind].Push(ps);
    }

    // The pool object and the materials. If the scene was reloaded the pool object is gone, and so are the effects in it.
    static bool Ready()
    {
        if (!materialLoaded)
        {
            materialLoaded = true;
            Material fire = Resources.Load<Material>("VfxFire");
            Material smoke = Resources.Load<Material>("VfxSmoke");
            if (fire != null && smoke != null)
            {
                Texture2D atlas = Atlas();
                material = new Material(fire) { mainTexture = atlas };
                smokeMaterial = new Material(smoke) { mainTexture = atlas };
                // A trail's U runs along it: hold U at the middle of the soft dot, so it is soft across and even along.
                trailMaterial = new Material(fire) { mainTexture = atlas, mainTextureScale = new Vector2(0f, 0.5f), mainTextureOffset = new Vector2(0.75f, 0f) };
            }
        }
        if (material == null) return false;

        if (root == null)
        {
            root = new GameObject("Vfx Pool").transform;
            for (int i = 0; i < templates.Length; i++) { templates[i] = null; free[i] = new Stack<ParticleSystem>(); }
        }
        return true;
    }

    // For other scripts that build their own effects. Null when the materials are missing.
    public static Material FireMaterial { get { Ready(); return material; } }
    public static Material SmokeMaterial { get { Ready(); return smokeMaterial; } }
    public static Material TrailMaterial { get { Ready(); return trailMaterial; } }

    // Every particle system that uses these materials must pick its tile, or it shows the whole atlas.
    public static void UseTile(ParticleSystem ps, int tile)
    {
        var sheet = ps.textureSheetAnimation;
        sheet.enabled = true;
        sheet.mode = ParticleSystemAnimationMode.Grid;
        sheet.numTilesX = 2;
        sheet.numTilesY = 2;
        sheet.animation = ParticleSystemAnimationType.WholeSheet;
        sheet.startFrame = 0f;
        // Normalized over the four frames; it never changes during a particle's life.
        sheet.frameOverTime = tile == CloudTile ? new ParticleSystem.MinMaxCurve(0.01f, 0.49f)
                                                : new ParticleSystem.MinMaxCurve((tile + 0.5f) / 4f);
    }

    // Four white shapes told apart by alpha only, 128 px each. Unity's default particle texture is dark towards its
    // edge, which draws a rim around every puff, so smoke looks like separate balls instead of one cloud.
    // Every shape ends before its tile does, so mipmaps do not bleed one into the next.
    static Texture2D Atlas()
    {
        const int n = 128;
        var tex = new Texture2D(n * 2, n * 2, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n * 4];
        for (int tile = 0; tile < 4; tile++)
        {
            int left = tile % 2 * n, bottom = (1 - tile / 2) * n;   // tile 0 is the top left one
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float a = tile == FlameTile ? Lick(u, v) : tile == GlowTile ? Dot(u, v) : Puff(u, v, tile * 7.3f);
                    px[(bottom + y) * n * 2 + left + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
        }
        tex.SetPixels32(px);
        tex.Apply(true, true);   // mipmaps, and no copy kept in RAM
        return tex;
    }

    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

    static float Dot(float u, float v) => Smooth(1f - Mathf.Sqrt(u * u + v * v) / 0.92f);

    // A billowy cloud with a lumpy edge and a mottled inside.
    static float Puff(float u, float v, float seed)
    {
        float r = Mathf.Sqrt(u * u + v * v);
        float edge = 0.62f + 0.6f * (Mathf.PerlinNoise(u * 2.6f + seed + 3f, v * 2.6f + seed + 3f) - 0.5f);
        float a = Smooth((edge + 0.16f - r) / 0.36f) * Smooth((0.94f - r) / 0.14f);
        return a * Mathf.Lerp(0.65f, 1.1f, Mathf.PerlinNoise(u * 3.5f + seed + 11f, v * 3.5f + seed + 11f));
    }

    // A ragged tongue of flame, tip up.
    static float Lick(float u, float v)
    {
        float t = Mathf.Clamp01((v + 0.85f) / 1.75f);   // 0 at the bottom, 1 at the tip
        float half = t < 0.3f ? Mathf.Lerp(0.3f, 0.62f, t / 0.3f) : 0.62f * (1f - (t - 0.3f) / 0.7f);
        half *= 0.55f + 0.9f * Mathf.PerlinNoise(u * 4f + 5f, v * 3f + 5f);
        float x = u + (Mathf.PerlinNoise(v * 2.2f + 9f, 0.3f) - 0.5f) * 0.7f * t;   // sways more towards the tip
        return Smooth((1f - Mathf.Abs(x) / Mathf.Max(0.01f, half)) * 1.1f)
             * Smooth((v + 0.92f) / 0.3f) * Smooth((0.94f - v) / 0.14f) * Smooth((0.94f - Mathf.Abs(u)) / 0.14f);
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

        // Puffs are turned (smoke also turning), so no two look the same.
        if (r.turn > 0f) main.startRotation = new ParticleSystem.MinMaxCurve(-r.turn, r.turn);
        if (r.smoke)
        {
            var spin = ps.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
        }
        UseTile(ps, r.tile);

        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 0.35f), new GradientColorKey(r.fadeTo.a > 0f ? r.fadeTo : Color.white, 1f) },
                  r.smoke   // smoke fades in quickly and out slowly, so puffs never pop into view
                      ? new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) }
                      : r.growEnd > 0f   // fireballs and flames stay solid for most of their life
                          ? new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.55f), new GradientAlphaKey(0f, 1f) }
                          : new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        fade.color = g;

        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.sharedMaterial = r.smoke ? smokeMaterial : material;
        rend.renderMode = r.stretch ? ParticleSystemRenderMode.Stretch
                        : r.flat ? ParticleSystemRenderMode.HorizontalBillboard : ParticleSystemRenderMode.Billboard;
        if (r.stretch) { rend.lengthScale = 2f; rend.velocityScale = 0.05f; }
        rend.sortingFudge = r.smoke ? 2f : 0f;   // smoke is drawn behind the fire born at the same spot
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

// The orange light of an explosion: full at once, then fades. Switched off between blasts.
public class BlastLight : MonoBehaviour
{
    const float Life = 0.25f;
    const float Height = 0.8f;                 // above the blast, so the ground around it is lit too
    const float IntensityPerRadius = 12f;
    const float MaxIntensity = 40f;
    const float BaseRange = 3f;
    const float RangePerRadius = 3f;

    Light lamp;
    float peak, age;

    void Awake()
    {
        lamp = gameObject.AddComponent<Light>();
        lamp.type = LightType.Point;
        lamp.color = Vfx.PlayerFire;
        lamp.shadows = LightShadows.None;
    }

    public void Flash(Vector3 position, float radius)
    {
        transform.position = position + Vector3.up * Height;
        peak = Mathf.Min(MaxIntensity, IntensityPerRadius * radius);
        age = 0f;
        lamp.range = BaseRange + RangePerRadius * radius;
        lamp.intensity = peak;
        lamp.enabled = enabled = true;
    }

    void Update()
    {
        age += Time.deltaTime;
        if (age >= Life) { lamp.enabled = enabled = false; return; }
        float k = 1f - age / Life;
        lamp.intensity = peak * k * k;
    }
}
