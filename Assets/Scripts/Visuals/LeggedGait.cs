using UnityEngine;

// The humanoid part of EnemyVisual (Warrior, Boss). No Animator: everything is worked out from the distance walked.
//  - Legs are placed, not swung: each foot follows a planted/swing path in the enemy's frame and a two-bone IK
//    (hip + knee) puts the ankle there, so feet do not slide. The pelvis moves, then the legs are solved.
//  - Chest, head, arms, jaw follow the pelvis with counter-motion, lag and breathing, so nothing moves in lockstep.
//  - Melee blows alternate left slash, right slash and a two-handed smash; the slam windup crouches then rises.
// Every bone pose is built in the enemy's own frame (x right, y up, z forward, world metres), so it does not matter how the
// model was imported: a bone's rest rotation is stored in that frame and every pose is "offset * rest".
// Bones: Body(pelvis) > Chest > Head > Jaw; Chest > Arm > Fore > Hand; Body > Leg > Shin > Foot. Any can be missing.
// shortcut: a bone's parent must be a named bone or a static node, and scales must be uniform; upgrade if the rig changes.
public class LeggedGait
{
    const int Body = 0, Chest = 1, Head = 2, Jaw = 3, ArmL = 4, ForeL = 5, HandL = 6, ArmR = 7, ForeR = 8, HandR = 9,
              LegL = 10, ShinL = 11, FootL = 12, LegR = 13, ShinR = 14, FootR = 15, Count = 16;
    static readonly string[] Names =
    {
        "Body", "Chest", "Head", "Jaw", "Arm_L", "Fore_L", "Hand_L", "Arm_R", "Fore_R", "Hand_R",
        "Leg_L", "Shin_L", "Foot_L", "Leg_R", "Shin_R", "Foot_R"
    };

    const float TwoPi = Mathf.PI * 2f;
    const float RefLegLength = 0.6f;    // hip to ankle of the 1.35 m Warrior: every metre tunable is scaled by (leg length / this)
    const float StanceFrac = 0.6f;      // share of the cycle a foot is on the ground
    const float HitAt = 0.17f;          // share of attackTime where the blow lands
    const float FollowAt = 0.4f;        // the follow-through ends here, then it recovers
    const float CockTime = 0.3f;        // seconds before the next blow where its arm starts to go back
    const float BreathRate = 2f;        // rad/s
    const float FlinchCooldown = 0.3f;  // so a minigun or flamethrower does not shake it all the time
    const float PelvisYaw = 6f, PelvisRoll = 4f, ArmOut = 6f, ElbowIdle = 10f, ElbowWalk = 28f;
    const float GuardPitch = -35f, GuardElbow = 75f, GlanceDeg = 6f, HeelRise = 0.03f;
    static readonly float CosLag = Mathf.Cos(0.5f), SinLag = Mathf.Sin(0.5f), CosLag2 = Mathf.Cos(1f), SinLag2 = Mathf.Sin(1f);

    struct Bone
    {
        public Transform t;
        public Quaternion restE, parentRestE;   // rest rotation, and the parent's, in the enemy's frame
        public Vector3 restP, pos;              // rest position in the enemy's frame (metres) / local rest position
        public float pScale;
        public int parent;                      // index of the parent bone, -1 = a node that never moves
    }

    struct Leg
    {
        public bool ok;
        public Vector3 hip, ankle;              // rest positions, enemy frame
        public float l1, l2, thigh0, shin0;     // bone lengths and rest angles (from straight down, toward forward)
    }

    EnemyVisual ev;
    readonly Bone[] bones = new Bone[Count];
    readonly Quaternion[] offs = new Quaternion[Count];     // this frame's pose offset per bone
    readonly Quaternion[] es = new Quaternion[Count];       // this frame's rotation per bone, enemy frame
    readonly Leg[] legs = new Leg[2];
    float scale = 1f, maxStride, interval = 1f;
    float cycle, half;                      // cycle: 0..1 per stride, advanced by distance. half: half the foot travel in stance
    float strideF, armF, leanF, asym;       // per-enemy factors so a group never looks synchronised
    float lean, flinch, flinchV, nextFlinch, guard, lastAttack;
    int kind, count;                        // kind of the current blow: 0 left arm, 1 right arm, 2 both
    bool smash;

