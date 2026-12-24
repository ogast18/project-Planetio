using System;
using UnityEngine;

// What lies beyond one stretch of a level's outline.
public enum LandEdge { Mountain, Canyon, Sea, Scrap }

// A control point of the outline. Its kind and height count from this point to the next one.
[Serializable]
public struct LandPoint
{
    public Vector2 position;    // metres from the map's centre (x, z)
    public LandEdge edge;
    [Tooltip("Mountain: height. Canyon: depth. Scrap: height of the bank. Sea: not used")]
    public float height;
}

// A big scrap heap standing on the land, placed by the bake.
[Serializable]
public struct LandPlacement
{
    public int prop;            // index into PlanetLandscape.scrap
    public Vector3 position;
    public Quaternion rotation;
    public float scale;
    public bool detail;         // left out on LOW graphics
}

// Where enemies come out: a cave in the mountain edge or a nest of scrap, just outside the outline.
public enum EntranceKind { Cave, BigCave, ScrapNest }   // BigCave = the boss's own, also used like a Cave

[Serializable]
public struct LandEntrance
{
    public EntranceKind kind;
    [Tooltip("Metres from the map's centre (x, z). Cave: middle of the threshold. Nest: middle of its hollow")]
    public Vector2 position;
    [Range(0f, 360f), Tooltip("Compass direction enemies walk out: 0 = away from the game camera, 90 = +X")]
    public float heading;
}

// One level's shape: the outline of the playable area and the land around it. The outline is edited by hand (select the
// asset and drag the points in the Scene view), everything below "Baked" is made from it by the Bake button
// (Editor/LandBaker.cs). MapBuilder reads it; no asset on a MapBuilder = the plain rectangle with border walls.
// Binary, so the baked meshes take half the space they would as text.
[PreferBinarySerialization]
[CreateAssetMenu(fileName = "NewLand", menuName = "Planetio/Level Land")]
public class MapLand : ScriptableObject
{
    public PlanetDef planet;
    [Tooltip("Closed loop, counter-clockwise seen from above, inside the MapBuilder's rectangle")]
    public LandPoint[] points;
    [Tooltip("Another number gives the same outline other rocks and ridges")]
    public int seed = 1;
    public float seaLevel = -2.2f;

    [Header("Enemy entrances (bake again after a change)")]
    [Tooltip("Each serves the spawner nearest to it. A level with none spawns in the open")]
    public LandEntrance[] entrances;

    [Header("Hangar (the menu stands the models here)")]
    [Tooltip("Flat open ground, at least 12 m inside the outline (the hull page drives a 7 m circle around it). x, z from the map's centre")]
    public Vector2 hangarSpot;
    [Range(0f, 360f), Tooltip("Compass direction the hangar camera starts looking: 0 = away from the game camera, 90 = +X")]
    public float hangarHeading;

    [Header("Baked (do not edit)")]
    [HideInInspector] public Vector2[] outline;     // the smoothed loop: the barrier follows it
    [HideInInspector] public bool[] openEdge;       // per outline segment: a drop, so bullets fly on
    [HideInInspector] public byte[] field;          // signed distance to the outline, one byte per cell
    [HideInInspector] public int fieldWidth, fieldHeight;
    public Mesh[] high;                             // land chunks on HIGH graphics
    public Mesh[] low;                              // and on MEDIUM and LOW
    public Mesh water;
    public LandPlacement[] scrap;

    public const float FieldCell = 0.25f;           // metres
    public const float FieldStep = 0.05f;           // metres per byte value
    public const float FieldZero = 120f;            // the byte value on the outline: -6 m to +6.75 m

    // Metres from the outline at a position given from the map's centre: positive inside, clamped to about 6 m.
    public float SignedDistance(float x, float z)
    {
        float u = x / FieldCell + (fieldWidth - 1) * 0.5f;
        float v = z / FieldCell + (fieldHeight - 1) * 0.5f;
        if (u < 0f || v < 0f || u >= fieldWidth - 1 || v >= fieldHeight - 1) return -FieldZero * FieldStep;
        int i = (int)u, j = (int)v;
        float fu = u - i, fv = v - j;
        int k = j * fieldWidth + i;
        float a = Mathf.Lerp(field[k], field[k + 1], fu);
        float b = Mathf.Lerp(field[k + fieldWidth], field[k + fieldWidth + 1], fu);
        return (Mathf.Lerp(a, b, fv) - FieldZero) * FieldStep;
    }
}
