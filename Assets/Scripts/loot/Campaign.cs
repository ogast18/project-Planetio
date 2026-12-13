using System;
using System.Collections.Generic;

// Level order and the passive income of captured planets. No UI.
public static class Campaign
{
    const long TicksPerHour = TimeSpan.TicksPerHour;
    static readonly List<MaterialAmount> claimTemp = new List<MaterialAmount>();

    // The first level is always open; the others open when the one before is won.
    public static bool IsUnlocked(PlanetDef planet, int levelIndex) =>
        levelIndex == 0 || Inventory.IsCompleted(planet.levels[levelIndex - 1]);

    // Whole hours since the last claim, not capped. shortcut: trusts the device clock (a player can move it forward), fine for the demo.
    static int ElapsedHours(PlanetDef p)
    {
        long ticks = DateTime.UtcNow.Ticks - Inventory.LastClaimTicks(p);
        return ticks < 0 ? 0 : (int)Math.Min(int.MaxValue, ticks / TicksPerHour);
    }

    // Fills "into" with what a claim would give now. Returns the hours paid (0 = nothing yet, or not captured).
    public static int PendingIncome(PlanetDef p, List<MaterialAmount> into)
    {
        into.Clear();
        if (!Inventory.IsCaptured(p)) return 0;
        int hours = Math.Min(ElapsedHours(p), (int)p.incomeCapHours);
        if (hours < 1 || p.incomePerHour == null) return 0;
        foreach (MaterialAmount m in p.incomePerHour)
            if (m.material != null) into.Add(new MaterialAmount { material = m.material, amount = m.amount * hours });
        return hours;
    }

    // Pays the pending hours. The leftover partial hour is kept so no time is lost; hours above the cap are lost.
    public static void Claim(PlanetDef p)
    {
        int whole = ElapsedHours(p);
        int hours = PendingIncome(p, claimTemp);
        if (hours < 1) return;
        foreach (MaterialAmount m in claimTemp) Inventory.Add(m.material, m.amount);
        Inventory.SetLastClaim(p, whole > hours ? DateTime.UtcNow.Ticks : Inventory.LastClaimTicks(p) + hours * TicksPerHour);
        Inventory.Save();
    }
}
