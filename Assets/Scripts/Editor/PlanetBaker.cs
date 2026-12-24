using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

// Paints each planet as seen from orbit (PlanetDef.orbit), for the PLANETS page: a colour map (alpha = water), a normal
// map from the same height field and a map of clouds and dust storms. All equirectangular, made from 3D noise on the
// sphere, so there is no seam at the date line and nothing is pinched at the poles. Around every level's marker the
// land matches that level: its MapLand says on which sides there are mountains, canyons and sea.
// Deterministic: the same data always paints the same planet. Menu: Planetio > Bake Planet Maps.
public static class PlanetBaker
{
    const int Width = 2048, Height = 1024, AirWidth = 1024, AirHeight = 512;
    const string Folder = "Assets/Art/Planets/Resources/Planets";   // Resources: loaded by name, only when the page is shown

    // ---- Features (angles in radians on the globe) ----------------------------------------
    const float PlainRadius = 0.12f;      // flat ground under a level's marker
    const float RegionRadius = 0.42f;     // how far a level's surroundings reach
    const float ReliefScale = 0.06f;     // height units to slope in the normal map

    struct Level
    {
        public Vector3 centre, east, north;
        public float[] azimuths;          // of the outline's control points
        public LandEdge[] edges;
    }

    [MenuItem("Planetio/Bake Planet Maps")]
    static void BakeAll()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:PlanetDef"))
        {
            var planet = AssetDatabase.LoadAssetAtPath<PlanetDef>(AssetDatabase.GUIDToAssetPath(guid));
            if (planet.orbit.hasMap) Bake(planet);
        }
    }

    public static void Bake(PlanetDef planet)
    {
        Directory.CreateDirectory(Folder);
        PlanetOrbit o = planet.orbit;
        var noise = new Noise3(o.seed);
        Level[] levels = Levels(planet);
        float seaLevel = SeaThreshold(noise, o.seaShare);

        var heights = new float[Width * Height];
        var colour = new Color32[Width * Height];
        Parallel.For(0, Height, y =>
        {
            for (int x = 0; x < Width; x++)
            {
                int i = y * Width + x;
                colour[i] = Surface(noise, o, levels, seaLevel, Direction((x + 0.5f) / Width, (y + 0.5f) / Height), out heights[i]);
            }
        });
        Save(planet.id + "_Surface", colour, Width, Height, false, TextureImporterFormat.ASTC_6x6, 2048);
        Save(planet.id + "_Normal", Normals(heights), Width, Height, true, TextureImporterFormat.ASTC_6x6, 1024);

        var air = new Color32[AirWidth * AirHeight];
        Vector3[] storms = Storms(o.seed);
        Parallel.For(0, AirHeight, y =>
        {
            for (int x = 0; x < AirWidth; x++)
                air[y * AirWidth + x] = Air(noise, storms, Direction((x + 0.5f) / AirWidth, (y + 0.5f) / AirHeight));
        });
        Save(planet.id + "_Air", air, AirWidth, AirHeight, false, TextureImporterFormat.ASTC_6x6, 1024);
        Debug.Log("PlanetBaker: baked " + planet.id + " into " + Folder);
    }

    // The same wrapping as PlanetView's sphere mesh.
    static Vector3 Direction(float u, float v)
    {
        float around = u * 2f * Mathf.PI, up = (v - 0.5f) * Mathf.PI;
        return new Vector3(-Mathf.Cos(around) * Mathf.Cos(up), Mathf.Sin(up), -Mathf.Sin(around) * Mathf.Cos(up));
    }

    static Level[] Levels(PlanetDef planet)
    {
        int n = planet.levels != null ? planet.levels.Length : 0;
        var levels = new Level[n];
        for (int l = 0; l < n; l++)
        {
            Vector3 centre = PlanetView.MarkerDirection(l, n);
            Vector3 east = Vector3.Cross(centre, Vector3.up).normalized;
            var level = new Level { centre = centre, east = east, north = Vector3.Cross(east, centre) };
            MapLand land = planet.levels[l].LoadLand();
            int count = land != null ? land.points.Length : 0;
            level.azimuths = new float[count];
            level.edges = new LandEdge[count];
            for (int i = 0; i < count; i++)
            {
                Vector2 mid = (land.points[i].position + land.points[(i + 1) % count].position) * 0.5f;
                level.azimuths[i] = Mathf.Atan2(mid.y, mid.x);
                level.edges[i] = land.points[i].edge;
            }
            levels[l] = level;
        }
        return levels;
    }

    // ---- Surface -----------------------------------------------------------------------------

    static Vector3 Warp(Noise3 noise, Vector3 d, float frequency, float amount) =>
        d + new Vector3(noise.Fbm(d * frequency, 4), noise.Fbm(d * frequency + new Vector3(19.1f, 7.3f, 3.7f), 4),
                        noise.Fbm(d * frequency + new Vector3(5.2f, 31.9f, 11.4f), 4)) * amount;

    static float Continent(Noise3 noise, Vector3 d) => noise.Fbm(Warp(noise, d, 1.6f, 0.5f) * 1.35f, 8);

    // The continent value below which seaShare of the globe lies.
    static float SeaThreshold(Noise3 noise, float share)
    {
        const int n = 6000;
        var values = new float[n];
        for (int i = 0; i < n; i++)
        {
            float y = 1f - 2f * (i + 0.5f) / n, r = Mathf.Sqrt(1f - y * y), a = i * 2.39996f;   // evenly spread points
            values[i] = Continent(noise, new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
        }
        System.Array.Sort(values);
        return values[Mathf.Clamp((int)(share * n), 0, n - 1)];
    }

    static float Smooth(float from, float to, float value)
    {
        float t = Mathf.Clamp01((value - from) / (to - from));
        return t * t * (3f - 2f * t);
    }

    static Color32 Surface(Noise3 noise, PlanetOrbit o, Level[] levels, float seaLevel, Vector3 d, out float height)
    {
        Vector3 q = Warp(noise, d, 2.6f, 0.22f);
        float fine = noise.Fbm(d * 38f, 4);
        float grain = noise.Fbm(d * 110f, 3);

        // Continents: positive is land.
        float h = (Continent(noise, d) - seaLevel) * 0.75f;

        // Long mountain ranges: ridged noise along belts that wander over the globe.
        float belt = 1f - Mathf.Abs(noise.Fbm(q * 2.1f + new Vector3(41f, 3f, 17f), 3)) * 2.4f;
        float range = Smooth(0.55f, 0.95f, belt) * Smooth(-0.05f, 0.2f, noise.Fbm(q * 1.7f + new Vector3(8f, 29f, 2f), 3)) * o.mountains;
        float ridge = noise.Ridged(Warp(noise, q, 9f, 0.05f) * 11f, 6);

        // Canyons: a narrow, branching cut along the zero line of a noise, only in some regions.
        float region = Smooth(0.0f, 0.18f, noise.Fbm(d * 1.9f + new Vector3(13f, 43f, 9f), 3));
        Vector3 cq = Warp(noise, q, 7f, 0.07f);
        float main = Mathf.Abs(noise.Fbm(cq * 2.7f + new Vector3(3f, 11f, 23f), 4));
        float side = Mathf.Abs(noise.Fbm(cq * 9f + new Vector3(31f, 1f, 5f), 3));
        float canyon = Mathf.Max(1f - Smooth(0.006f, 0.03f, main), (1f - Smooth(0.01f, 0.045f, side)) * (1f - Smooth(0.03f, 0.13f, main)) * 0.7f);
        canyon *= region * o.canyons;

        // What the levels are like, around their markers.
        float plain = 0f, levelSea = 0f;
        foreach (Level level in levels)
        {
            float dot = Vector3.Dot(d, level.centre);
            if (dot < 0.8f) continue;
            float r = Mathf.Acos(Mathf.Min(1f, dot));
            float wobble = noise.Fbm(d * 7f, 4), jag = noise.Fbm(d * 22f, 3);
            float reach = r + wobble * 0.14f + jag * 0.03f;
            if (reach > RegionRadius + 0.1f) continue;
            float azimuth = Mathf.Atan2(Vector3.Dot(d, level.north), Vector3.Dot(d, level.east)) + wobble * 0.9f;

            // How much of each kind of edge the outline has in this direction.
            float mountain = 0f, sea = 0f, cut = 0f, total = 1e-4f;
            for (int i = 0; i < level.edges.Length; i++)
            {
                float away = Mathf.DeltaAngle(azimuth * Mathf.Rad2Deg, level.azimuths[i] * Mathf.Rad2Deg) / 30f;
                float w = Mathf.Exp(-away * away);
                total += w;
                if (level.edges[i] == LandEdge.Mountain) mountain += w;
                else if (level.edges[i] == LandEdge.Sea) sea += w;
                else if (level.edges[i] == LandEdge.Canyon) cut += w;
            }
            mountain /= total; sea /= total; cut /= total;

            float near = 1f - Smooth(RegionRadius * 0.6f, RegionRadius, reach);
            plain = Mathf.Max(plain, 1f - Smooth(PlainRadius * 0.7f, PlainRadius * 1.5f, reach));
            float around = Smooth(PlainRadius * 0.8f, PlainRadius * 1.5f, reach) * near;

            float m = Smooth(0.2f, 0.65f, mountain) * around;
            range = Mathf.Max(range, m);
            h = Mathf.Lerp(h, Mathf.Max(h, 0.12f), m);

            float s = Smooth(0.2f, 0.55f, sea) * Smooth(PlainRadius * 1.0f, PlainRadius * 1.3f, reach) * (1f - Smooth(RegionRadius * 0.75f, RegionRadius * 1.1f, reach));
            levelSea = Mathf.Max(levelSea, s);
            h = Mathf.Lerp(h, -0.06f - 0.45f * Smooth(PlainRadius * 1.2f, RegionRadius * 0.8f, reach) + jag * 0.12f, s);

            // The level's own canyon: a winding cut past the edge of its plain, with side branches.
            float line = r - PlainRadius * 1.75f + wobble * 0.09f + jag * 0.025f;   // just outside the marker
            float own = (1f - Smooth(0.012f, 0.032f, Mathf.Abs(line))) * Smooth(0.2f, 0.5f, cut);
            float branch = (1f - Smooth(0.01f, 0.05f, side)) * (1f - Smooth(0.02f, 0.1f, Mathf.Abs(line))) * Smooth(0.2f, 0.5f, cut);
            canyon = Mathf.Max(canyon, Mathf.Max(own, branch * 0.7f));

            // Land under the marker itself, never open water.
            float p = 1f - Smooth(PlainRadius, PlainRadius * 1.3f, reach);
            h = Mathf.Lerp(h, Mathf.Max(h, 0.07f), p);
        }

        float land = Smooth(-0.004f, 0.012f, h + fine * 0.035f + grain * 0.012f);
        range *= land * Smooth(0f, 0.06f, h) * (1f - plain);
        canyon *= land * (1f - plain) * (1f - levelSea);
        float peak = range * ridge * ridge;

        // Dunes: parallel crests in broad sandy regions.
        float sandy = Smooth(-0.02f, 0.16f, noise.Fbm(d * 2.4f + new Vector3(61f, 2f, 77f), 4)) * (1f - Smooth(0f, 0.25f, range)) * o.dunes;
        float wave = Mathf.Sin(Vector3.Dot(q, new Vector3(0.35f, 0.9f, 0.25f)) * 170f + noise.Fbm(d * 9f, 3) * 14f);
        float dune = sandy * (wave * 0.5f + 0.5f) * Smooth(-0.1f, 0.15f, noise.Fbm(d * 17f, 3));

        // Height for the normal map; the sea is flat.
        height = land * (Mathf.Max(h, 0f) * 0.25f + peak * 0.75f + dune * 0.018f + fine * 0.025f + grain * 0.008f - canyon * 0.22f);

        // ---- Colour ----
        float tone = noise.Fbm(q * 3.3f, 5);
        float tone2 = noise.Fbm(q * 5.9f + new Vector3(71f, 13f, 4f), 5);
        Color c = Color.Lerp(o.sand, o.sandDark, Smooth(-0.14f, 0.2f, tone));
        c = Color.Lerp(c, o.basalt, Smooth(0.08f, 0.24f, tone2) * 0.8f);                                 // old lava plains
        c = Color.Lerp(c, o.salt, Smooth(0.14f, 0.26f, -tone2) * (1f - Smooth(0.04f, 0.14f, h)) * 0.75f);   // pale flats in the low land
        c = Color.Lerp(c, o.sand * 1.07f, sandy * 0.7f);
        c *= 1f + (dune - sandy * 0.5f) * 0.14f;
        float rocky = Smooth(0.05f, 0.55f, range);
        c = Color.Lerp(c, Color.Lerp(o.rock, o.basalt, Smooth(-0.1f, 0.15f, tone) * 0.6f), rocky * 0.85f);
        c *= 1f + rocky * (ridge - 0.45f) * 0.55f;                                                      // shaded valleys, pale crests
        c = Color.Lerp(c, o.salt, Smooth(0.5f, 0.85f, peak) * 0.35f);
        // Canyon: pale rim, dark floor.
        c = Color.Lerp(c, o.sand * 1.12f, Smooth(0.02f, 0.3f, canyon) * (1f - Smooth(0.35f, 0.6f, canyon)) * 0.6f);
        c = Color.Lerp(c, o.rock * 0.5f, Smooth(0.3f, 0.8f, canyon));
        // Polar ground is paler and greyer.
        float polar = Smooth(0.72f, 0.95f, Mathf.Abs(d.y) + fine * 0.2f);
        c = Color.Lerp(c, o.salt, polar * 0.55f);
        c *= 1f + fine * 0.22f + grain * 0.14f;

        float depth = -h - fine * 0.035f;
        Color water = Color.Lerp(o.shallow, o.deep, Smooth(0.0f, 0.13f, depth));
        water = Color.Lerp(water, o.deep * 0.75f, Smooth(0.12f, 0.35f, depth));
        water = Color.Lerp(water, o.sandDark, (1f - Smooth(0f, 0.02f, depth)) * 0.45f);                    // sand seen through the shallows
        water *= 1f + noise.Fbm(q * 14f, 3) * 0.12f;
        // A thin wet, dark shore.
        c = Color.Lerp(c, c * 0.72f, (1f - Smooth(0.005f, 0.035f, h)) * land);

        c = Color.Lerp(water, c, land);
        c.a = 1f - land;
        return c;
    }

    // Tangent space normals: x along u (east), y along v (north).
    static Color32[] Normals(float[] heights)
    {
        var normals = new Color32[Width * Height];
        Parallel.For(0, Height, y =>
        {
            float cos = Mathf.Max(0.15f, Mathf.Cos(((y + 0.5f) / Height - 0.5f) * Mathf.PI));
            int up = Mathf.Min(y + 1, Height - 1), down = Mathf.Max(y - 1, 0);
            for (int x = 0; x < Width; x++)
            {
                float dx = (heights[y * Width + (x + 1) % Width] - heights[y * Width + (x + Width - 1) % Width]) / (4f * Mathf.PI / Width * cos);
                float dy = (heights[up * Width + x] - heights[down * Width + x]) / (2f * Mathf.PI / Height);
                Vector3 n = new Vector3(-dx * ReliefScale, -dy * ReliefScale, 1f).normalized;
                normals[y * Width + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }
        });
        return normals;
    }

    // ---- Clouds and dust -------------------------------------------------------------------------

    // xyz = centre of a storm (length = its radius in radians + 1).
    static Vector3[] Storms(int seed)
    {
        var rng = new System.Random(seed * 31 + 7);
        var storms = new Vector3[7];
        for (int i = 0; i < storms.Length; i++)
        {
            float around = (i + (float)rng.NextDouble() * 0.7f) / storms.Length * 2f * Mathf.PI;
            float up = ((float)rng.NextDouble() - 0.5f) * 1.5f;
            var centre = new Vector3(Mathf.Cos(around) * Mathf.Cos(up), Mathf.Sin(up), Mathf.Sin(around) * Mathf.Cos(up));
            storms[i] = centre * (1f + Mathf.Lerp(0.18f, 0.48f, (float)rng.NextDouble()));
        }
        return storms;
    }

    // R = thin clouds, G = dust.
    static Color32 Air(Noise3 noise, Vector3[] storms, Vector3 d)
    {
        // Everything inside a storm is twisted around its centre, which draws the noise out into curling arms.
        Vector3 twisted = d;
        float inside = 0f;
        for (int i = 0; i < storms.Length; i++)
        {
            float radius = storms[i].magnitude - 1f;
            Vector3 centre = storms[i].normalized;
            float away = Mathf.Acos(Mathf.Clamp(Vector3.Dot(d, centre), -1f, 1f)) / radius;
            if (away > 2.2f) continue;
            float fall = Mathf.Exp(-away * away);
            twisted = Quaternion.AngleAxis((i % 2 == 0 ? 130f : -130f) * fall, centre) * twisted;
            inside = Mathf.Max(inside, 1f - Smooth(0.2f, 1.5f, away + noise.Fbm(d * 5f, 4) * 1.6f));
        }

        Vector3 q = Warp(noise, twisted, 3.2f, 0.3f);
        var stretched = new Vector3(q.x, q.y * 3.2f, q.z);   // winds blow along the parallels
        float streak = noise.Fbm(stretched * 5f, 6) + noise.Fbm(q * 19f, 4) * 0.35f;
        float dust = inside * Smooth(-0.16f, 0.24f, streak);
        dust = Mathf.Max(dust, Smooth(0.14f, 0.34f, noise.Fbm(stretched * 2.3f + new Vector3(9f, 55f, 21f), 6)) * 0.3f);   // faint haze bands

        Vector3 w = Warp(noise, twisted, 4.5f, 0.35f);
        var wisp = new Vector3(w.x, w.y * 4f, w.z);
        float cloud = Smooth(0.04f, 0.32f, noise.Fbm(wisp * 4f + new Vector3(2f, 71f, 38f), 7))
                      * Smooth(-0.06f, 0.16f, noise.Fbm(d * 3.1f + new Vector3(44f, 6f, 12f), 4));
        cloud *= Mathf.Clamp01(0.75f + noise.Fbm(w * 30f, 3) * 1.6f);

        return new Color(cloud, dust, 0f, 1f);
    }

    // ---- Files -------------------------------------------------------------------------------------

    static void Save(string name, Color32[] pixels, int width, int height, bool normal, TextureImporterFormat android, int maxSize)
    {
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texture.SetPixels32(pixels);
        string path = Folder + "/" + name + ".png";
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path);

        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        importer.sRGBTexture = !normal && !name.EndsWith("_Air");   // the air map holds densities, not colour
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = false;   // alpha is the water mask; dilating colour under it would repaint the land
        importer.mipmapEnabled = true;
        importer.wrapModeU = TextureWrapMode.Repeat;
        importer.wrapModeV = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Trilinear;
        importer.anisoLevel = 4;
        importer.maxTextureSize = maxSize;
        var settings = importer.GetPlatformTextureSettings("Android");
        settings.overridden = true;
        settings.maxTextureSize = maxSize;
        settings.format = android;
        importer.SetPlatformTextureSettings(settings);
        importer.SaveAndReimport();
    }

    // Gradient noise in three dimensions (Unity's Mathf.PerlinNoise only has two), safe to read from many threads.
    class Noise3
    {
        readonly int[] p = new int[512];

        public Noise3(int seed)
        {
            var rng = new System.Random(seed);
            for (int i = 0; i < 256; i++) p[i] = i;
            for (int i = 255; i > 0; i--) { int j = rng.Next(i + 1); (p[i], p[j]) = (p[j], p[i]); }
            for (int i = 0; i < 256; i++) p[i + 256] = p[i];
        }

        static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        static float Grad(int hash, float x, float y, float z)
        {
            int h = hash & 15;
            float u = h < 8 ? x : y, v = h < 4 ? y : h == 12 || h == 14 ? x : z;
            return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v);
        }

        // About -0.8 to 0.8.
        public float At(float x, float y, float z)
        {
            int fx = Mathf.FloorToInt(x), fy = Mathf.FloorToInt(y), fz = Mathf.FloorToInt(z);
            x -= fx; y -= fy; z -= fz;
            int X = fx & 255, Y = fy & 255, Z = fz & 255;
            float u = Fade(x), v = Fade(y), w = Fade(z);
            int a = p[X] + Y, aa = p[a] + Z, ab = p[a + 1] + Z, b = p[X + 1] + Y, ba = p[b] + Z, bb = p[b + 1] + Z;
            float x1 = Mathf.LerpUnclamped(Grad(p[aa], x, y, z), Grad(p[ba], x - 1, y, z), u);
            float x2 = Mathf.LerpUnclamped(Grad(p[ab], x, y - 1, z), Grad(p[bb], x - 1, y - 1, z), u);
            float x3 = Mathf.LerpUnclamped(Grad(p[aa + 1], x, y, z - 1), Grad(p[ba + 1], x - 1, y, z - 1), u);
            float x4 = Mathf.LerpUnclamped(Grad(p[ab + 1], x, y - 1, z - 1), Grad(p[bb + 1], x - 1, y - 1, z - 1), u);
            return Mathf.LerpUnclamped(Mathf.LerpUnclamped(x1, x2, v), Mathf.LerpUnclamped(x3, x4, v), w);
        }

        public float Fbm(Vector3 d, int octaves)
        {
            float sum = 0f, amplitude = 0.5f;
            for (int i = 0; i < octaves; i++)
            {
                sum += At(d.x, d.y, d.z) * amplitude;
                d = d * 2.03f + new Vector3(11.3f, 5.7f, 8.9f);
                amplitude *= 0.52f;
            }
            return sum;
        }

        // Sharp crests, 0..1.
        public float Ridged(Vector3 d, int octaves)
        {
            float sum = 0f, amplitude = 0.55f, weight = 1f;
            for (int i = 0; i < octaves; i++)
            {
                float r = 1f - Mathf.Abs(At(d.x, d.y, d.z)) * 1.6f;
                r = Mathf.Clamp01(r);
                r *= r * weight;
                weight = Mathf.Clamp01(r * 2f);
                sum += r * amplitude;
                d = d * 2.11f + new Vector3(3.1f, 17.7f, 9.2f);
                amplitude *= 0.5f;
            }
            return Mathf.Clamp01(sum);
        }
    }
}
