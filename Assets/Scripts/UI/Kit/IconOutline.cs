using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// The V4 black outline around an icon: the graphic is drawn 8 more times, shifted around itself, in the outline colour
/// (the same as the design's 4 x drop-shadow filter). Works on any sprite, nothing is baked.
[AddComponentMenu("UI/Effects/Icon Outline (8 way)")]
public class IconOutline : BaseMeshEffect
{
    public Color color = Color.black;
    [Tooltip("Thickness in canvas units")]
    public float distance = 4f;

    static readonly List<UIVertex> src = new List<UIVertex>();
    static readonly List<UIVertex> dst = new List<UIVertex>();
    static readonly Vector2[] dirs =
    {
        new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(0f, 1f), new Vector2(0f, -1f),
        new Vector2(0.7071f, 0.7071f), new Vector2(-0.7071f, 0.7071f), new Vector2(0.7071f, -0.7071f), new Vector2(-0.7071f, -0.7071f),
    };

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive() || distance <= 0f) return;
        src.Clear();
        vh.GetUIVertexStream(src);
        int n = src.Count;
        if (n == 0) return;
        dst.Clear();
        if (dst.Capacity < n * 9) dst.Capacity = n * 9;
        Color32 c = color;
        for (int d = 0; d < dirs.Length; d++)
        {
            Vector3 off = dirs[d] * distance;
            for (int i = 0; i < n; i++)
            {
                var v = src[i];
                v.position += off;
                var vc = c;
                vc.a = (byte)(c.a * v.color.a / 255);
                v.color = vc;
                dst.Add(v);
            }
        }
        dst.AddRange(src);
        vh.Clear();
        vh.AddUIVertexTriangleStream(dst);
    }

#if UNITY_EDITOR
    protected override void OnValidate()
    {
        base.OnValidate();
        if (graphic != null) graphic.SetVerticesDirty();
    }
#endif
}
