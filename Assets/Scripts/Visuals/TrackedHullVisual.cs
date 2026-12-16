using UnityEngine;

/// <summary>
/// Tracked (tank) hull: each track scrolls at its own speed, so turning on the spot makes the tracks run in
/// opposite directions, and the wheels and gears on each side spin with their track.
/// </summary>
public class TrackedHullVisual : HullVisual
{
    [Header("Tracks (scrolling texture)")]
    [SerializeField] Renderer leftTrack;
    [SerializeField] Renderer rightTrack;
    [SerializeField] float trackHalfWidth = 1.3f;   // centre of hull to the middle of one track (TankHull = 1.3)
    [Tooltip("How many times the track texture repeats per metre of track. The tank model repeats it every 0.2 m = 5")]
    [SerializeField] float scrollPerMetre = 5f;
    [SerializeField] Vector2 scrollDirection = Vector2.up;
    [Tooltip("Tick this if the tracks move the wrong way")]
    [SerializeField] bool invertScroll;
    [SerializeField] string textureProperty = "_BaseMap";   // URP Lit; use _MainTex for Built-in
    [Tooltip("Width of the mark each track leaves on the ground, in the model's own metres")]
    [SerializeField] float trackMarkWidth = 1.2f;
    [Tooltip("Length of one tread pattern repeat on the ground, in the model's own metres")]
    [SerializeField] float trackMarkTile = 0.8f;

    [Header("Wheels and gears (spin with their own track)")]
    [SerializeField] Transform[] leftWheels;
    [SerializeField] Transform[] rightWheels;
    [SerializeField] float wheelRadius = 0.38f;
    [Tooltip("Tick this if the wheels spin the wrong way")]
    [SerializeField] bool invertSpin;

    [Header("Debug")]
    [Tooltip("Ignores the driving and animates the tracks and wheels as if the tank drove at the speed and turn rate below. Use it in Play Mode to check that they animate at all")]
    [SerializeField] bool useTestMotion;
    [SerializeField] float testSpeed = 3f;                              // metres per second, forward
    [SerializeField, Range(-180f, 180f)] float testTurnDegPerSec = 0f;  // positive = turning right

    Material leftMat, rightMat;
    float leftOffset, rightOffset;
    float leftSpin, rightSpin;

    Quaternion[] leftStart, rightStart;
    Vector3[] leftAxis, rightAxis;

    // Anything left empty is found by name: Track_L / Track_R and Wheel_L0, Wheel_L1 ... / Wheel_R0 ...
    protected override void Awake()
    {
        base.Awake();

        if (!leftTrack) leftTrack = FindChildContaining("Track_L")?.GetComponent<Renderer>();
        if (!rightTrack) rightTrack = FindChildContaining("Track_R")?.GetComponent<Renderer>();
        if (leftWheels == null || leftWheels.Length == 0) leftWheels = FindChildrenStartingWith("Wheel_L");
        if (rightWheels == null || rightWheels.Length == 0) rightWheels = FindChildrenStartingWith("Wheel_R");

        if (leftTrack) leftMat = leftTrack.material;     // instances, so the two tracks don't share offsets
        if (rightTrack) rightMat = rightTrack.material;
    }

    public override void Initialize(Transform vehicleRoot)
    {
        base.Initialize(vehicleRoot);
        Record(leftWheels, out leftStart, out leftAxis);
        Record(rightWheels, out rightStart, out rightAxis);

        int tracks = (leftTrack ? 1 : 0) + (rightTrack ? 1 : 0);
        string report = $"TrackedHullVisual: found {tracks}/2 tracks and {leftWheels.Length}+{rightWheels.Length} wheels (the TankHull model has 6+6).";
        if (tracks < 2 || leftWheels.Length == 0 || rightWheels.Length == 0) Debug.LogWarning(report, this);
        else Debug.Log(report, this);

        // Marks start at the rear end of each track and are drawn along the ground as the tank drives away.
        var points = new[] { TrackPoint(leftTrack, -1f), TrackPoint(rightTrack, 1f) };
        GroundMarks.AddTrails(this, Root, points, trackMarkWidth * Scale, "TrackMark", trackMarkTile * Scale);
    }

