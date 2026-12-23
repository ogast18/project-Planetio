using System.Collections.Generic;
using UnityEngine;

// Makes an object blink green while it is being healed. Whoever heals calls HealGlow.For(go).Pulse() every frame
// it heals; ~0.25 s after the last pulse the glow ends and the normal colours come back.
// shortcut: property blocks take these renderers out of SRP batching while they glow, fine for the base and one vehicle.
// Renderers are cached on the first pulse; call Recache when parts are replaced.
public class HealGlow : MonoBehaviour
{
    const float Hold = 0.25f;       // seconds the glow lasts after the last pulse
    const float MaxMix = 0.6f;
    const float BlinkSpeed = 8f;
    static readonly Color Green = new Color(0.3f, 1f, 0.45f, 1f);
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    struct Slot { public Renderer renderer; public int index; public Color color; }

    readonly List<Slot> slots = new List<Slot>();
    MaterialPropertyBlock block;
    float lastPulse = float.NegativeInfinity;
    bool cached;

    public static HealGlow For(GameObject go)
    {
        var g = go.GetComponent<HealGlow>();
        return g != null ? g : go.AddComponent<HealGlow>();
    }

    void Awake() { enabled = false; }   // idle until pulsed: no per-frame work

    public void Pulse()
    {
        lastPulse = Time.time;
        if (!cached) Cache();
        enabled = true;
    }

    // Parts were added or removed: look for the renderers again on the next pulse.
    public void Recache()
    {
        Clear();
        slots.Clear();
        cached = false;
    }

    void Cache()
    {
        cached = true;
        block = new MaterialPropertyBlock();
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] != null && mats[i].HasProperty(BaseColorId))
                    slots.Add(new Slot { renderer = r, index = i, color = mats[i].GetColor(BaseColorId) });
        }
    }

    void LateUpdate()
    {
        if (Time.time - lastPulse > Hold)
        {
            Clear();
            enabled = false;
            return;
        }
        float mix = MaxMix * (0.5f + 0.5f * Mathf.Sin(Time.time * BlinkSpeed));
        for (int i = 0; i < slots.Count; i++)
        {
            Slot s = slots[i];
            if (s.renderer == null) continue;
            s.renderer.GetPropertyBlock(block, s.index);   // keeps the emission BaseAnimator may have set
            block.SetColor(BaseColorId, Color.Lerp(s.color, Green, mix));
            s.renderer.SetPropertyBlock(block, s.index);
        }
    }

    void OnDisable() { Clear(); }

    // Back to the material colours.
    void Clear()
    {
        for (int i = 0; i < slots.Count; i++)
            if (slots[i].renderer != null) slots[i].renderer.SetPropertyBlock(null, slots[i].index);
    }
}
