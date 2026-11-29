using System;
using System.Collections.Generic;
using UnityEngine;

/// A shop keeper out in the world (see KeeperRescue). The character models have no animations in the project, so
/// like OutpostKeeper this moves the bones by hand on top of the rest pose saved in the scene:
///   Help   - both arms up, waving (stuck in the sand, locked in the cage). `yell` waves harder
///   Idle   - breathing, the head turns to the player
///   Cheer  - arms up and a few hops
/// Whatever the pose, legs and arms swing while he walks (following the player, walking round to his counter).
/// He moves by plain transform steps on the ground (GroundUtil): no collider, no CharacterController.
public class KeeperPuppet : MonoBehaviour
{
    public enum Pose { Idle, Help, Cheer }

    public Pose pose = Pose.Idle;
    [Tooltip("Arms raised this far for help (degrees from hanging down)")]
    public float helpRaise = 150f;
    [Tooltip("Waving: degrees the raised arms move")]
    public float helpWave = 24f;
    [Tooltip("Speed walking along a path (round to his counter), m/s")]
    public float walkSpeed = 2.4f;
    [Tooltip("Fastest he runs to keep up with the player, m/s")]
    public float runSpeed = 6.5f;
    [Tooltip("Length of one step (m)")]
    public float stride = 0.75f;
    [Tooltip("He turns to the player inside this distance (m)")]
    public float lookRange = 12f;
    [Tooltip("Following: farther than this from the player he is put right behind him (m)")]
    public float teleportDistance = 24f;
    public float turnSpeed = 420f;

    /// Added to the ground height under him (negative = sunk into the ground).
    [NonSerialized] public float heightOffset;
    /// Waves harder (the camera is looking at him).
    [NonSerialized] public bool yell;

    public bool Walking => path != null || follow != null;
    public float Speed => speed;

    Transform spine, head, armL, armR, foreL, foreR, legL, legR, shinL, shinR;
    readonly List<Transform> bones = new List<Transform>();
    readonly List<Quaternion> rest = new List<Quaternion>();
    // which way each bone has to turn (the bones' own axes differ between models): +1 / -1
    float sRaiseL = 1f, sRaiseR = 1f, sSwingL = 1f, sSwingR = 1f, sLegL = 1f, sLegR = 1f, sKneeL = 1f, sKneeR = 1f, sElbowL = 1f, sElbowR = 1f;

    Transform player, follow;
    float followDistance = 1.8f;
    bool chasing;
    List<Vector3> path;
    int pathAt;
    Quaternion endRot;
    bool endTurn;
    Action onArrive;

    float speed, phase, seed, headYaw, cheerT;
    Vector3 hopFrom, hopTo;
    float hopT = -1f, hopTime, hopHeight;
    Action onLanded;

    // ------------------------------------------------------------------ setup

    void Awake()
    {
        seed = UnityEngine.Random.value * 10f;
        var an = GetComponent<Animator>();
        spine = Bone(an, HumanBodyBones.Chest, "Spine_02");
        if (spine == null) spine = Bone(an, HumanBodyBones.Spine, "Spine_01");
        head = Bone(an, HumanBodyBones.Head, "Head");
        armL = Bone(an, HumanBodyBones.LeftUpperArm, "Shoulder_L");
        armR = Bone(an, HumanBodyBones.RightUpperArm, "Shoulder_R");
        foreL = Bone(an, HumanBodyBones.LeftLowerArm, "Elbow_L");
        foreR = Bone(an, HumanBodyBones.RightLowerArm, "Elbow_R");
        var handL = Bone(an, HumanBodyBones.LeftHand, "Hand_L");
        var handR = Bone(an, HumanBodyBones.RightHand, "Hand_R");
        legL = Bone(an, HumanBodyBones.LeftUpperLeg, "UpperLeg_L");
        legR = Bone(an, HumanBodyBones.RightUpperLeg, "UpperLeg_R");
        shinL = Bone(an, HumanBodyBones.LeftLowerLeg, "LowerLeg_L");
        shinR = Bone(an, HumanBodyBones.RightLowerLeg, "LowerLeg_R");
        var footL = Bone(an, HumanBodyBones.LeftFoot, "Ankle_L");
        var footR = Bone(an, HumanBodyBones.RightFoot, "Ankle_R");
        if (an != null) an.enabled = false;   // no controller: the pose is set here

        foreach (var b in new[] { spine, head, armL, armR, foreL, foreR, legL, legR, shinL, shinR })
            if (b != null && !bones.Contains(b)) { bones.Add(b); rest.Add(b.localRotation); }

        // test each turn once on the rest pose: + or - moves the child bone where it should go
        Vector3 fwd = transform.forward, right = transform.right;
        sRaiseL = Sign(armL, foreL, fwd, Outward(armL, right), 45f);
        sRaiseR = Sign(armR, foreR, fwd, Outward(armR, right), 45f);
        sSwingL = Sign(armL, foreL, right, fwd, 30f);
        sSwingR = Sign(armR, foreR, right, fwd, 30f);
        sElbowL = Sign(foreL, handL, right, fwd, 45f);
        sElbowR = Sign(foreR, handR, right, fwd, 45f);
        sLegL = Sign(legL, shinL, right, fwd, 30f);
        sLegR = Sign(legR, shinR, right, fwd, 30f);
        sKneeL = Sign(shinL, footL, right, -fwd, 40f);
        sKneeR = Sign(shinR, footR, right, -fwd, 40f);
    }

