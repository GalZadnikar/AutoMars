using UnityEngine;

/// Ballistic flight with tumbling, one bounce, then it settles on the ground and turns itself off.
public class DebrisPiece : MonoBehaviour
{
    public Vector3 velocity;
    public Vector3 spin;          // degrees per second
    public float rest = 0.2f;     // centre height above the ground once settled
    public float gravity = 16f;
    public System.Action<DebrisPiece> landed;
    int bounces;

    void Update() => Step(Time.deltaTime);

    /// Jumps to where it would come to rest (SKIP).
    public void SimulateToRest()
    {
        for (int i = 0; i < 400 && enabled; i++) Step(0.02f);
    }

    void Step(float dt)
    {
        velocity.y -= gravity * dt;
        Vector3 p = transform.position + velocity * dt;
        transform.Rotate(spin * dt, Space.World);
        float ground = CrashFX.GroundY(p, p.y + 1f) + rest;
        if (p.y <= ground && velocity.y < 0f)
        {
            p.y = ground;
            if (bounces == 0 && velocity.y < -3f)
            {
                bounces++;
                velocity = new Vector3(velocity.x * 0.45f, -velocity.y * 0.3f, velocity.z * 0.45f);
                spin *= 0.4f;
                landed?.Invoke(this);
            }
            else
            {
                // lie down: keep the yaw, tip it most of the way flat so it rests on the ground
                Vector3 f = transform.forward; f.y *= 0.25f;
                if (f.sqrMagnitude < 0.01f) f = Vector3.forward;
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(f.normalized, Vector3.up), 0.7f);
                transform.position = p;
                if (bounces == 0) landed?.Invoke(this);
                enabled = false;
                return;
            }
        }
        transform.position = p;
    }
}
