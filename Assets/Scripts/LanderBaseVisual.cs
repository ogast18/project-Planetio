using UnityEngine;

// Moves the lander base's door and four legs. The pieces are found by name, so an old base model
// without them simply does nothing. No Update: BasePlacement drives it during the landing.
public class LanderBaseVisual : MonoBehaviour
{
    [Tooltip("How far the legs fold up in flight, in degrees around the local X axis")]
    [SerializeField] float legFoldAngle = 100f;
    [Tooltip("How far the door swings down to become a ramp, in degrees around the local X axis")]
    [SerializeField] float doorOpenAngle = -103f;

    static readonly string[] LegNames = { "Base_Leg_FL", "Base_Leg_FR", "Base_Leg_BL", "Base_Leg_BR" };

    Transform door;
    Quaternion doorRest;
    readonly Transform[] legs = new Transform[4];
    readonly Quaternion[] legRest = new Quaternion[4];
    bool found;

    // Lazy, not Awake: this component is added to a base that is still inactive, and the rest pose must be read before the first move.
    void Find()
    {
        if (found) return;
        found = true;

        door = FindDeep(transform, "Base_Door");
        if (door != null) doorRest = door.localRotation;
        for (int i = 0; i < legs.Length; i++)
        {
            legs[i] = FindDeep(transform, LegNames[i]);
            if (legs[i] != null) legRest[i] = legs[i].localRotation;
        }
    }

    // 0 = folded (flight), 1 = deployed (feet on the ground).
    public void SetLegs(float deployed01)
    {
        Find();
        Quaternion fold = Quaternion.AngleAxis(legFoldAngle, Vector3.right);
        for (int i = 0; i < legs.Length; i++)
            if (legs[i] != null) legs[i].localRotation = Quaternion.Slerp(legRest[i] * fold, legRest[i], deployed01);
    }

    // 0 = closed, 1 = open as a ramp.
    public void SetDoor(float open01)
    {
        Find();
        if (door != null)
            door.localRotation = Quaternion.Slerp(doorRest, doorRest * Quaternion.AngleAxis(doorOpenAngle, Vector3.right), open01);
    }

    static Transform FindDeep(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }
}
