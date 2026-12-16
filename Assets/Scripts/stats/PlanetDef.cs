using UnityEngine;

// A planet: a list of levels played in order. Winning the last one captures the planet,
// and a captured planet produces its materials every real-time hour (see Campaign).
[CreateAssetMenu(fileName = "NewPlanet", menuName = "Planetio/Planet")]
public class PlanetDef : ScriptableObject
{
    [Tooltip("Key in the save file. Filled from the asset name; do not change it after release or saved progress is lost")]
    public string id;
    public string displayName;
    [Tooltip("Menu: the glow of the planet's atmosphere. A planet without a ground material is also tinted with it")]
    public Color color = Color.white;
    [Header("Ground")]
    [Tooltip("Textured URP Lit material for the ground of this planet's levels and of the hangar stage. Empty = MapBuilder's plain colour")]
    public Material groundMaterial;
    [Min(0.5f), Tooltip("World units one texture tile covers on the ground")]
    public float groundTileSize = 8f;
    [Tooltip("Average colour of the ground: tints track marks, wheel marks and the flying hull's dust")]
    public Color groundColor = new Color(0.62f, 0.52f, 0.38f);
    [Tooltip("Border wall around the map (textured URP Lit). Empty = the plain coloured border")]
    public Material wallMaterial;

    [Tooltip("In play order. Level n unlocks when level n-1 is won")]
    public LevelDef[] levels;

    [Header("Passive income (after capture)")]
    [Tooltip("Produced for every full hour since the last claim")]
    public MaterialAmount[] incomePerHour;
    [Min(1f), Tooltip("Hours of income that pile up while the player is away")]
    public float incomeCapHours = 12f;

    void OnValidate()
    {
        if (string.IsNullOrEmpty(id)) id = name;
    }
}
