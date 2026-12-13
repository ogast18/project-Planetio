using UnityEngine;

// What the menu chose for the level that is about to load. A level opened directly in the editor has no session:
// Level stays null (difficulty x1) and the loadout is the saved selected one.
public static class GameSession
{
    public static PlanetDef Planet;
    public static LevelDef Level;
    public static int LoadoutIndex;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Planet = null; Level = null; LoadoutIndex = 0; }

    // The loadout the vehicle, turret and base must use in this round.
    public static Inventory.LoadoutData Loadout => Inventory.Loadout(Level != null ? LoadoutIndex : Inventory.SelectedLoadout);
}
