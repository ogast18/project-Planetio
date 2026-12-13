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

    [Header("Difficulty (on top of each wave's own numbers)")]
    [Min(0.1f)] public float enemyHealthMultiplier = 1f;
    [Min(0.1f)] public float enemyDamageMultiplier = 1f;
    [Min(0.1f), Tooltip("Multiplies the enemies per spawner of every wave (rounded up)")]
    public float enemyCountMultiplier = 1f;

    void OnValidate()
    {
        if (string.IsNullOrEmpty(id)) id = name;
    }
}
