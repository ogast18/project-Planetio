using UnityEngine;

// Every shared sound and the two music tracks. Each AudioClip[] is a group of variations: one is picked at random.
// An empty group is silent, so the game works with no sounds assigned.
// Optional: create one asset named exactly "SoundBank" inside a folder called Resources
// (Assets/Resources/SoundBank.asset). Without it everything is silent.
// Per-weapon and per-enemy sounds live on TurretStats and EnemyStats.
[CreateAssetMenu(fileName = "SoundBank", menuName = "Planetio/Sound Bank")]
public class SoundBank : ScriptableObject
{
    [Header("Combat")]
    public AudioClip[] explosion;          // kamikaze blast
    public AudioClip[] explosionSmall;     // not played by any hook yet
    public AudioClip[] bulletHitMetal;     // armour, vehicles, walls
    public AudioClip[] bulletHitFlesh;     // aliens (anything of the Enemy team)
    public AudioClip[] enemyDeathAlien;    // used when the enemy's own Death Sound is empty
    public AudioClip[] vehicleHit;
    public AudioClip[] baseHit;
    public AudioClip[] wallBreak;
    [Range(0f, 1f), Tooltip("Bullet hits come many times a second, so they are played quieter than the rest")]
    public float hitVolume = 0.5f;

    [Header("Loot")]
    public AudioClip[] pickupMaterial;
    public AudioClip[] pickupBlueprint;

    [Header("Game flow and UI")]
    public AudioClip[] uiClick;
    public AudioClip[] waveStart;
    public AudioClip[] victory;
    public AudioClip[] defeat;

    [Header("Boss")]
    public AudioClip[] bossRoar;
    public AudioClip[] bossSlam;
    public AudioClip[] summon;

    [Header("Base lander")]
    public AudioClip[] baseEngine;         // lander landing / take-off
    public AudioClip[] baseDoor;           // lander door opening / closing
    public AudioClip[] baseSiren;          // every 2 s while the vehicle must drive back

    [Header("Music (loops)")]
    public AudioClip musicMenu;
    public AudioClip musicBattle;

    static SoundBank instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; }

    public static SoundBank Instance
    {
        get
        {
            if (instance == null)
            {
                instance = Resources.Load<SoundBank>("SoundBank");
                if (instance == null) instance = CreateInstance<SoundBank>();   // all empty = silent
            }
            return instance;
        }
    }
}
