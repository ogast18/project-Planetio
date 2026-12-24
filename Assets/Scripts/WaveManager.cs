using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Runs the waves of a level: wave 1, a break, wave 2, a break, wave 3...
// It starts every wave on every EnemySpawner in the scene (each spawner spawns the wave's count),
// waits until the wave is defeated, then runs a break. The base repairs itself during breaks (see PlayerBase).
// The level counts as won only after the LAST wave is defeated, so your existing win check keeps working.
// Put this on an empty object in the scene.
public class WaveManager : MonoBehaviour
{
    public static WaveManager Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; }

    [System.Serializable]
    public class Wave
    {
        [Min(1), Tooltip("How many enemies EACH spawner creates in this wave")]
        public int enemiesPerSpawner = 8;
        [Min(0.1f), Tooltip("Seconds between spawns")]
        public float interval = 3f;
        [Min(1), Tooltip("A spawner waits while this many of its enemies are alive")]
        public int maxAlive = 5;
        [Min(0.1f), Tooltip("Enemy health multiplier for this wave")]
        public float healthMultiplier = 1f;
        [Min(0.1f), Tooltip("Enemy damage multiplier for this wave")]
        public float damageMultiplier = 1f;
        [Tooltip("Optional: this wave's own enemy mix. Empty = each spawner's own Enemy Types")]
        public EnemySpawner.EnemyType[] enemyTypes;
        [Tooltip("Optional: a boss spawned once during this wave, at the first spawner. The wave ends only when it is dead too")]
        public GameObject boss;
        [Range(0f, 1f), Tooltip("The boss appears when this share of the wave's other enemies is defeated (0 = at the start)")]
        public float bossAtDefeated = 0.75f;
        [Min(0), Tooltip("Break after this wave, in seconds (not used after the last wave)")]
        public float breakSeconds = 10f;
    }

    [Header("Waves (tune these)")]
    public float firstWaveDelay = 3f;       // seconds before wave 1
    public Wave[] waves =
    {
        new Wave { enemiesPerSpawner = 8,  healthMultiplier = 1f,   damageMultiplier = 1f   },
        new Wave { enemiesPerSpawner = 12, healthMultiplier = 1.3f, damageMultiplier = 1.2f },
        new Wave { enemiesPerSpawner = 16, healthMultiplier = 1.6f, damageMultiplier = 1.4f },
    };

    [Header("On-screen wave banner, break text and skip / retreat buttons")]
    public bool showHud = true;             // read once in Start; turn off once you have a real wave display

    const float HudTop = 140f;              // wave text distance from the top, in reference pixels (clear of the enemies-left message)
    const float ButtonsTop = 204f;          // the break buttons sit right under the text (BaseAlertHud's arrow starts below them)

    public enum State { Waiting, Fighting, Break, Done }
    public State CurrentState { get; private set; } = State.Waiting;

    public bool IsBreak => CurrentState == State.Break;
    public float BreakTimeLeft => Mathf.Max(0f, timer);
    public int WaveNumber => waveIndex + 1;
    public int WaveCount => waves != null ? waves.Length : 0;

    readonly List<EnemySpawner> spawners = new List<EnemySpawner>();
    int waveIndex;
    float timer;
    GameObject hudRoot, buttonsRoot;
    TextMeshProUGUI hudText;
    Button retreatButton;
    State shownState;                       // what the text shows now, so it is rebuilt only when one of these changes
    int shownWave = -1, shownSeconds;
    bool shownConfirm;
    WaveBanner banner;
    Health bossHealth;                     // the boss of the current wave while it is alive, else null
    GameObject pendingBoss;                 // the boss waiting for the wave to reach bossAtDefeated, else null
    float pendingBossAt, pendingHealth, pendingDamage;
    float retreatConfirmUntil;              // the RETREAT button asks for a second tap until this time

    void Awake() { Instance = this; }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        spawners.AddRange(EnemySpawner.All);

        if (spawners.Count == 0 || waves == null || waves.Length == 0)
        {
            Debug.LogWarning("WaveManager needs at least one EnemySpawner in the scene and at least one wave. It is switching itself off.", this);
            enabled = false;
            return;
        }

        // From now on the spawners wait for us, and the level can't be won between waves.
        foreach (EnemySpawner s in spawners)
        {
            s.waveControlled = true;
            s.KeepOpen = true;
        }

        waveIndex = 0;
        bossHealth = null;
        pendingBoss = null;
        CurrentState = State.Waiting;
        timer = firstWaveDelay;

        if (showHud) BuildHud();
    }

    void Update()
    {
        UpdateHud();
        if (Cinematic.IsOn) return;   // the base is landing or taking off: no countdown, no next wave

        switch (CurrentState)
        {
            case State.Waiting:
                // The first-wave countdown starts only after the player has deployed the base.
                if (BasePlacement.Instance != null && BasePlacement.Instance.IsPlacing) break;
                timer -= Time.deltaTime;
                if (timer <= 0f) StartWave();
                break;

            case State.Fighting:
                if (pendingBoss != null && BossDue())
                {
                    SpawnBoss(pendingBoss, pendingHealth, pendingDamage);
                    pendingBoss = null;
                }
                if (pendingBoss == null && bossHealth == null && AllSpawnersDone()) EndWave();
                break;

            case State.Break:
                timer -= Time.deltaTime;

                // Enter skips the break in the editor (on the phone, use the on-screen button).
                var kb = Keyboard.current;
                if (kb != null && kb.enterKey.wasPressedThisFrame) SkipBreak();

                if (timer <= 0f)
                {
                    waveIndex++;
                    StartWave();
                }
                break;
        }
    }

    // Ends the current break right away. Also what a "skip" button should call.
    public void SkipBreak()
    {
        if (IsBreak) timer = 0f;
    }

    // Enemies each spawner sends in this wave (the chosen level adds more).
    static int CountPerSpawner(Wave w)
    {
        LevelDef level = GameSession.Level;
        return level != null ? Mathf.Max(1, Mathf.CeilToInt(w.enemiesPerSpawner * level.enemyCountMultiplier)) : w.enemiesPerSpawner;
    }

    // Before the first wave the spawners still hold their scene values, so the HUD asks here instead.
    public int FirstWaveTotal
    {
        get
        {
            if (waves == null || waves.Length == 0) return 0;
            int n = 0;
            foreach (EnemySpawner s in spawners) if (s != null) n++;
            return n * CountPerSpawner(waves[0]);
        }
    }

    void StartWave()
    {
        Wave w = waves[waveIndex];
        Audio.PlayUI(SoundBank.Instance.waveStart);

        // The chosen level makes every wave harder (no session = x1).
        LevelDef level = GameSession.Level;
        float health = w.healthMultiplier, damage = w.damageMultiplier;
        int count = CountPerSpawner(w);
        if (level != null)
        {
            health *= level.enemyHealthMultiplier;
            damage *= level.enemyDamageMultiplier;
        }

        foreach (EnemySpawner s in spawners)
        {
            if (s == null) continue;
            s.BeginWave(count, w.interval, w.maxAlive, health, damage, w.enemyTypes);
        }

        pendingBoss = null;
        if (w.boss != null)
        {
            if (w.bossAtDefeated <= 0f) SpawnBoss(w.boss, health, damage);
            else
            {
                pendingBoss = w.boss;
                pendingBossAt = w.bossAtDefeated;
                pendingHealth = health;
                pendingDamage = damage;
            }
        }

        CurrentState = State.Fighting;

        if (banner != null) banner.Show("Wave " + (waveIndex + 1) + " / " + waves.Length + (w.boss != null ? " · BOSS" : ""));
    }

    // True once enough of the wave's other enemies are defeated. Plain loop, no allocations.
    bool BossDue()
    {
        int total = 0, defeated = 0;
        foreach (EnemySpawner s in spawners)
        {
            if (s == null) continue;
            total += s.totalEnemies;
            defeated += s.totalEnemies - s.Remaining;
        }
        return total > 0 && defeated >= total * pendingBossAt;
    }

    // The boss appears at the first spawner. The wave cannot end while bossHealth is set.
    void SpawnBoss(GameObject prefab, float health, float damage)
    {
        EnemySpawner first = null;
        foreach (EnemySpawner s in spawners)
            if (s != null) { first = s; break; }
        if (first == null) return;

        // Out of the level's big cave; without one, at the first spawner.
        Entrance cave = Entrance.BigCave;
        Vector3 pos = first.transform.position;
        pos.y = prefab.transform.position.y;   // keep the height saved in the prefab
        pos = cave != null ? cave.StartPoint(pos.y) : EnemySpawner.ClearSpawn(pos, prefab);
        GameObject go = GameObjectPool.Get(prefab, pos, Quaternion.identity);

        if (go.TryGetComponent(out EnemyController ec)) ec.SetScaling(health, damage);
        if (cave != null) Emerger.For(go).Walk(cave, true);

        if (go.TryGetComponent(out Health h))
        {
            bossHealth = h;
            h.Died += OnBossDied;
        }
        else
        {
            Debug.LogError("Boss prefab '" + prefab.name + "' has no Health component, so it can never be defeated.", prefab);
        }
    }

    void OnBossDied(Health h)
    {
        h.Died -= OnBossDied;
        if (bossHealth == h) bossHealth = null;
    }

    void EndWave()
    {
        // Last wave defeated: let the spawners report "finished", so the level is won.
        if (waveIndex >= waves.Length - 1)
        {
            foreach (EnemySpawner s in spawners)
                if (s != null) s.KeepOpen = false;

            CurrentState = State.Done;
            return;
        }

        timer = waves[waveIndex].breakSeconds;
        CurrentState = State.Break;
    }

    bool AllSpawnersDone()
    {
        foreach (EnemySpawner s in spawners)
            if (s != null && !s.WaveDone) return false;
        return true;
    }

    // ---- Wave display (uGUI, built in code) -------------------------------------

    void BuildHud()
    {
        UIKit.EnsureEventSystem();
        RectTransform canvas = UIKit.NewCanvas("Wave HUD", transform, 85);   // under GameManager's canvas (100), so the end screen covers it
        hudRoot = canvas.gameObject;
        banner = WaveBanner.Create(canvas);   // full screen, not the safe area
        RectTransform safe = UIKit.NewSafeArea(canvas);

        hudText = UIKit.NewText(safe, "", 40, TextAnchor.UpperCenter, UIKit.TextRole.Label, false);
        RectTransform rt = hudText.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -HudTop);
        rt.sizeDelta = new Vector2(1200f, 60f);

        // Two buttons side by side, only shown during the break.
        RectTransform row = UIKit.NewHRow(safe, 70f);
        buttonsRoot = row.gameObject;
        rt = row;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -ButtonsTop);
        rt.sizeDelta = new Vector2(700f, 70f);

        Button skip = UIKit.NewButton(row, "SKIP BREAK", UIKit.Blue, -1f, 70f, 30);
        skip.onClick.AddListener(SkipBreak);

        // Two taps so a slip of the finger does not end the level.
        retreatButton = UIKit.NewButton(row, "RETREAT", UIKit.Red, -1f, 70f, 30);
        retreatButton.onClick.AddListener(OnRetreatTapped);
        buttonsRoot.SetActive(false);
    }

    void OnRetreatTapped()
    {
        if (Time.time < retreatConfirmUntil && GameManager.Instance != null) GameManager.Instance.Retreat();
        else retreatConfirmUntil = Time.time + 3f;
    }

    // Runs every frame, but only compares a few cached values; text is built only when one of them changes.
    void UpdateHud()
    {
        if (hudRoot == null) return;

        bool show = CurrentState != State.Done
                    && (GameManager.Instance == null || GameManager.Instance.Current == GameManager.State.Playing)   // else the end screen is up
                    && !(CurrentState == State.Waiting && BasePlacement.Instance != null && BasePlacement.Instance.IsPlacing);
        if (hudRoot.activeSelf != show) hudRoot.SetActive(show);
        if (!show) return;

        int wave = WaveNumber;
        int seconds = CurrentState == State.Break ? Mathf.CeilToInt(BreakTimeLeft) : 0;
        if (CurrentState != shownState || wave != shownWave || seconds != shownSeconds)
        {
            shownState = CurrentState;
            shownWave = wave;
            shownSeconds = seconds;
            // Only the break shows text here; the wave number is announced once by the banner.
            hudText.text = CurrentState == State.Break ? "Wave " + wave + " cleared. Next wave in " + seconds + " s" : "";
        }

        bool isBreak = IsBreak;
        if (buttonsRoot.activeSelf != isBreak) buttonsRoot.SetActive(isBreak);

        bool confirming = Time.time < retreatConfirmUntil;
        if (confirming != shownConfirm)
        {
            shownConfirm = confirming;
            UIKit.SetLabel(retreatButton, confirming ? "CONFIRM RETREAT" : "RETREAT");
        }
    }
}
