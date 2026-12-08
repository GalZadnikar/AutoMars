using UnityEngine;

/// The sand of this field comes back some seconds after it was all dug away (test scenes).
[RequireComponent(typeof(SandField))]
public class SandRespawn : MonoBehaviour
{
    [Tooltip("Seconds after the field is cleared until the sand is back")]
    public float seconds = 6f;

    SandField field;
    float t;

    void Awake() { field = GetComponent<SandField>(); }

    void Update()
    {
        if (!field.IsCleared) { t = 0f; return; }
        t += Time.deltaTime;
        if (t < seconds) return;
        t = 0f;
        field.Build();
    }
}