    public bool Init(EnemyVisual v)
    {
        ev = v;
        interval = v.ec.stats != null ? v.ec.stats.attackInterval : 1f;
        Transform root = v.ec.transform;
        Quaternion rootInv = Quaternion.Inverse(root.rotation);
        foreach (Transform t in v.GetComponentsInChildren<Transform>(true))
            for (int i = 0; i < Count; i++)
                if (t.name == Names[i])
                    bones[i] = new Bone { t = t, restE = rootInv * t.rotation, restP = rootInv * (t.position - root.position), pos = t.localPosition };

        for (int i = 0; i < Count; i++)
        {
            bones[i].parent = -1;
            Transform p = bones[i].t ? bones[i].t.parent : null;
            if (!p) continue;
            bones[i].parentRestE = rootInv * p.rotation;
            bones[i].pScale = p.lossyScale.x;
            for (int j = 0; j < i; j++)
                if (bones[j].t == p) bones[i].parent = j;
        }

        bool any = false;
        for (int s = 0; s < 2; s++)
        {
            int li = LegL + s * 3;
            if (!bones[li].t || !bones[li + 1].t) continue;
            Vector3 h = bones[li].restP, k = bones[li + 1].restP;
            Vector3 a = bones[li + 2].t ? bones[li + 2].restP : k + (k - h);   // no Foot bone: pretend the shin is as long as the thigh
            legs[s] = new Leg
            {
                ok = true, hip = h, ankle = a, l1 = (k - h).magnitude, l2 = (a - k).magnitude,
                thigh0 = Mathf.Atan2(k.z - h.z, h.y - k.y), shin0 = Mathf.Atan2(a.z - k.z, k.y - a.y)
            };
            if (!any) scale = (legs[s].l1 + legs[s].l2) / RefLegLength;
            any = true;
        }
        return any;
    }

    // On every enable (pooled enemies are reused).
    public void Reset()
    {
        cycle = ev.offset / TwoPi;
        strideF = 1f + Random.Range(-0.1f, 0.1f);
        armF = 1f + Random.Range(-0.1f, 0.1f);
        leanF = 1f + Random.Range(-0.1f, 0.1f);
        asym = Random.Range(-1f, 1f);
        lean = flinch = flinchV = nextFlinch = guard = 0f;
        lastAttack = -99f;
        kind = 0;
        count = Random.Range(0, 3);
        smash = false;

        // The longest step the legs can take with the pelvis at its lowest, so a fast walk raises the cadence instead of overstretching.
        Leg lg = legs[legs[0].ok ? 0 : 1];
        float len = (lg.l1 + lg.l2) * 0.97f;
        float low = lg.hip.y - lg.ankle.y - (ev.walkCrouch + ev.bobHeight) * scale;
        maxStride = Mathf.Max(0.3f * scale, 2f * Mathf.Sqrt(Mathf.Max(0f, len * len - low * low)) / StanceFrac);
    }

    public void Attacked() { smash = false; kind = count % 3; count++; lastAttack = Time.time; }

    public void Smash() { smash = true; kind = 2; lastAttack = Time.time; }

    // fraction = damage / max health.
    public void Flinch(float fraction)
    {
        if (Time.time < nextFlinch) return;
        nextFlinch = Time.time + FlinchCooldown;
        flinchV += 30f * Mathf.Clamp(fraction * 8f, 0.2f, 1f);
    }

    // Distance walked (signed). Runs every frame, also when off screen, so the cycle stays right.
    public void Advance(float dist)
    {
        float stride = Mathf.Min(ev.strideLength * scale * strideF, maxStride);
        cycle += dist / stride;
        cycle -= Mathf.Floor(cycle);
        half = StanceFrac * stride * 0.5f;
    }

