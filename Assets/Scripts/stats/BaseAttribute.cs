using System;
using UnityEngine;

// One upgrade for the base (armored walls, advanced repair system...).
// It has 3 tiers like the base itself. Each tier has its own numbers and its own visual
// (a prefab that appears on the base). The tier is the attribute's level in the save (0 = locked).
// Add the asset to the "Attributes" list on the PlayerBase to install it.
// Every effect is optional: 0 (or 1 for the multipliers) means "no effect".
[CreateAssetMenu(fileName = "NewBaseAttribute", menuName = "Planetio/Base Attribute")]
public class BaseAttribute : ScriptableObject
{
    public const int MaxTier = 3;

    // Recognised by BaseAnimator. Set in the asset, so renaming a prefab breaks nothing.
    public enum IdleGlow { None, Reactor, Beacon }

    [Serializable]
    public class Tier
    {
        [Tooltip("Appears on the base while this tier is installed, e.g. spiked walls or a crane room. Best without colliders for now")]
        public GameObject visualPrefab;

        [Header("Effects")]
        [Tooltip("Added to the base's armor percent (armored walls)")]
        public float armorBonus = 0f;
        [Min(0.1f), Tooltip("Multiplies the base's max health")]
        public float maxHealthMultiplier = 1f;
        [Tooltip("Added to the base's health restored per second during breaks (percent of max health)")]
        public float breakRegenBonus = 0f;
        [Tooltip("Added to the vehicle's repair per second during breaks (percent of its max health) (advanced repair system)")]
        public float vehicleRepairBonus = 0f;
        [Tooltip("Added to how close the vehicle must be to be repaired")]
        public float repairRangeBonus = 0f;
        [Min(0f), Tooltip("Multiplies every enemy drop chance (materials and blueprints) while installed")]
        public float lootChanceMultiplier = 1f;
    }

    [TextArea] public string description;
    [Tooltip("Hangar icon. Baked by Planetio/Bake Hangar Icons")]
    public Sprite icon;
    [Tooltip("Optional: the model the icon is baked from, for a visual spread around the base (e.g. spiked plates). Empty = tier 1's visual")]
    public GameObject iconModel;

    [Tooltip("It has its own place on the hull (spiked walls, repair crane), so its roof slot only gets a lid")]
    public bool ownSpot;
    [Tooltip("How its glowing parts move: Reactor breathes (brighter while the base heals itself), Beacon blinks")]
    public IdleGlow idleGlow;

    [Tooltip("Tier 1, 2 and 3")]
    public Tier[] tiers = { new Tier(), new Tier(), new Tier() };

    public Tier At(int tier)
    {
        if (tiers == null || tiers.Length == 0) return null;
        return tiers[Mathf.Clamp(tier - 1, 0, tiers.Length - 1)];
    }
}
