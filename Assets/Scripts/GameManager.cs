using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// The game loop: shows how many enemies are left, decides when the level is won or lost,
// and offers a CONTINUE button on the end screen (back to the menu scene, or a restart if there is no menu).
//   Lost: the base is destroyed (or the vehicle, if Vehicle Death Loses is on).
//   Clear: every enemy has been spawned and defeated (needs Total Enemies above 0 on the spawner). The level is
//          not over yet: the player may keep driving (loot waits for them) until the vehicle is back at the base.
//   Won:  the vehicle is back at the base after the area is clear.
// Put this on an empty object called "GameManager". It builds its own UI.
public class GameManager : MonoBehaviour
{
    public enum State { Playing, Won, Lost, Retreated }

    public static GameManager Instance { get; private set; }

    // True from the moment every enemy is defeated until the round ends. Loot pickups stop expiring while it is true.
    public static bool AreaClear { get; private set; }

    // True once the wait after the area is cleared is over and driving back to the base ends the level.
    public static bool ReturnOpen { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { AreaClear = false; ReturnOpen = false; Instance = null; }

    [Header("Rules (tune these)")]
    public bool vehicleDeathLoses = true;
    public float endScreenDelay = 1f;      // seconds you can still see the last hit before the end screen
    [Min(0f), Tooltip("To finish a cleared level the vehicle must be this close to the base, or inside the base's repair range if that is bigger")]
    public float minReturnRadius = 4f;
    [Min(0f), Tooltip("Seconds after the area is cleared before returning to the base ends the level (time to pick up loot)")]
    public float returnDelay = 3f;

    [Header("Texts")]
    public string clearText = "AREA CLEAR - return to base to finish";
    public string returnWaitText = "AREA CLEAR - return to base in {0} s";
    public string winTitle = "VICTORY";
    public string winText = "All enemies defeated";
    public string loseTitle = "DEFEAT";
    public string loseBaseText = "The base was destroyed";
    public string loseVehicleText = "Your tank was destroyed";
    public string retreatTitle = "RETREAT";
    public string retreatText = "You left with all your loot. The level starts again from wave 1.";

    public State Current { get; private set; } = State.Playing;

    Health vehicleHealth;
    bool hadBase, hadVehicle;
    bool departing;         // the base is taking off; nothing else may end the round meanwhile

    TextMeshProUGUI hudText;
    GameObject endScreen;
    RectTransform uiRoot;
    PlanetDef captured;     // set when this win takes a planet for the first time: it gets its own end screen
    TextMeshProUGUI endTitle, endSubtitle, endLoot;
    string endLootText;
    int lastRemaining = -2;
    float clearAt;          // when the area was cleared
    int shownWait = -1;     // the countdown second on screen, so the text is rebuilt once a second only

    void Awake() { Instance = this; }

    void Start()
    {
        Time.timeScale = 1f;
        AreaClear = false;
        ReturnOpen = false;

        hadBase = PlayerBase.Instance != null;

        // Include inactive: BasePlacement hides the vehicle during the placement phase, and it may start before us.
        var vehicle = FindFirstObjectByType<VehicleController>(FindObjectsInactive.Include);
        vehicleHealth = vehicle != null ? vehicle.GetComponent<Health>() : null;
        hadVehicle = vehicleHealth != null;

        Audio.PlayMusic(SoundBank.Instance.musicBattle);

        BuildUI();

        // A new round starts with empty loot (statics survive a scene reload).
        RoundLoot.Clear();
        new GameObject("LootHud").AddComponent<LootHud>();
        new GameObject("BaseAlertHud").AddComponent<BaseAlertHud>();
        new GameObject("PauseMenu").AddComponent<PauseMenu>();
    }

    void Update()
    {
        if (Current != State.Playing || departing) return;

        // Lost?
        if (hadBase && (PlayerBase.Instance == null || !PlayerBase.Instance.Health.IsAlive))
        {
            End(State.Lost, loseTitle, loseBaseText);
            return;
        }
        if (vehicleDeathLoses && hadVehicle && (vehicleHealth == null || !vehicleHealth.IsAlive))
        {
            End(State.Lost, loseTitle, loseVehicleText);
            return;
        }

        // Area clear: the round ends only when the vehicle is back at the base.
        if (AreaClear)
        {
            int wait = Mathf.CeilToInt(returnDelay - (Time.time - clearAt));
            if (wait > 0)
            {
                if (wait != shownWait) { shownWait = wait; hudText.text = string.Format(returnWaitText, wait); }
                return;
            }
            if (!ReturnOpen) { ReturnOpen = true; hudText.text = clearText; }
            if (ReturnedToBase()) StartCoroutine(Leave(State.Won, winTitle, winText));
            return;
        }

        // Count what is left, and check for victory.
        int remaining = 0;
        bool anyFinite = false, anyEndless = false, allFinished = true;

        foreach (EnemySpawner s in EnemySpawner.All)
        {
            if (s.totalEnemies <= 0) { anyEndless = true; continue; }
            anyFinite = true;
            remaining += s.Remaining;
            if (!s.IsFinished) allFinished = false;
        }

        // Before the first wave starts the spawners are not set up yet: show the first wave's real size.
        WaveManager wm = WaveManager.Instance;
        if (wm != null && wm.CurrentState == WaveManager.State.Waiting && wm.WaveNumber <= 1) remaining = wm.FirstWaveTotal;

        // Only rewrite the HUD text when the number changes.
        // Hidden while the player is still choosing where the base lands (it would overlap the placement hint).
        bool placing = BasePlacement.Instance != null && BasePlacement.Instance.IsPlacing;
        int shown = (anyFinite && !anyEndless && !placing) ? remaining : -1;
        if (shown != lastRemaining)
        {
            lastRemaining = shown;
            hudText.text = shown >= 0 ? "Enemies left: " + shown : "";
        }

        if (anyFinite && !anyEndless && allFinished)
        {
            AreaClear = true;
            clearAt = Time.time;
            shownWait = -1;
        }
    }

    // Without a base or a vehicle there is nothing to wait for, so the level ends at once.
    bool ReturnedToBase()
    {
        if (!hadBase || !hadVehicle || vehicleHealth == null || PlayerBase.Instance == null) return true;   // also a destroyed vehicle (Vehicle Death Loses off)

        Vector3 d = vehicleHealth.transform.position - PlayerBase.Instance.transform.position;
        d.y = 0f;
        float r = ReturnRadius;
        return d.sqrMagnitude <= r * r;
    }

    // How close to the base the vehicle must be to finish a cleared level (RepairZoneDisplay draws it).
    public float ReturnRadius => PlayerBase.Instance != null ? Mathf.Max(PlayerBase.Instance.Current.repairRange, minReturnRadius) : minReturnRadius;

    // Leave the level between waves: all loot is kept, but the level is not completed.
    public void Retreat()
    {
        if (Current != State.Playing || departing) return;
        ReturnOpen = true;   // shows the striped return zone while the vehicle drives home
        StartCoroutine(Leave(State.Retreated, retreatTitle, retreatText));
    }

    // The vehicle drives into the base and it takes off (a cinematic), then the end screen comes.
    // Without a landed base or a living vehicle there is nothing to show, so the round ends at once.
    IEnumerator Leave(State result, string title, string subtitle)
    {
        departing = true;
        BasePlacement bp = BasePlacement.Instance;
        if (bp != null && bp.CanDepart && hadVehicle && vehicleHealth != null && vehicleHealth.IsAlive)
            yield return bp.Depart();
        Cinematic.Show(false);
        if (Current == State.Playing) End(result, title, subtitle);   // not when the pause menu abandoned the round meanwhile
    }

    // Leave from the pause box, straight to the menu. Between waves it is a normal retreat (all loot kept). During a wave it
    // counts as a loss (half the materials, no blueprints), so quitting just before dying pays no better than dying.
    public void Abandon()
    {
        if (Current != State.Playing) return;
        bool keepAll = AbandonKeepsAll;
        Current = keepAll ? State.Retreated : State.Lost;
        RoundLoot.Commit(keepAll);
        Continue();
    }

    public static bool AbandonKeepsAll => WaveManager.Instance != null && WaveManager.Instance.IsBreak;

    void End(State result, string title, string subtitle)
    {
        Current = result;
        SoundBank bank = SoundBank.Instance;
        Audio.PlayUI(result == State.Won ? bank.victory : result == State.Lost ? bank.defeat : bank.uiClick);
        // The loot becomes real now, once: a win or a retreat keeps it all, a loss keeps half the materials and no blueprints.
        bool won = result == State.Won;
        bool keepAll = won || result == State.Retreated;
        endLootText = RoundLoot.Summary(keepAll);
        // Level progress goes in before Commit, because Commit saves.
        LevelDef level = GameSession.Level;
        if (won && level != null)
        {
            Inventory.Complete(level);
            PlanetDef planet = GameSession.Planet;
            if (planet != null && planet.levels.Length > 0 && planet.levels[planet.levels.Length - 1] == level)
            {
                if (!Inventory.IsCaptured(planet)) captured = planet;
                Inventory.Capture(planet);
            }
        }
        RoundLoot.Commit(keepAll);
        StartCoroutine(ShowEndScreen(title, subtitle));
    }

    IEnumerator ShowEndScreen(string title, string subtitle)
    {
        // Let the game run for a moment so you can see what happened.
        yield return new WaitForSecondsRealtime(endScreenDelay);
        Time.timeScale = 0f;     // freeze the game behind the screen

        if (captured != null)
        {
            hudText.text = "";
            CaptureScreen.Show(uiRoot, captured, endLootText, Continue);
            yield break;
        }

        endTitle.text = title;
        endSubtitle.text = subtitle;
        endLoot.text = endLootText;
        endTitle.color = Current == State.Won ? UIKit.Blue : Current == State.Retreated ? UIKit.Amber : UIKit.Red;
        endScreen.SetActive(true);
    }

    public void Restart()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void Continue()
    {
        Audio.PlayUI(SoundBank.Instance.uiClick);
        string menu = LootSettings.Instance.menuScene;
        if (!string.IsNullOrEmpty(menu) && Application.CanStreamedLevelBeLoaded(menu))
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(menu);
        }
        else Restart();
    }

