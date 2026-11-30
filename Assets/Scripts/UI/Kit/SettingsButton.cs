using UnityEngine;
using UnityEngine.UI;

/// The gear at the top left of the HUD. Until the settings / pause popup is designed it opens the debug menu
/// (in the editor and development builds; the DEBUG button is on the HUD as well); in a release build it says
/// "SETTINGS COMING SOON".
[RequireComponent(typeof(Button))]
public class SettingsButton : MonoBehaviour
{
    void Awake()
    {
        GetComponent<Button>().onClick.AddListener(Click);
    }

    void Click()
    {
        if (UIState.ModalOpen) return;
        if (!DebugMenu.Toggle()) GameToast.Show("SETTINGS COMING SOON", Color.white);
    }
}
