using TMPro;
using UnityEngine;

/// Draws an outlined TMP text's letters once more, on top of the whole text, with the font's plain material.
///
/// TMP draws every letter in its own quad, outline included, one after the other, so each letter's outline
/// covers the edge of the letter before it: the letters look cut and squashed together. CSS (the design)
/// draws all the outlines first and all the letters over them. This copy does the same: the text itself still
/// draws letter + outline, and the "Face" copy (made at play time, follows every change of the text) puts
/// the clean letters over every outline.
///
/// UIKit.Apply adds it to the Outline and Button styles; add it by hand to other outlined texts.
[DisallowMultipleComponent]
[RequireComponent(typeof(TMP_Text))]
public class KitTextFace : MonoBehaviour
{
    TMP_Text src, face;
    bool syncing;

    void OnEnable()
    {
        if (!Application.isPlaying) return;
        src = GetComponent<TMP_Text>();
        if (src == null) return;
        if (face == null) Build();
        if (face == null) return;
        face.gameObject.SetActive(true);
        TMPro_EventManager.TEXT_CHANGED_EVENT.Add(OnTextChanged);
        Sync();
    }

    void OnDisable()
    {
        if (!Application.isPlaying) return;
        TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(OnTextChanged);
        if (face != null) face.gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        if (face != null) Destroy(face.gameObject);
    }

    void Build()
    {
        var go = new GameObject("Face", typeof(RectTransform));
        go.layer = gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(transform, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = src.rectTransform.pivot;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        if (src is TextMeshProUGUI)
        {
            var ui = go.AddComponent<TextMeshProUGUI>();
            ui.raycastTarget = false;
            face = ui;
        }
        else if (src is TextMeshPro)
        {
            face = go.AddComponent<TextMeshPro>();
        }
        else
        {
            Destroy(go);
        }
    }

    void OnTextChanged(Object obj)
    {
        if (obj == src) Sync();
    }

    void Sync()
    {
        if (src == null || face == null || syncing) return;
        syncing = true;
        if (face.font != src.font) face.font = src.font;
        var plain = src.font != null ? src.font.material : null;
        if (plain != null && face.fontSharedMaterial != plain) face.fontSharedMaterial = plain;
        face.enableAutoSizing = false;
        face.fontSize = src.fontSize;            // the auto-sized size when the text auto-sizes
        face.fontStyle = src.fontStyle;
        face.alignment = src.alignment;
        face.characterSpacing = src.characterSpacing;
        face.wordSpacing = src.wordSpacing;
        face.lineSpacing = src.lineSpacing;
        face.paragraphSpacing = src.paragraphSpacing;
        face.textWrappingMode = src.textWrappingMode;
        face.overflowMode = src.overflowMode;
        face.richText = src.richText;
        face.margin = src.margin;
        face.maxVisibleCharacters = src.maxVisibleCharacters;
        face.maxVisibleLines = src.maxVisibleLines;
        face.firstVisibleCharacter = src.firstVisibleCharacter;
        face.enableVertexGradient = src.enableVertexGradient;
        face.colorGradient = src.colorGradient;
        face.color = src.color;
        if (src is TextMeshPro s3 && face is TextMeshPro f3)
        {
            f3.sortingLayerID = s3.sortingLayerID;
            f3.sortingOrder = s3.sortingOrder + 1;
        }
        face.text = src.text;
        face.ForceMeshUpdate();
        syncing = false;
    }
}
