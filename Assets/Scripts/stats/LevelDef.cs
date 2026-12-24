using UnityEngine;

// One playable level: which scene to load and how much harder it is than the scene's own waves.
// Levels may share a scene (the demo reuses one map with higher multipliers).
[CreateAssetMenu(fileName = "NewLevel", menuName = "Planetio/Level")]
public class LevelDef : ScriptableObject
{
    [Tooltip("Key in the save file. Filled from the asset name; do not change it after release or saved progress is lost")]
    public string id;
    public string displayName;
    [Tooltip("Scene name, it must be in the Build Settings")]
    public string sceneName;
    [Tooltip("Name of this level's MapLand asset (in a Resources folder): its outline and the land around it. Empty = the plain rectangle with border walls")]
    public string land;

    [Header("Difficulty (on top of each wave's own numbers)")]
    [Min(0.1f)] public float enemyHealthMultiplier = 1f;
    [Min(0.1f)] public float enemyDamageMultiplier = 1f;
    [Min(0.1f), Tooltip("Multiplies the enemies per spawner of every wave (rounded up)")]
    public float enemyCountMultiplier = 1f;

    // Loaded by name, so only the land in use is in memory (a reference would pull in every level's meshes).
    public MapLand LoadLand() => string.IsNullOrEmpty(land) ? null : Resources.Load<MapLand>(land);

    void OnValidate()
    {
        if (string.IsNullOrEmpty(id)) id = name;
    }
}