    public void Pose(float dt)
    {
        float t = Time.time, s = scale;
        float walk = Smooth(Mathf.Abs(ev.speed) / ev.fullWalkSpeed), idle = 1f - walk;
        float theta = cycle * TwoPi, sn = Mathf.Sin(theta), cs = Mathf.Cos(theta);
        float breathe = Mathf.Sin(t * BreathRate + ev.offset);
        bool melee = ev.melee;

        // Blow: u = 0 raised, the hit lands at HitAt, then follow-through and an eased recovery.
        float u = 1f - ev.attack;
        float b = melee ? Blow(u) : 0f;                                     // -1 raised ... +0.3 follow-through
        float hump = melee ? Hump(u) * (smash ? 1.6f : 1f) : 0f;            // weight forward and down, head dips, jaw opens
        float atkW = Smooth(ev.attack / (1f - FollowAt));                   // fades out at the end, back to guard
        float twist = kind == 0 ? b : kind == 1 ? -b : 0f;
        float raiseAngle = ev.armRaise * (smash ? 1.5f : 1f);

        // Slam windup: crouch first, then rise with the arms over the head, a tremble at the top.
        float wu = ev.windUp;
        float crouch = wu < 0.35f ? Smooth(wu / 0.35f) : 1f - Smooth((wu - 0.35f) / 0.65f);
        float raiseW = Smooth((wu - 0.35f) / 0.65f);
        float tremble = Mathf.Sin(t * 45f + ev.offset) * Smooth((wu - 0.8f) / 0.2f);

        // Slow states: forward lean, flinch spring, guard.
        lean = Mathf.Lerp(lean, ev.leanDegrees * leanF * Mathf.Clamp(ev.speed / (ev.fullWalkSpeed * 2f), -0.5f, 1f), 1f - Mathf.Exp(-4f * dt));
        float sd = Mathf.Min(dt, 0.033f);
        flinchV += (-400f * flinch - 24f * flinchV) * sd;
        flinch += flinchV * sd;
        float since = t - lastAttack;
        guard = Mathf.MoveTowards(guard, melee && since < interval + 0.5f ? 1f : 0f, dt * 3f);
        float gw = Smooth(guard);
        float cock = Smooth((since - (interval - CockTime)) / CockTime);    // the next arm goes back just before its blow
        int next = count % 3;

        // Pelvis: low at double support, high at mid-stance, over the planted foot, tilted and turned with the forward leg.
        float yawW = PelvisYaw * cs * walk;
        float rollW = -PelvisRoll * sn * walk;
        float bank = -Mathf.Clamp(ev.yawRate * 1.5f, -5f, 5f) * walk;
        float x = -ev.pelvisSway * sn * walk + ev.pelvisSway * 0.7f * Mathf.Sin(t * 0.8f + ev.offset) * idle;
        float y = -ev.walkCrouch * walk - ev.bobHeight * (2f * cs * cs - 1f) * walk - 0.05f * hump - 0.12f * crouch;
        Vector3 d = new Vector3(x, y, ev.lungeDistance * hump) * s;
        Quaternion rp = Ry(yawW + 10f * twist) * Rz(rollW + bank) * Rx(3f * hump);
        Set(Body, rp);
        ref Bone bb = ref bones[Body];
        if (bb.t) bb.t.localPosition = bb.pos + Conj(bb.parentRestE) * (d / bb.pScale);

        // Chest: against the pelvis in yaw, leaning forward with speed, leading into turns.
        float lead = Mathf.Clamp(ev.yawRate * 3f, -12f, 12f);
        float chestPitch = lean + 1.2f * breathe * idle + (smash ? ev.windLean : 12f) * b - ev.windLean * wu - 6f * flinch;
        Quaternion chestOff = rp * (Ry(-1.7f * yawW + 18f * twist + lead) * Rz(-0.6f * rollW + 0.5f * tremble) * Rx(chestPitch));
        Set(Chest, chestOff);

        // Head: cancels most of the chest's motion, glances around with two slow sines, dips with a blow.
        float gaze = Mathf.Sin(t * 0.5f + ev.offset) + Mathf.Sin(t * 0.83f + ev.offset * 2.3f);
        Quaternion headOff = Quaternion.Slerp(Quaternion.identity, chestOff, 0.3f)
                           * (Ry(GlanceDeg * gaze + lead * 0.6f) * Rx(2f * Mathf.Sin(t * 0.37f + ev.offset) + 10f * hump + 6f * crouch - 8f * raiseW - 10f * flinch));
        Set(Head, headOff);
        Rel(Jaw, Rx(2f + 2.5f * (0.5f + 0.5f * breathe) * idle + 20f * hump + 25f * raiseW + 8f * flinch));

        // Arms: opposite to the legs but late, elbows bend most on the forward swing, hands trail.
        for (int a = 0; a < 2; a++)
        {
            int i = ArmL + a * 3;
            float sdx = a == 0 ? -1f : 1f;                                  // side: left is -x
            float c1 = cs * CosLag + sn * SinLag, c2 = cs * CosLag2 + sn * SinLag2;
            float swing = -sdx * ev.armSwing * armF * (1f + sdx * 0.08f * asym) * c1 * walk;   // + = backward
            float pitch = swing + 1.5f * breathe * idle;
            float elbow = ElbowIdle + ElbowWalk * (0.5f + 0.5f * sdx * c2) * walk;
            float hand = -0.45f * swing;
            float roll = sdx * (ArmOut + 1.5f * breathe * idle);

            bool nextArm = a == 0 ? next != 1 : next != 0;
            pitch = Mathf.Lerp(pitch, Mathf.Lerp(GuardPitch, -0.85f * ev.armRaise, nextArm ? cock : 0f), gw);
            elbow = Mathf.Lerp(elbow, GuardElbow, gw);
            hand = Mathf.Lerp(hand, 0f, gw);

            pitch = Mathf.Lerp(pitch, -1.5f * ev.armRaise + 3f * tremble, raiseW);
            elbow = Mathf.Lerp(elbow, 80f, raiseW);

            float sw = (a == 0 ? kind != 1 : kind != 0) ? atkW : 0f;       // is this arm part of the blow?
            pitch = Mathf.Lerp(pitch, b * raiseAngle, sw);
            elbow = Mathf.Lerp(elbow, 25f + 55f * Mathf.Clamp01(-b), sw);
            roll += sdx * 25f * -b * sw;                                    // sweeps in from the side

            Rel(i, Rz(roll) * Rx(pitch));
            Rel(i + 1, Rx(-elbow));
            Rel(i + 2, Rx(hand));
        }

        // Legs: foot path in the enemy's frame, then IK from the (already posed) pelvis.
        Vector3 b0 = bones[Body].restP;
        for (int l = 0; l < 2; l++)
        {
            Leg lg = legs[l];
            if (!lg.ok) continue;
            int li = LegL + l * 3;
            float ph = cycle + (l == 0 ? 0f : 0.5f + 0.02f * asym);
            ph -= Mathf.Floor(ph);

            float fz, fy, fp;                                               // foot forward, up (metres) and toe-down pitch (degrees)
            if (ph < StanceFrac)
            {
                float k = ph / StanceFrac, toe = Smooth((k - 0.65f) / 0.35f);
                fz = half * (1f - 2f * k);                                  // moves back exactly as fast as the body moves forward
                fy = HeelRise * s * toe;
                fp = -12f * Smooth(1f - k / 0.15f) + 25f * toe;             // heel strike, flat, then the heel lifts
            }
            else
            {
                float w = (ph - StanceFrac) / (1f - StanceFrac);
                fz = half * (2f * Smooth(w) - 1f);
                fy = ev.footLift * s * 4f * w * (1f - w) + HeelRise * s * (1f - Smooth(w * 2f));
                fp = w < 0.4f ? Mathf.Lerp(25f, 8f, Smooth(w / 0.4f)) : Mathf.Lerp(8f, -12f, Smooth((w - 0.4f) / 0.6f));   // toes hang, then lift
            }

            Vector3 hip = bones[li].parent == Body ? b0 + d + rp * (lg.hip - b0) : lg.hip;
            Vector3 v = lg.ankle + new Vector3(0f, fy * walk, fz * walk) - hip;
            float roll = Mathf.Atan2(v.x, -v.y) * Mathf.Rad2Deg;           // leg out to the side when the pelvis has moved over
            Solve(lg.l1, lg.l2, Mathf.Sqrt(v.x * v.x + v.y * v.y), v.z, out float thigh, out float shin);
            Set(li, Rz(roll) * Rx((lg.thigh0 - thigh) * Mathf.Rad2Deg));
            Set(li + 1, Rz(roll) * Rx((lg.shin0 - shin) * Mathf.Rad2Deg));
            Set(li + 2, Rx(fp * walk));
        }
    }