    // Track centre x and rear z (smallest z, forward is +z) in vehicle space, world metres.
    // Falls back to the configured half width and z = 0 when the track or its mesh is missing.
    Vector3 TrackPoint(Renderer track, float side)
    {
        if (!track) return new Vector3(side * trackHalfWidth * Scale, 0f, 0f);
        Vector3 scale = Root.lossyScale;
        float x = Root.InverseTransformPoint(track.bounds.center).x * scale.x;
        Mesh mesh = track is SkinnedMeshRenderer skinned ? skinned.sharedMesh : track.GetComponent<MeshFilter>()?.sharedMesh;
        float z = 0f;
        if (mesh)
        {
            z = float.MaxValue;
            Vector3 c = mesh.bounds.center, e = mesh.bounds.extents;
            for (int i = 0; i < 8; i++)
            {
                var corner = c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
                z = Mathf.Min(z, Root.InverseTransformPoint(track.transform.TransformPoint(corner)).z * scale.z);
            }
        }
        return new Vector3(x, 0f, z);
    }

    // Rest pose of each wheel, and the vehicle's right direction (the axle) in the wheel's parent space,
    // so the wheels spin the right way whatever way the model was imported.
    void Record(Transform[] wheels, out Quaternion[] start, out Vector3[] axis)
    {
        int n = wheels != null ? wheels.Length : 0;
        start = new Quaternion[n];
        axis = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            if (!wheels[i]) continue;
            start[i] = wheels[i].localRotation;
            Vector3 a = wheels[i].parent ? wheels[i].parent.InverseTransformDirection(Root.right) : Root.right;
            axis[i] = a.normalized;
        }
    }

    protected override void Tick(float dt)
    {
        float forwardSpeed = useTestMotion ? testSpeed : ForwardSpeed;
        float yawRate = useTestMotion ? testTurnDegPerSec * Mathf.Deg2Rad : YawRate;

        float turn = yawRate * trackHalfWidth * Scale;   // right turn: left track faster
        float left = forwardSpeed + turn;
        float right = forwardSpeed - turn;

        // Texture scrolling. Tile length is defined in the model's own size, so undo the model scale.
        float sign = invertScroll ? 1f : -1f;   // the tank model's texture runs the other way, so "normal" is negative
        leftOffset = Mathf.Repeat(leftOffset + sign * left / Scale * scrollPerMetre * dt, 1f);
        rightOffset = Mathf.Repeat(rightOffset + sign * right / Scale * scrollPerMetre * dt, 1f);

        if (leftMat) leftMat.SetTextureOffset(textureProperty, scrollDirection * leftOffset);
        if (rightMat) rightMat.SetTextureOffset(textureProperty, scrollDirection * rightOffset);

        // Wheels
        float spinSign = invertSpin ? -1f : 1f;
        leftSpin = Mathf.Repeat(leftSpin + spinSign * left / (wheelRadius * Scale) * Mathf.Rad2Deg * dt, 360f);
        rightSpin = Mathf.Repeat(rightSpin + spinSign * right / (wheelRadius * Scale) * Mathf.Rad2Deg * dt, 360f);
        Spin(leftWheels, leftStart, leftAxis, leftSpin);
        Spin(rightWheels, rightStart, rightAxis, rightSpin);
    }

    static void Spin(Transform[] wheels, Quaternion[] start, Vector3[] axis, float angle)
    {
        if (wheels == null || start == null) return;
        for (int i = 0; i < wheels.Length && i < start.Length; i++)
            if (wheels[i]) wheels[i].localRotation = Quaternion.AngleAxis(angle, axis[i]) * start[i];
    }

    void OnDestroy()
    {
        if (leftMat) Destroy(leftMat);
        if (rightMat) Destroy(rightMat);
    }
}
