using System;
using UnityEngine;

// One kind of material (Scrap, Alloy...). The rarity only decides the color in the HUD and on the ground.
[CreateAssetMenu(fileName = "NewMaterial", menuName = "Planetio/Loot Material")]
public class LootMaterial : ScriptableObject
{
    public enum Rarity { Common, Rare, Epic }

    [Tooltip("Key in the save file. Filled from the asset name; do not change it after release or saved progress is lost")]
    public string id;
    public string displayName;
    public Rarity rarity;
    public Color color = Color.white;
    [Tooltip("Rendered icon shown in the UI (Storage, craft popup, loot HUD)")]
    public Sprite icon;

    void OnValidate()
    {
        if (string.IsNullOrEmpty(id)) id = name;
    }
}

// An amount of one material (what a duplicate blueprint turns into, later also upgrade costs).
[Serializable]
public struct MaterialAmount
{
    public LootMaterial material;
    [Min(1)] public int amount;
}
