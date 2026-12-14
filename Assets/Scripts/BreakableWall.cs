using UnityEngine;

// A wall that both sides can shoot down. It is Neutral, so turrets and enemies never pick it as a target:
// it only breaks when someone fires at it on purpose (holding the fire button), or by accident (a stray bullet,
// a blast, the laser or flames touching it). When it breaks, the NavGrid is told so enemies can walk through the gap.
// Its hit points are the Max Health on the Health component of the prefab.
[RequireComponent(typeof(Health))]
public class BreakableWall : MonoBehaviour
{
    Health health;
    Collider[] colliders;

    void Awake()
    {
        health = GetComponent<Health>();
        health.team = Team.Neutral;
        health.destroyOnDeath = true;
        colliders = GetComponentsInChildren<Collider>();
    }

    void OnEnable() { health.Died += OnDied; }
    void OnDisable() { health.Died -= OnDied; }

    void OnDied(Health h)
    {
        if (colliders.Length == 0) return;

        Bounds bounds = colliders[0].bounds;
        for (int i = 1; i < colliders.Length; i++) bounds.Encapsulate(colliders[i].bounds);

        // Switch the colliders off first: that takes effect at once, while Destroy only happens at the end of the
        // frame, so the grid would still see the wall.
        for (int i = 0; i < colliders.Length; i++) colliders[i].enabled = false;

        NavGrid.Instance.RebuildArea(bounds);

        Audio.Play(SoundBank.Instance.wallBreak, bounds.center);
        float size = Mathf.Max(bounds.extents.x, bounds.extents.z);
        Vfx.Play(Vfx.Kind.Explosion, bounds.center, size * 0.5f);
        Vfx.Play(Vfx.Kind.Death, bounds.center, Color.gray, size);
    }
}
