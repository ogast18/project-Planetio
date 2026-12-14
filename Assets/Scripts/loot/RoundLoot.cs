using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Loot collected during this round. It only becomes real (goes into the Inventory) when the round ends:
// a win keeps everything, a loss keeps half the materials and loses the blueprints.
// Statics survive a scene reload, so GameManager clears it at the start of every round.
public static class RoundLoot
{
    public static readonly Dictionary<LootMaterial, int> Materials = new Dictionary<LootMaterial, int>();
    public static readonly List<Blueprint> Blueprints = new List<Blueprint>();

    // For the HUD. Fires on every pickup.
    public static event Action Changed;

    static bool committed;
    static readonly StringBuilder sb = new StringBuilder();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Materials.Clear(); Blueprints.Clear(); Changed = null; committed = false; }

    public static void Clear()
    {
        Materials.Clear();
        Blueprints.Clear();
        committed = false;
        Changed?.Invoke();
    }

    public static void Add(LootMaterial m, int amount)
    {
        Materials.TryGetValue(m, out int n);
        Materials[m] = n + amount;
        Changed?.Invoke();
    }

    public static void Add(Blueprint b)
    {
        Blueprints.Add(b);
        Changed?.Invoke();
    }

    // Moves the round's loot into the Inventory and saves. Only the first call per round does anything.
    // keepAll = a win or a retreat. Otherwise (a loss) half the materials and no blueprints.
    public static void Commit(bool keepAll)
    {
        if (committed) return;
        committed = true;

        foreach (var kv in Materials)
        {
            int amount = keepAll ? kv.Value : kv.Value / 2;   // half, rounded down
            if (amount > 0) Inventory.Add(kv.Key, amount);
        }

        if (keepAll)
            foreach (Blueprint b in Blueprints)
            {
                // Owned already, or an earlier copy this round just unlocked it: a duplicate turns into materials.
                if (Inventory.Owns(b))
                {
                    if (b.duplicateReward != null)
                        foreach (MaterialAmount r in b.duplicateReward)
                            if (r.material != null) Inventory.Add(r.material, r.amount);
                }
                else Inventory.Unlock(b);
            }

        Inventory.Save();
    }

    // The end-screen line. Call it before Commit (Commit does not change the round's loot, but keep the order clear).
    public static string Summary(bool keepAll)
    {
        sb.Clear();
        sb.Append(keepAll ? "Loot: " : "Kept half the materials: ");
        bool any = false;
        foreach (var kv in Materials)
        {
            int amount = keepAll ? kv.Value : kv.Value / 2;
            if (amount <= 0) continue;
            if (any) sb.Append(", ");
            sb.Append(kv.Key.displayName).Append(' ').Append(amount);
            any = true;
        }
        if (!any) sb.Append("none");

        if (Blueprints.Count > 0)
        {
            if (keepAll)
            {
                sb.Append(" · Blueprints: ");
                for (int i = 0; i < Blueprints.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(Blueprints[i].DisplayName);
                }
            }
            else sb.Append(" · Blueprints lost: ").Append(Blueprints.Count);
        }
        return sb.ToString();
    }
}