    void OnDestroy()
    {
        // Never leave the game frozen behind us.
        Time.timeScale = 1f;
        AreaClear = false;
        ReturnOpen = false;
        if (Instance == this) Instance = null;
    }

    // ---- UI (built in code, nothing to set up) --------------------------------------

    void BuildUI()
    {
        var canvasGo = new GameObject("GameUI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        uiRoot = (RectTransform)canvasGo.transform;

        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;                   // above the sticks, so the end screen blocks them

        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // Enemies-left counter at the top centre, inside the safe area (notches).
        hudText = UIKit.NewText(UIKit.NewSafeArea(canvasGo.transform), "", 44, TextAnchor.UpperCenter, UIKit.TextRole.Label, false);
        var hudRt = hudText.rectTransform;
        hudRt.anchorMin = hudRt.anchorMax = hudRt.pivot = new Vector2(0.5f, 1f);
        hudRt.anchoredPosition = new Vector2(0f, -28f);
        hudRt.sizeDelta = new Vector2(800f, 70f);

        // End screen: a dim full-screen panel (it also catches touches so the sticks can't be used behind it).
        RectTransform panelRt = UIKit.NewPanel(canvasGo.transform, "EndScreen", UIKit.Dim, true);
        endScreen = panelRt.gameObject;

        // The dim panel stays full-screen; the glass box with the texts and button goes inside the safe area.
        RectTransform endSafe = UIKit.NewSafeArea(endScreen.transform);
        RectTransform endBox = UIKit.NewGlassPanel(endSafe, "Box", true);
        SetCentered(endBox, Vector2.zero, new Vector2(1700f, 720f));
        endBox.gameObject.AddComponent<UIAnim>();

        endTitle = UIKit.NewText(endBox, "", 120, TextAnchor.MiddleCenter, UIKit.TextRole.Title, false);
        SetCentered(endTitle.rectTransform, new Vector2(0f, 140f), new Vector2(1400f, 170f));

        endSubtitle = UIKit.NewText(endBox, "", 52, TextAnchor.MiddleCenter, UIKit.TextRole.Body, false);
        endSubtitle.color = UIKit.TextSoft;
        SetCentered(endSubtitle.rectTransform, new Vector2(0f, 20f), new Vector2(1400f, 90f));

        endLoot = UIKit.NewText(endBox, "", 40, TextAnchor.MiddleCenter, UIKit.TextRole.Value, false);
        endLoot.color = UIKit.TextSoft;
        SetCentered(endLoot.rectTransform, new Vector2(0f, -45f), new Vector2(1600f, 70f));

        // Continue button.
        Button button = UIKit.NewButton(endBox, "CONTINUE", UIKit.Blue, 420f, 120f, 56);
        SetCentered((RectTransform)button.transform, new Vector2(0f, -140f), new Vector2(420f, 120f));
        button.onClick.AddListener(Continue);

        endScreen.SetActive(false);
    }

    static void SetCentered(RectTransform rt, Vector2 position, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = position;
        rt.sizeDelta = size;
    }
}
