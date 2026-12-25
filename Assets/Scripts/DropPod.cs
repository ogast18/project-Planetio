using System.Collections.Generic;
using UnityEngine;

// Delivers one of the boss's summons: a shadow grows on the ground, the pod falls onto it, its four petals open and
// the enemy steps out. Only visual (no collider); the pods are pooled and made at level start.
public class DropPod : MonoBehaviour
{
    public const float Radius = 1.2f;              // room a pod needs when picking its landing spot
    const float Warning = 1.2f;                    // shadow grows this long
    const float FallTime = 0.6f;                   // the last part of the warning
    const float FallHeight = 30f;
    const float OpenAt = 1.5f, OpenTime = 0.35f;   // seconds after launch
    const float StepAt = 1.7f;
    const float SinkAt = 5f, SinkTime = 1.2f;
    const float FloorHeight = 0.39f;
    const float OpenDegrees = 106f;
    const float StepDistance = 1.7f;

    static readonly int ColorId = Shader.PropertyToID("_BaseColor");
    static readonly Stack<DropPod> free = new Stack<DropPod>();
    static GameObject model;
    static Mesh quad;
    static MaterialPropertyBlock block;
    static Color dust;
    static Transform root;

    Transform pod, shadow;
    Renderer shadowRenderer;
    readonly Transform[] petals = new Transform[4];
    readonly Quaternion[] closed = new Quaternion[4];
    readonly Vector3[] hinge = new Vector3[4];     // axis each one turns about, in the pod's space
    ParticleSystem trail;
    Emerger passenger;
    int life;
    Vector3 stepTo;
    float time;
    bool landed, stepped;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { free.Clear(); model = null; root = null; quad = null; block = null; }

    // True in a level with entrances: summons then come by pod.
    public static bool Ready => model != null && root != null;

    // Called by Landscape while the level loads.
    public static void Prepare(GameObject podModel, Color groundColor, int count)
    {
        free.Clear();
        model = podModel;
        dust = groundColor;
        dust.a = 0.6f;
        if (model == null) return;
        root = new GameObject("Drop Pods").transform;
        for (int i = 0; i < count; i++) free.Push(Make());
        Vfx.Prewarm(Vfx.Kind.DustRing, count);
        Vfx.Prewarm(Vfx.Kind.Dust, count + 4);
    }

    // enemy: just taken from the pool, standing on the landing spot.
    public static void Launch(GameObject enemy, Vector3 summoner)
    {
        DropPod p = free.Count > 0 ? free.Pop() : Make();
        p.Begin(Emerger.For(enemy), summoner);
    }

    static DropPod Make()
    {
        var go = new GameObject("DropPod");
        go.transform.SetParent(root, false);
        var p = go.AddComponent<DropPod>();
        p.Build();
        go.SetActive(false);
        return p;
    }