    void Start()
    {
        var pc = FindFirstObjectByType<JoystickPlayerController>();
        if (pc != null) player = pc.transform;
    }

    Transform Bone(Animator an, HumanBodyBones hb, string fallbackName)
    {
        Transform t = null;
        if (an != null && an.avatar != null && an.avatar.isHuman) t = an.GetBoneTransform(hb);
        return t != null ? t : FindDeep(transform, fallbackName);
    }

    static Transform FindDeep(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    Vector3 Outward(Transform shoulder, Vector3 right)
    {
        if (shoulder == null) return right;
        return Vector3.Dot(shoulder.position - transform.position, right) >= 0f ? right : -right;
    }

    static float Sign(Transform bone, Transform probe, Vector3 axis, Vector3 want, float deg)
    {
        if (bone == null || probe == null) return 1f;
        Quaternion r0 = bone.rotation;
        bone.rotation = Quaternion.AngleAxis(deg, axis) * r0;
        float a = Vector3.Dot(probe.position - bone.position, want);
        bone.rotation = Quaternion.AngleAxis(-deg, axis) * r0;
        float b = Vector3.Dot(probe.position - bone.position, want);
        bone.rotation = r0;
        return a >= b ? 1f : -1f;
    }

    // ------------------------------------------------------------------ orders

    /// Walks after `target`, stopping `distance` behind it; runs to catch up.
    public void Follow(Transform target, float distance)
    {
        follow = target;
        followDistance = distance;
        path = null;
        endTurn = false;
        onArrive = null;
    }

    /// Walks along the points, then turns to `endRotation` and calls `arrived`.
    public void GoTo(IList<Vector3> points, Quaternion endRotation, Action arrived)
    {
        follow = null;
        path = new List<Vector3>(points);
        pathAt = 0;
        endRot = endRotation;
        endTurn = false;
        onArrive = arrived;
    }

    public void Hold() { follow = null; path = null; endTurn = false; }

    public void PlaceAt(Vector3 p, Quaternion rot)
    {
        Hold();
        hopT = -1f;
        p.y = GroundUtil.Height(p, p.y) + heightOffset;
        transform.SetPositionAndRotation(p, Quaternion.Euler(0f, rot.eulerAngles.y, 0f));
        speed = 0f;
    }

    /// A jump in an arc (out of the sand, out of the cage): lands on the ground at `to`.
    public void HopTo(Vector3 to, float height, float time, Action landed)
    {
        Hold();
        hopFrom = transform.position;
        hopTo = to;
        hopHeight = height;
        hopTime = Mathf.Max(0.1f, time);
        hopT = 0f;
        onLanded = landed;
    }

    public void Cheer(float seconds = 1.4f)
    {
        pose = Pose.Cheer;
        cheerT = seconds;
    }

    // ------------------------------------------------------------------ moving

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Vector3 pos = transform.position;

        if (hopT >= 0f)
        {
            hopT += dt / hopTime;
            float k = Mathf.Clamp01(hopT);
            Vector3 p = Vector3.Lerp(hopFrom, hopTo, k);
            float endY = GroundUtil.Height(hopTo, hopTo.y) + heightOffset;
            p.y = Mathf.Lerp(hopFrom.y, endY, k) + Mathf.Sin(k * Mathf.PI) * hopHeight;
            Vector3 dirH = Flat(hopTo - hopFrom);
            if (dirH.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dirH.normalized), turnSpeed * dt);
            transform.position = p;
            if (k >= 1f)
            {
                hopT = -1f;
                var a = onLanded; onLanded = null;
                a?.Invoke();
            }
            return;
        }

        Vector3 dir = Vector3.zero;
        float want = 0f, left = 0f;
        if (path != null)
        {
            while (path != null)
            {
                Vector3 to = Flat(path[pathAt] - pos);
                left = to.magnitude;
                if (left > 0.06f) { dir = to / left; want = walkSpeed; break; }
                if (++pathAt >= path.Count) { path = null; endTurn = true; }
            }
        }
        else if (follow != null)
        {
            Vector3 to = Flat(follow.position - pos);
            float d = to.magnitude;
            if (d > teleportDistance)
            {
                // left far behind (a cave trip, a knock-out): straight to the player's back
                Vector3 back = Flat(follow.forward);
                pos = follow.position - (back.sqrMagnitude > 0.01f ? back.normalized : Vector3.forward) * followDistance;
                to = Flat(follow.position - pos);
                d = to.magnitude;
                speed = 0f;
            }
            float gap = d - followDistance;
            if (gap > 0.7f) chasing = true;
            else if (gap < 0.05f) chasing = false;
            if (chasing && d > 0.01f)
            {
                dir = to / d;
                left = Mathf.Max(0f, gap);
                want = Mathf.Clamp(1.4f + gap * 2.2f, 0f, runSpeed);
            }
        }

