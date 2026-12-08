using System.Collections.Generic;
using UnityEngine;

/// GROUND LOOK - one whole look for the ground, as an asset you can swap on the Biome Map (field 'Look').
/// It does not move or resize anything and never changes the height of the ground (dunes stay dunes, so nothing
/// placed on them floats): the same painted areas and zones are drawn with other colours and shading.
///   One Ground on  = every area and zone is drawn with 'Ground' (one colour, one roughness everywhere),
///                    except the biomes listed under Keep and the ones replaced under Swaps.
///   One Ground off = areas keep their own biomes (the look with a colour per area); Swaps still apply.
/// Create with: right-click in the Project window > Create > Biome Prototype > Ground Look.
[CreateAssetMenu(menuName = "Biome Prototype/Ground Look", fileName = "Ground Look")]
public class GroundLook : ScriptableObject
{
    [System.Serializable]
    public struct Swap
    {
        public BiomeDef from;
        public BiomeDef to;
    }

    [TextArea] public string note;

    [Header("Ground")]
    [Tooltip("On = the whole map uses the biome below")]
    public bool oneGround = true;
    [Tooltip("The ground of this look: its colours, smoothness (rough or smooth), loose rocks and cliff colours")]
    public BiomeDef ground;
    [Tooltip("Biomes that keep their own look even with One Ground on (e.g. the packed sand at the base, the riverbed)")]
    public List<BiomeDef> keep = new List<BiomeDef>();
    [Tooltip("Draw biome 'From' as biome 'To' in this look")]
    public List<Swap> swaps = new List<Swap>();

    [Header("Walls")]
    [Tooltip("Cliff blocks on the ground (walls of zones with Block Walls on, the outer rim). Off = all walls are the natural folded ones")]
    public bool cliffBlocks = true;

    /// The biome that is drawn where 'b' is painted.
    public BiomeDef Resolve(BiomeDef b)
    {
        if (b != null)
            for (int i = 0; i < swaps.Count; i++)
                if (swaps[i].from == b && swaps[i].to != null) return swaps[i].to;
        if (!oneGround || ground == null) return b;
        if (b != null && keep.Contains(b)) return b;
        return ground;
    }

#if UNITY_EDITOR
    void OnValidate() => BiomeZone.NotifyChanged();
#endif
}
