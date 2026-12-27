using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// Mobile-style movement: joystick direction is relative to the camera,
/// character turns to face where it moves. WASD/arrows also work in the editor.
[RequireComponent(typeof(CharacterController))]
public class JoystickPlayerController : MonoBehaviour
{
    public Joystick joystick;
    public Transform cameraTransform;

    [Header("Movement")]
    public float moveSpeed = 5f;
    public float turnSpeed = 720f;       // degrees per second
    public float gravity = 20f;
    [Range(0f, 0.5f)] public float deadZone = 0.1f;

    [Header("Legs during a tool animation (digging walk)")]
    [Tooltip("Stride at a very slow walk, as a share of the run stride (the Legs layer's weight). Lower = shorter steps")]
    [Range(0f, 1f)] public float slowStride = 0.65f;
    [Tooltip("Step rate at a very slow walk (Run clip speed; the normal run plays at 1.5)")]
    public float slowStepRate = 0.75f;

    /// Multiplies moveSpeed; other systems set it (e.g. the suction gun slows you while sucking). 1 = normal.
    [System.NonSerialized] public float speedMultiplier = 1f;
    /// A second multiplier for the tool in the hands (the shovel walks slowly while digging). 1 = normal.
    [System.NonSerialized] public float toolSpeedMultiplier = 1f;
    /// Shooting on the move (PlayerWeapon): slower steps, and he faces the enemy instead of the way he walks. Zero = off.
    [System.NonSerialized] public float weaponSpeedMultiplier = 1f;
    /// A burst of speed (running out of the cave with the core). 1 = normal.
    [System.NonSerialized] public float rushMultiplier = 1f;
    [System.NonSerialized] public Vector3 faceDirection;
    /// Set from code to steer the player without a joystick (automated tests). Zero = off.
    [System.NonSerialized] public Vector2 scriptedInput;
    /// Keeps the run animation off while another animation plays during movement (digging into sand with the shovel).
    [System.NonSerialized] public bool suppressRunAnim;

    CharacterController controller;
    Animator anim;
    float verticalVelocity;
    Vector3 pushVelocity;

    /// Shoves the player (an enemy's blow). velocity in m/s on the ground plane; it fades out in a fraction of a second.
    public void Push(Vector3 velocity)
    {
        velocity.y = 0f;
        pushVelocity = velocity;
    }
    static readonly int AnimationPar = Animator.StringToHash("AnimationPar");
    static readonly int LegSpeedId = Animator.StringToHash("LegSpeed");

    // "Legs" Animator layer (feet only, plays Run): blended in while another animation holds the body during movement
    // (digging forward with the shovel), so the feet keep stepping instead of sliding.
    int legsLayer = -1;
    bool hasLegSpeed;
    float legsWeight, legsSpeed, legsNow, legsWindow;
    Vector3 legsLastPos;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        anim = GetComponentInChildren<Animator>();
        if (anim != null && anim.runtimeAnimatorController != null)
        {
            legsLayer = anim.GetLayerIndex("Legs");
            foreach (var p in anim.parameters)
                if (p.nameHash == LegSpeedId) hasLegSpeed = true;
        }
        if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
    }

    /// Joystick / keys this frame, even while movement is blocked (the leech's struggle option reads it).
    public Vector2 RawInput { get; private set; }

    Vector2 ReadInput()
    {
        RawInput = ReadRaw();
        if (UIState.ModalOpen || UIState.BuildMode || UIState.Cinematic || PlayerHealth.KnockedOut || EnemyLeech.PlayerHeld) return Vector2.zero;   // popup open / build mode (joystick moves the blueprint) / held by a leech: don't move
        return RawInput;
    }

    Vector2 ReadRaw()
    {
        Vector2 input = joystick != null ? joystick.Direction : Vector2.zero;
        if (scriptedInput.sqrMagnitude > 0.0001f) input = scriptedInput;
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (input.sqrMagnitude < 0.0001f && kb != null)
        {
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) input.y += 1;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) input.y -= 1;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) input.x += 1;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) input.x -= 1;
        }
#endif
        return Vector2.ClampMagnitude(input, 1f);
    }

    void Update()
    {
        Vector2 input = ReadInput();
        if (EnemyLeech.PlayerHeld || PipeRider.Riding || Monowheel.Riding)
        {
            // a leech holds (and moves) the player, or he rides a pipe (PipeRider moves him) or a monowheel (Monowheel
            // drives it with this joystick and carries him); the CharacterController is off meanwhile
            verticalVelocity = 0f;
            if (anim != null) anim.SetInteger(AnimationPar, 0);
            return;
        }
        bool moving = input.magnitude > deadZone;

        // Camera-relative direction on the ground plane
        Vector3 fwd = Vector3.forward, right = Vector3.right;
        if (cameraTransform != null)
        {
            fwd = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
            right = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
        }
        Vector3 move = (fwd * input.y + right * input.x);

        if (moving)
        {
            Quaternion target = Quaternion.LookRotation(faceDirection.sqrMagnitude > 0.01f ? faceDirection : move.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * Time.deltaTime);
        }

        if (controller.isGrounded && verticalVelocity < 0) verticalVelocity = -2f;
        verticalVelocity -= gravity * Time.deltaTime;

        Vector3 velocity = move * moveSpeed * speedMultiplier * toolSpeedMultiplier * weaponSpeedMultiplier * rushMultiplier;
        if (pushVelocity.sqrMagnitude > 0.0001f)
        {
            velocity += pushVelocity;
            pushVelocity = Vector3.MoveTowards(pushVelocity, Vector3.zero, 22f * Time.deltaTime);
        }
        velocity.y = verticalVelocity;
        if (PipeTether.Instance != null) velocity = PipeTether.Instance.ConstrainVelocity(transform.position, velocity, Time.deltaTime);   // pipe to the base: can't walk past its end
        if (controller.enabled) controller.Move(velocity * Time.deltaTime);

        if (anim != null) anim.SetInteger(AnimationPar, moving && !suppressRunAnim ? 1 : 0);

        if (anim != null && legsLayer >= 0)
        {
            // only as much as he really moves: pushing against sand he can't enter keeps the feet planted
            // measured from where he really got to since the last frame (not controller.velocity: SandBlocker pushes him
            // back out of sand he can't enter, and the feet would run on the spot)
            // over 0.1 s windows, so that jitter adds up to nothing
            legsWindow += Time.deltaTime;
            if (legsWindow >= 0.1f)
            {
                Vector3 moved = transform.position - legsLastPos; moved.y = 0f;
                legsNow = Mathf.Min(moved.magnitude / legsWindow, moveSpeed * 1.5f);
                legsLastPos = transform.position;
                legsWindow = 0f;
            }
            legsSpeed = Mathf.Lerp(legsSpeed, legsNow, 1f - Mathf.Exp(-12f * Time.deltaTime));
            float speed = legsSpeed;
            float share = Mathf.Clamp01(speed / Mathf.Max(0.1f, moveSpeed));
            // slow digging walk = shorter and slower steps (a full run stride at 1 m/s would slide)
            float want = moving && suppressRunAnim ? Mathf.InverseLerp(0.05f, 0.35f, speed) * Mathf.Lerp(slowStride, 1f, share) : 0f;
            legsWeight = Mathf.MoveTowards(legsWeight, want, Time.deltaTime * 8f);
            anim.SetLayerWeight(legsLayer, legsWeight);
            // step rate follows the real speed
            if (hasLegSpeed) anim.SetFloat(LegSpeedId, Mathf.Lerp(slowStepRate, 1.5f, share));
        }
    }
}
