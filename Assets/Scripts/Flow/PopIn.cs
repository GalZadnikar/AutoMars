using UnityEngine;

/// Rises out of the ground with a small overshoot (crash furrow lumps).
public class PopIn : MonoBehaviour
{
    public Vector3 target = Vector3.one;
    public float time = 0.22f;
    float t;

    public void Play(bool instant = false)
    {
        if (instant) { transform.localScale = target; enabled = false; return; }
        t = 0f; enabled = true;
    }

    void Update()
    {
        t += Time.deltaTime / Mathf.Max(0.01f, time);
        float k = t >= 1f ? 1f : 1f + 2.2f * Mathf.Pow(t - 1f, 3f) + 1.2f * Mathf.Pow(t - 1f, 2f);   // ease out with overshoot
        transform.localScale = target * k;
        if (t >= 1f) enabled = false;
    }
}
