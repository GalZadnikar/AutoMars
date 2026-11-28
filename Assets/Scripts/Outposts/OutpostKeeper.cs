using UnityEngine;

/// The person behind an outpost's counter. The character models have no animations in the project, so this
/// keeps them alive by hand: the pose saved in the scene (arms resting, set by the outpost builder) is the rest
/// pose; on top of it he breathes, sways a little, turns to the player when he comes close and hops when
/// something was bought.
public class OutpostKeeper : MonoBehaviour
{
    [Tooltip("Bones (found by the builder). Any of them may be empty")]
    public Transform spine, head, leftArm, rightArm;
    [Tooltip("He turns to the player inside this distance (m)")]
    public float lookRange = 7f;
    [Tooltip("How far the body turns from its rest direction (degrees)")]
    public float maxTurn = 55f;
    public float turnSpeed = 200f;
    [Tooltip("Breathing: degrees the chest and arms move")]
    public float breathe = 1.6f;

    Quaternion body0, spine0, head0, lArm0, rArm0;
    Vector3 pos0;
    Transform player;
    float yaw, hop, seed;

    void Awake()
    {
        var an = GetComponent<Animator>();
        if (an != null) an.enabled = false;   // no controller: it would only cost time
        body0 = transform.localRotation;
        pos0 = transform.localPosition;
        if (spine != null) spine0 = spine.localRotation;
        if (head != null) head0 = head.localRotation;
        if (leftArm != null) lArm0 = leftArm.localRotation;
        if (rightArm != null) rArm0 = rightArm.localRotation;
        seed = Random.value * 10f;
    }

    void Start()
    {
        var pc = FindFirstObjectByType<JoystickPlayerController>();
        if (pc != null) player = pc.transform;
    }

    /// A little jump (an upgrade was bought, the outpost was repaired).
    public void Cheer() => hop = 1f;

    void LateUpdate()
    {
        float t = Time.time * 1.7f + seed;
        float b = Mathf.Sin(t) * breathe;

        // turn to the player
        float want = 0f;
        if (player != null)
        {
            Vector3 to = player.position - transform.position; to.y = 0f;
            if (to.sqrMagnitude < lookRange * lookRange && to.sqrMagnitude > 0.04f)
            {
                Quaternion rest = (transform.parent != null ? transform.parent.rotation : Quaternion.identity) * body0;
                want = Mathf.Clamp(Vector3.SignedAngle(rest * Vector3.forward, to, Vector3.up), -maxTurn, maxTurn);
            }
        }
        yaw = Mathf.MoveTowards(yaw, want, turnSpeed * Time.deltaTime * Mathf.Clamp01(Mathf.Abs(want - yaw) / 25f + 0.15f));
        transform.localRotation = body0 * Quaternion.Euler(0f, yaw * 0.65f, 0f);

        // the bones' own axes are not the body's, so every offset is turned around the body's axes in world space
        if (spine != null) { spine.localRotation = spine0; spine.rotation = Quaternion.AngleAxis(b, transform.right) * spine.rotation; }
        if (leftArm != null) { leftArm.localRotation = lArm0; leftArm.rotation = Quaternion.AngleAxis(-b * 0.7f, transform.forward) * leftArm.rotation; }
        if (rightArm != null) { rightArm.localRotation = rArm0; rightArm.rotation = Quaternion.AngleAxis(b * 0.7f, transform.forward) * rightArm.rotation; }
        if (head != null)
        {
            // the head does the rest of the turn, around the world's up axis whatever the bone's own axes are
            head.localRotation = head0;
            head.rotation = Quaternion.AngleAxis(yaw * 0.35f + Mathf.Sin(t * 0.37f) * 4f, Vector3.up) * head.rotation;
        }

        if (hop > 0f)
        {
            hop = Mathf.MoveTowards(hop, 0f, Time.deltaTime * 2.6f);
            transform.localPosition = pos0 + Vector3.up * Mathf.Abs(Mathf.Sin(hop * Mathf.PI * 2f)) * 0.22f * hop;
        }
        else if (transform.localPosition != pos0) transform.localPosition = pos0;
    }
}
