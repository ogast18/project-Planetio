using UnityEngine;

// The numbers behind loot pickups and the starting loadout.
// Optional: create one asset named exactly "LootSettings" inside a folder called Resources
// (Assets/Resources/LootSettings.asset). Without it the defaults below are used.
[CreateAssetMenu(fileName = "LootSettings", menuName = "Planetio/Loot Settings")]
public class LootSettings : ScriptableObject
{
    [Tooltip("Optional model for a pickup. Without one, a small cube is made in code. Colors are set through _BaseColor")]
    public GameObject pickupPrefab;

    [Header("Pickups")]
    [Min(0.1f), Tooltip("The vehicle this close pulls the pickup in")]
    public float magnetRadius = 3f;
    [Min(0.1f), Tooltip("The vehicle this close collects the pickup")]
    public float collectRadius = 0.6f;
    [Min(0.1f)] public float magnetSpeed = 12f;
    [Min(1f), Tooltip("Seconds before an uncollected pickup vanishes")]
    public float lifetime = 20f;
    [Min(0f), Tooltip("It blinks during the last seconds")]
    public float blinkTime = 3f;
    [Min(0f), Tooltip("Drops land randomly this far from where the enemy died")]
    public float scatter = 0.8f;

    [Header("Start")]
    [Tooltip("Tier 1 blueprints the player owns from the start")]
    public Blueprint[] starterBlueprints;

    [Header("Progression")]
    [Tooltip("Every blueprint in the game. The hangar and the item registry are built from this list")]
    public Blueprint[] allBlueprints;
    [Tooltip("Cost of a hull's level 1 to 2 step. Later steps cost more (Level Cost Growth)")]
    public MaterialAmount[] hullLevelCost;
    [Tooltip("Cost of a turret's level 1 to 2 step. Later steps cost more (Level Cost Growth)")]
    public MaterialAmount[] turretLevelCost;
    [Min(1f), Tooltip("Each level multiplies the level-up cost by this")]
    public float levelCostGrowth = 1.15f;
    [Tooltip("The materials shown in the hangar's top bar, in display order")]
    public LootMaterial[] allMaterials;

    [Header("Campaign")]
    [Tooltip("The planets of the menu. The demo uses the first one")]
    public PlanetDef[] planets;
    [Tooltip("Scene the end screen returns to. If it is not in the Build Settings the level just restarts")]
    public string menuScene = "Menu";

    static LootSettings instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; }

    public static LootSettings Instance
    {
        get
        {
            if (instance == null)
            {
                instance = Resources.Load<LootSettings>("LootSettings");
                if (instance == null) instance = CreateInstance<LootSettings>();   // defaults
            }
            return instance;
        }
    }
}
