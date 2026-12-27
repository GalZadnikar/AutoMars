using TMPro;
using UnityEngine;

/// Fonts, materials and sprites of the game UI kit (design V4, "SurvivalClean + casual layer").
/// One asset in a Resources folder (UIKitTheme), made by Tools > AutoMars > UI Kit > Apply V4 Design.
/// Runtime-built UI (goal banner, toasts, air bar, world labels ...) reads its look from here, so it matches the HUD.
[CreateAssetMenu(fileName = "UIKitTheme", menuName = "AutoMars/UI Kit Theme")]
public class UIKitTheme : ScriptableObject
{
    [Header("Fonts")]
    [Tooltip("Lilita One: numbers, titles, buttons")]
    public TMP_FontAsset lilita;
    [Tooltip("Thick dark outline + drop, for text up to ~16 px in the design (tools, weapons, popups)")]
    public Material lilitaOutline;
    [Tooltip("The same outline, thinner, for big titles and buttons")]
    public Material lilitaOutlineBig;
    [Tooltip("Soft dark shadow, for the flat top bar")]
    public Material lilitaShadow;
    [Tooltip("Translucent dark outline, for text on the coloured buttons")]
    public Material lilitaButton;
    [Tooltip("Rubik: body text")]
    public TMP_FontAsset rubik;

    [Header("Shapes (white, 9-sliced; tint with the Image colour)")]
    public Sprite round3, round8, round9, round10, round12, round16, pill, rbar;
    public Sprite ring10Thin, ring10, ring10Thick, ring16, ring9, selRing, glow10;
    public Sprite solidCard, circle, circleRing, softDot, badgeUp, closeX, hex, triangleDown, bandFade, vGradient, vignette;
    public Sprite bubble, bubbleTail;

    [Header("V5")]
    [Tooltip("Rectangular tool card (4 px corners), its yellow in-hand ring and glow")]
    public Sprite solidCard4, selRing4, glow4, round4;
    [Tooltip("Goal card: dark outline + steel-blue rim (the fill is a separate tinted image)")]
    public Sprite goalRim;
    [Tooltip("Goal bar fills (vertical gradients)")]
    public Sprite barBlue, barGreen;

    [Header("Pack sprites")]
    public Sprite btnGreen, btnBlue, btnOrange, btnGray, btnRed;
    public Sprite tagRed, tagOrange, tagSky, tagGreen, tagBlue;
    public Sprite toastRed, toastOrange, toastBlue;
    public Sprite minimapFrame;
    public Sprite[] minimapDeco;
    public Sprite joystickRing, joystickKnob, tutorialCircle;

    [Header("Icons")]
    public Sprite coin, gem, sand, stone, brick, heart, air, bullet, emptyGun, statArrow;
    public Sprite scrap, metal;
    public Sprite settings, building, rocket, exclaim, baseIcon;

    static UIKitTheme cached;
    static bool looked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { cached = null; looked = false; }

    /// The theme in Resources, or null when the kit has not been made yet (callers fall back to their old look).
    public static UIKitTheme Get()
    {
        if (cached != null) return cached;
        if (looked && !Application.isEditor) return null;
        looked = true;
        cached = Resources.Load<UIKitTheme>("UIKitTheme");
        return cached;
    }

    /// The picture of a material (coins, sand, metal ...).
    public Sprite Of(ResourceKind k)
    {
        switch (k)
        {
            case ResourceKind.Coins: return coin;
            case ResourceKind.Gems: return gem;
            case ResourceKind.Sand: return sand;
            case ResourceKind.Bricks: return brick;
            case ResourceKind.Scrap: return scrap != null ? scrap : stone;
            case ResourceKind.Metal: return metal != null ? metal : stone;
            default: return stone;
        }
    }
}
