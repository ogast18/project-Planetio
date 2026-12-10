using System.Collections.Generic;
using UnityEngine;

// A patch of mud on the ground: wheeled and tracked hulls and walking enemies move slower inside it
// (flying hulls hover over it). Designers drop "Mud" prefabs (flat discs) into the scene by hand; overlapping
// several discs makes an irregular lake. The circle is the object's position (X/Z) and half its width, so a
// Unity Cylinder scaled (d, 0.01, d) matches what you see. This only defines the area: how much it slows
// comes from the stats (Mud Speed Multiplier in HullStats and EnemyStats). Overlapping zones do not stack.
public class MudZone : MonoBehaviour
{
    // All zones in the scene right now.
    public static readonly List<MudZone> All = new List<MudZone>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); }

    float radiusSq;

    void Awake()
    {
        // Mud must not block bullets, physics or the NavGrid (which treats every fixed collider as a wall),
        // so the primitive's collider is switched off (unlike Destroy, that takes effect at once, before the grid is built).
        foreach (Collider c in GetComponentsInChildren<Collider>(true)) c.enabled = false;
    }

    void OnEnable()
    {
        All.Add(this);
        float r = 0.5f * transform.lossyScale.x;
        radiusSq = r * r;   // shortcut: measured once, so mud that is moved or scaled at runtime is not followed
    }

    void OnDisable() { All.Remove(this); }

    // True if the position (X/Z only) is inside any mud zone.
    public static bool IsMud(Vector3 pos)
    {
        for (int i = 0; i < All.Count; i++)
        {
            Vector3 c = All[i].transform.position;
            float dx = pos.x - c.x, dz = pos.z - c.z;
            if (dx * dx + dz * dz <= All[i].radiusSq) return true;
        }
        return false;
    }
}
