using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// Red arrows on the edge of the screen that point at the monsters of an attack he can't see yet: you know which side
/// they come from before they are there. The nearer a monster, the bigger and redder its arrow.
/// AttackDirector adds this to itself.
public class ThreatArrows : MonoBehaviour
{
    const int Most = 7;
    [Tooltip("Distance from the edge of the screen (share of the shorter side)")]
    public float margin = 0.07f;
    public Color near = new Color(1f, 0.2f, 0.14f, 0.95f), far = new Color(1f, 0.5f, 0.2f, 0.6f);

    RectTransform root;
    readonly List<RectTransform> arrows = new List<RectTransform>();
    readonly List<Image> images = new List<Image>();
    readonly List<Health> sorted = new List<Health>();

    void LateUpdate()
    {
        var cam = Camera.main;
        var player = PlayerHealth.Instance;
        int used = 0;
        if (AttackDirector.Attacking && cam != null && player != null && !UIState.Cinematic && !UIState.ModalOpen && Ready())
        {
            sorted.Clear();
            foreach (var h in AttackDirector.Alive) if (h != null && !h.IsDead) sorted.Add(h);
            Vector3 pp = player.transform.position;
            sorted.Sort((a, b) => (a.transform.position - pp).sqrMagnitude.CompareTo((b.transform.position - pp).sqrMagnitude));
            var rect = root.rect;
            float m = Mathf.Min(rect.width, rect.height) * margin;
            foreach (var h in sorted)
            {
                if (used >= Most) break;
                Vector3 v = cam.WorldToViewportPoint(h.AimPoint);
                if (v.z > 0f && v.x > 0.03f && v.x < 0.97f && v.y > 0.03f && v.y < 0.97f) continue;   // he can see it
                // the direction on the ground, turned into a direction on the screen
                Vector3 d = h.transform.position - pp; d.y = 0f;
                float dist = d.magnitude;
                Vector3 local = Quaternion.Inverse(Quaternion.Euler(0f, cam.transform.eulerAngles.y, 0f)) * d.normalized;
                Vector2 dir = new Vector2(local.x, local.z);
                if (dir.sqrMagnitude < 0.001f) continue;
                float hx = rect.width * 0.5f - m, hy = rect.height * 0.5f - m * 1.6f;
                float k = Mathf.Min(hx / Mathf.Max(0.001f, Mathf.Abs(dir.x)), hy / Mathf.Max(0.001f, Mathf.Abs(dir.y)));
                var a = Arrow(used++);
                a.anchoredPosition = dir * k;
                a.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg + 90f);   // the sprite points down
                float close = 1f - Mathf.Clamp01((dist - 7f) / 16f);
                float pulse = 1f + 0.12f * Mathf.Sin(Time.unscaledTime * Mathf.Lerp(5f, 12f, close) + used);
                a.localScale = Vector3.one * Mathf.Lerp(0.75f, 1.25f, close) * pulse;
                images[used - 1].color = Color.Lerp(far, near, close);
            }
        }
        for (int i = used; i < arrows.Count; i++) if (arrows[i].gameObject.activeSelf) arrows[i].gameObject.SetActive(false);
    }

    bool Ready()
    {
        if (root != null) return true;
        var canvas = GameObject.Find("UI Canvas");
        if (canvas == null) return false;
        var go = new GameObject("Threat Arrows", typeof(RectTransform));
        go.layer = 5;
        root = (RectTransform)go.transform;
        root.SetParent(canvas.transform, false);
        root.SetAsFirstSibling();   // under the HUD
        root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
        root.offsetMin = root.offsetMax = Vector2.zero;
        return true;
    }

    RectTransform Arrow(int i)
    {
        while (arrows.Count <= i)
        {
            var go = new GameObject("Arrow", typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(root, false);
            rt.sizeDelta = new Vector2(64f, 52f);
            var im = go.AddComponent<Image>();
            var th = UIKitTheme.Get();
            if (th != null) im.sprite = th.triangleDown;
            im.raycastTarget = false;
            var ol = go.AddComponent<Outline>();
            ol.effectColor = new Color(0.12f, 0.02f, 0.02f, 0.85f);
            ol.effectDistance = new Vector2(3f, -3f);
            arrows.Add(rt);
            images.Add(im);
        }
        if (!arrows[i].gameObject.activeSelf) arrows[i].gameObject.SetActive(true);
        return arrows[i];
    }

    void OnDisable() { if (root != null) Destroy(root.gameObject); root = null; arrows.Clear(); images.Clear(); }
}
