using UnityEngine;

// A blueprint unlocks ONE thing: tier 1 = the hull / turret / base itself, tier 2 and 3 = that upgrade.
[CreateAssetMenu(fileName = "NewBlueprint", menuName = "Planetio/Blueprint")]
public class Blueprint : ScriptableObject
{
    [Tooltip("Key in the save file. Filled from the asset name; do not change it after release or saved progress is lost")]
    public string id;
    [Tooltip("A HullStats, TurretStats, BaseStats or BaseAttribute asset (an attribute has 3 tiers like the base: one blueprint per tier)")]
    public ScriptableObject item;
    [Range(1, 3)] public int tier = 1;
    [Tooltip("What a duplicate (already owned) blueprint turns into")]
    public MaterialAmount[] duplicateReward;
    [Tooltip("Materials needed (together with owning this blueprint) to build the item (tier 1) or upgrade it to this tier")]
    public MaterialAmount[] craftCost;

    // "Laser T2"
    public string DisplayName => (item != null ? item.name : name) + " T" + tier;

    void OnValidate()
    {
        if (string.IsNullOrEmpty(id)) id = name;
        if (item != null && !(item is HullStats || item is TurretStats || item is BaseStats || item is BaseAttribute))
            Debug.LogWarning("Blueprint item must be a HullStats, TurretStats, BaseStats or BaseAttribute asset.", this);
    }
}