    void Build()
    {
        pod = Instantiate(model, transform).transform;
        foreach (Transform t in pod.GetComponentsInChildren<Transform>())
        {
            int i = t.name.EndsWith("Petal_F") ? 0 : t.name.EndsWith("Petal_B") ? 1
                  : t.name.EndsWith("Petal_R") ? 2 : t.name.EndsWith("Petal_L") ? 3 : -1;
            if (i < 0) continue;
            petals[i] = t;
            closed[i] = t.rotation;
            // Each turns about the level axis that lies along its hinge, so that its top goes away from the middle.
            Vector3 outward = t.position - pod.position;
            outward.y = 0f;
            hinge[i] = Vector3.Cross(Vector3.up, outward.normalized);
        }

        if (quad == null)
        {
            quad = new Mesh { name = "Pod shadow" };
            quad.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) };
            // The soft dot: the bottom right tile of the effects atlas.
            quad.uv = new[] { new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0f) };
            quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        }
        var go = new GameObject("Shadow");
        shadow = go.transform;
        shadow.SetParent(transform, false);
        shadow.localPosition = new Vector3(0f, 0.06f, 0f);
        go.AddComponent<MeshFilter>().sharedMesh = quad;
        shadowRenderer = go.AddComponent<MeshRenderer>();
        shadowRenderer.sharedMaterial = Vfx.SmokeMaterial;   // a soft round puff, tinted black
        shadowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        shadowRenderer.receiveShadows = false;
    }

    void Begin(Emerger walker, Vector3 summoner)
    {
        Vector3 spot = walker.transform.position;
        transform.position = new Vector3(spot.x, 0f, spot.z);

        // Steps out away from the boss, or as close to that as there is an open way; it faces there and the petals follow.
        Vector3 away = spot - summoner;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f) away = Vector3.forward;
        away.Normalize();

        // Stowed before the search, or IsClear would count the passenger itself. Raised before that: Stow keeps the height.
        passenger = walker;
        walker.transform.position = spot + Vector3.up * FloorHeight;
        walker.Stow();
        life = walker.Life;

        stepTo = spot;   // walled in: it stays where the pod landed
        for (int i = 0; i < 8; i++)
        {
            // 0, +45, -45, +90, -90, +135, -135, 180 degrees from "away".
            Vector3 dir = Quaternion.Euler(0f, (i + 1) / 2 * (i % 2 == 1 ? 45f : -45f), 0f) * away;
            Vector3 to = spot + dir * StepDistance;
            if (!EnemySpawner.IsClear(to, walker.Radius) || !EnemySpawner.HasClearWay(spot, to, walker.Radius)) continue;
            stepTo = to;
            away = dir;
            break;
        }
        transform.rotation = Quaternion.identity;
        pod.localRotation = Quaternion.LookRotation(away) * model.transform.rotation;
        walker.transform.rotation = Quaternion.LookRotation(away);

        time = 0f;
        landed = stepped = false;
        for (int i = 0; i < petals.Length; i++) Swing(i, 0f);
        pod.localPosition = Vector3.up * FallHeight;
        pod.gameObject.SetActive(false);
        SetShadow(0f);
        shadow.gameObject.SetActive(true);
        gameObject.SetActive(true);
    }

    // degrees outwards from closed; the hinge axes were taken with the pod unturned.
    void Swing(int i, float degrees)
    {
        if (petals[i] == null) return;
        Quaternion turn = pod.rotation * Quaternion.Inverse(model.transform.rotation);
        petals[i].rotation = Quaternion.AngleAxis(degrees, turn * hinge[i]) * turn * closed[i];
    }

    void SetShadow(float k)
    {
        shadow.localScale = Vector3.one * Mathf.Lerp(0.8f, 3.4f, k);
        if (block == null) block = new MaterialPropertyBlock();
        block.SetColor(ColorId, new Color(0f, 0f, 0f, Mathf.Lerp(0.15f, 0.9f, k)));
        shadowRenderer.SetPropertyBlock(block);
    }

    void Update()
    {
        time += Time.deltaTime;

        if (!landed)
        {
            SetShadow(Mathf.Clamp01(time / Warning));
            float fall = (time - (Warning - FallTime)) / FallTime;
            if (fall < 0f) return;
            if (!pod.gameObject.activeSelf)
            {
                pod.gameObject.SetActive(true);
                trail = Vfx.StartLoop(Vfx.Kind.BarrelSmoke, pod, 2.5f);
            }
            fall = Mathf.Clamp01(fall);
            pod.localPosition = Vector3.up * (FallHeight * (1f - fall * fall));
            if (time < Warning) return;
            Land();
        }

        if (time >= OpenAt && time < OpenAt + OpenTime + 0.1f)
        {
            float k = Mathf.Clamp01((time - OpenAt) / OpenTime);
            for (int i = 0; i < petals.Length; i++) Swing(i, OpenDegrees * k * k);
        }

        if (!stepped && time >= StepAt)
        {
            stepped = true;
            // The boss may have died meanwhile, taking the passenger with it.
            if (passenger != null && passenger.Life == life && passenger.gameObject.activeInHierarchy)
                passenger.StepOut(stepTo, FloorHeight);
            passenger = null;
        }

        if (time < SinkAt) return;
        pod.localPosition = Vector3.down * (1.3f * (time - SinkAt) / SinkTime);
        if (time < SinkAt + SinkTime) return;
        gameObject.SetActive(false);
        free.Push(this);
    }

    void Land()
    {
        landed = true;
        pod.localPosition = Vector3.zero;
        shadow.gameObject.SetActive(false);
        Vfx.StopLoop(trail);
        trail = null;
        Vector3 p = transform.position;
        Vfx.Play(Vfx.Kind.DustRing, p + Vector3.up * 0.2f, dust, 1.6f);
        Vfx.Play(Vfx.Kind.Dust, p + Vector3.up * 0.3f, dust, 1.3f);
        Audio.Play(SoundBank.Instance.bossSlam, p, 0.6f);
        CameraFollow.ShakeMain(0.15f, 0.25f);
    }
}
