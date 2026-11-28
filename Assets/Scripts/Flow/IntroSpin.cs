using UnityEngine;

/// Slow constant rotation for background props in the intro (station, drifting rocks).
public class IntroSpin : MonoBehaviour
{
    [Tooltip("Degrees per second around the local axes")]
    public Vector3 speed = new Vector3(0f, 10f, 0f);

    void Update() => transform.Rotate(speed * Time.deltaTime, Space.Self);
}