    // Two-bone IK in the fore-aft plane. h = distance down to the ankle, f = distance forward. Angles are from straight down toward
    // forward. The knee always ends up in front, and the reach is clamped so the leg never snaps straight.
    static void Solve(float l1, float l2, float h, float f, out float thigh, out float shin)
    {
        float d = Mathf.Clamp(Mathf.Sqrt(h * h + f * f), Mathf.Abs(l1 - l2) + 0.01f, (l1 + l2) * 0.985f);
        float beta = Mathf.Atan2(f, h);
        thigh = beta + Mathf.Acos(Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f));
        shin = beta - Mathf.Acos(Mathf.Clamp((l2 * l2 + d * d - l1 * l1) / (2f * l2 * d), -1f, 1f));
    }

    // ---- Posing -----------------------------------------------------------------------

    // off is the bone's rotation offset from rest, in the enemy's frame. Children are set after their parent.
    void Set(int i, Quaternion off)
    {
        ref Bone b = ref bones[i];
        if (!b.t) return;
        Quaternion e = off * b.restE;
        offs[i] = off;
        es[i] = e;
        b.t.localRotation = Conj(b.parent >= 0 ? es[b.parent] : b.parentRestE) * e;
    }

    // Like Set, but rel is applied on top of the parent's offset, so the bone follows its parent.
    void Rel(int i, Quaternion rel)
    {
        int p = bones[i].parent;
        Set(i, p >= 0 ? offs[p] * rel : rel);
    }

    static Quaternion Conj(Quaternion q) { return new Quaternion(-q.x, -q.y, -q.z, q.w); }
    static Quaternion Rx(float deg) { float h = deg * 0.0087266f; return new Quaternion(Mathf.Sin(h), 0f, 0f, Mathf.Cos(h)); }
    static Quaternion Ry(float deg) { float h = deg * 0.0087266f; return new Quaternion(0f, Mathf.Sin(h), 0f, Mathf.Cos(h)); }
    static Quaternion Rz(float deg) { float h = deg * 0.0087266f; return new Quaternion(0f, 0f, Mathf.Sin(h), Mathf.Cos(h)); }

    static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

    // Arm angle as a share of the raise angle: fast accelerating strike, carries on past the body, then settles.
    static float Blow(float u)
    {
        if (u < HitAt) { float k = u / HitAt; return Mathf.Lerp(-1f, -0.1f, k * k); }
        if (u < FollowAt) { float k = (u - HitAt) / (FollowAt - HitAt); return Mathf.Lerp(-0.1f, 0.3f, 1f - (1f - k) * (1f - k)); }
        return Mathf.Lerp(0.3f, 0f, Smooth((u - FollowAt) / (1f - FollowAt)));
    }

    // 0 -> 1 at the hit -> 0.
    static float Hump(float u) { return u < HitAt ? Smooth(u / HitAt) : Smooth((1f - u) / (1f - HitAt)); }

#if UNITY_EDITOR
    // Runs once: the solved angles must put the ankle on the target (when it is within reach) to 1 mm.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void SelfCheck()
    {
        float[] l1s = { 0.3f, 0.35f }, l2s = { 0.3f, 0.25f };
        float[] hs = { 0.5f, 0.4f, 0.3f, 0.45f }, fs = { 0.1f, -0.2f, 0.25f, 0f };
        for (int n = 0; n < 2; n++)
            for (int i = 0; i < hs.Length; i++)
            {
                Solve(l1s[n], l2s[n], hs[i], fs[i], out float thigh, out float shin);
                float h = l1s[n] * Mathf.Cos(thigh) + l2s[n] * Mathf.Cos(shin);
                float f = l1s[n] * Mathf.Sin(thigh) + l2s[n] * Mathf.Sin(shin);
                Debug.Assert(Mathf.Abs(h - hs[i]) < 0.001f && Mathf.Abs(f - fs[i]) < 0.001f, $"LeggedGait IK is off for leg {n}, target {i}");
            }
    }
#endif
}
