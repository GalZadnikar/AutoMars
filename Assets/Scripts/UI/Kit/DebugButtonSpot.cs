using UnityEngine;

/// Marks where the DEBUG button goes in the HUD (the UI kit builder puts it under the HP / air box,
/// with the camera distance slider under it). DebugMenu moves its button here every frame.
[RequireComponent(typeof(RectTransform))]
public class DebugButtonSpot : MonoBehaviour
{
    void OnEnable() { DebugMenu.OpenButtonSpot = (RectTransform)transform; }

    void OnDisable()
    {
        if (DebugMenu.OpenButtonSpot == (RectTransform)transform) DebugMenu.OpenButtonSpot = null;
    }
}
