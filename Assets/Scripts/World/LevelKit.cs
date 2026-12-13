using UnityEngine;

/// LEVEL KIT - the level controller of a scene. Select this object: its inspector is the palette of everything
/// that can be put into a level (enemies, spawn spots, rocks, chests, sand, craters, hills, buildings, pickups,
/// the companion robot) and the ground / biome brush. Click a button, then click on the ground to place it.
/// The same palette opens as a window: Tools > AutoMars > Level Kit.
/// New objects are sorted into child groups of this object, so the hierarchy stays tidy.
public class LevelKit : MonoBehaviour
{
    [Tooltip("On = the palette shows only the basics for a first block-out: stone, spider, chest, base, forge (pickaxe), dig shop (shovel), wall block, and the ground / wall / sand brushes. Off = everything")]
    public bool starter = true;
    [Tooltip("New objects are snapped to the ground when they are placed")]
    public bool snapToGround = true;
    [Tooltip("Hold Shift while clicking to keep placing the same thing")]
    public bool keepPlacingWithShift = true;
    [Tooltip("On = the DEBUG, PIPE and FOG buttons are on the screen while playing. Off = a clean screen for play-testing (the settings gear still opens the debug menu)")]
    public bool showDebugButtons = true;

    /// The child group new objects of this category go under (made when needed).
    public Transform Group(string category)
    {
        var t = transform.Find(category);
        if (t != null) return t;
        var go = new GameObject(category);
        go.transform.SetParent(transform, false);
        return go.transform;
    }
}
