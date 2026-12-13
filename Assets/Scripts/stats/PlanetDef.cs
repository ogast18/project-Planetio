using UnityEngine;

// A planet: a list of levels played in order. Winning the last one captures the planet,
// and a captured planet produces its materials every real-time hour (see Campaign).
[CreateAssetMenu(fileName = "NewPlanet", menuName = "Planetio/Planet")]
public class PlanetDef : ScriptableObject
{
    [Tooltip("Key in the save file. Filled from the asset name; do not change it after release or saved progress is lost")]
    public string id;
    public string displayName;
    [Tooltip("Tint of the planet sphere in the menu")]
    public Color color = Color.white;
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