        speed = Mathf.MoveTowards(speed, want, (want > speed ? 10f : 18f) * dt);
        float step = dir == Vector3.zero ? 0f : Mathf.Min(speed * dt, left);
        if (step > 0f)
        {
            pos += dir * step;
            phase += step / Mathf.Max(0.1f, stride) * Mathf.PI;
        }
        else if (dir == Vector3.zero) speed = Mathf.MoveTowards(speed, 0f, 18f * dt);

        // which way he faces
        if (step > 0.0005f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * dt);
        else if (endTurn)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, endRot, 240f * dt);
            if (Quaternion.Angle(transform.rotation, endRot) < 1f)
            {
                transform.rotation = endRot;
                endTurn = false;
                var a = onArrive; onArrive = null;
                a?.Invoke();
            }
        }
        else if (player != null && pose != Pose.Cheer)
        {
            Vector3 to = Flat(player.position - pos);
            if (to.sqrMagnitude < lookRange * lookRange && to.sqrMagnitude > 0.25f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to.normalized), 110f * dt);
        }

        float hop = 0f;
        if (pose == Pose.Cheer)
        {
            cheerT -= dt;
            hop = Mathf.Abs(Mathf.Sin(cheerT * Mathf.PI * 3.2f)) * 0.26f;
            if (cheerT <= 0f) { pose = Pose.Idle; hop = 0f; }
        }
        float walk = Mathf.Clamp01(speed / 1.6f);
        float bob = Mathf.Abs(Mathf.Sin(phase)) * 0.045f * walk;
        pos.y = GroundUtil.Height(pos, pos.y) + heightOffset + bob + hop;
        transform.position = pos;
    }

    // ------------------------------------------------------------------ the pose

    void LateUpdate()
    {
        for (int i = 0; i < bones.Count; i++) if (bones[i] != null) bones[i].localRotation = rest[i];

        float t = Time.time * 1f + seed;
        Vector3 fwd = transform.forward, right = transform.right;
        float walk = Mathf.Clamp01(speed / 1.6f);
        float run = Mathf.Clamp01((speed - 3f) / 3f);
        float s = Mathf.Sin(phase), c = Mathf.Cos(phase);
        float breath = Mathf.Sin(t * 1.7f);

        // body: breathing, leaning into the walk, swaying while he calls for help
        Rot(spine, right, breath * 1.6f + walk * (4f + 6f * run));
        if (pose == Pose.Help) Rot(spine, fwd, Mathf.Sin(t * 3.3f) * (yell ? 9f : 6f));

        // legs
        float leg = Mathf.Lerp(24f, 38f, run) * walk, knee = (35f + 25f * run) * walk;
        Rot(legL, right, sLegL * s * leg);
        Rot(legR, right, sLegR * -s * leg);
        Rot(shinL, right, sKneeL * Mathf.Max(0f, c) * knee);
        Rot(shinR, right, sKneeR * Mathf.Max(0f, -c) * knee);

        // arms
        switch (pose)
        {
            case Pose.Help:
            {
                float w = helpWave * (yell ? 1.5f : 1f), f = yell ? 10f : 7f;
                Rot(armL, fwd, sRaiseL * (helpRaise + Mathf.Sin(t * f) * w));
                Rot(armR, fwd, sRaiseR * (helpRaise + Mathf.Sin(t * f + Mathf.PI) * w));
                break;
            }
            case Pose.Cheer:
                Rot(armL, fwd, sRaiseL * (162f + Mathf.Sin(t * 15f) * 9f));
                Rot(armR, fwd, sRaiseR * (162f + Mathf.Sin(t * 15f + 1.3f) * 9f));
                break;
            default:
            {
                float arm = Mathf.Lerp(18f, 34f, run) * walk;
                Rot(armL, right, sSwingL * -s * arm);   // opposite to the leg on the same side
                Rot(armR, right, sSwingR * s * arm);
                Rot(armL, fwd, sRaiseL * (3f + breath * 1.2f));
                Rot(armR, fwd, sRaiseR * (3f + breath * 1.2f));
                Rot(foreL, right, sElbowL * (8f + 30f * walk));
                Rot(foreR, right, sElbowR * (8f + 30f * walk));
                break;
            }
        }

        // the head looks at the player (the body turns more slowly)
        if (head != null)
        {
            float look = 0f;
            if (player != null)
            {
                Vector3 to = Flat(player.position - transform.position);
                if (to.sqrMagnitude < lookRange * lookRange && to.sqrMagnitude > 0.04f)
                    look = Mathf.Clamp(Vector3.SignedAngle(fwd, to, Vector3.up), -60f, 60f);
            }
            headYaw = Mathf.MoveTowards(headYaw, look, 200f * Time.deltaTime);
            Rot(head, Vector3.up, headYaw * 0.8f + Mathf.Sin(t * 0.37f) * 4f);
        }
    }

    static void Rot(Transform b, Vector3 axis, float deg)
    {
        if (b != null && deg != 0f) b.rotation = Quaternion.AngleAxis(deg, axis) * b.rotation;
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
}
