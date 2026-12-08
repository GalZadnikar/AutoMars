using System.Collections.Generic;
using UnityEngine;

/// An air post the player drops while off the pipe: a small lit pocket where the tank refills.
/// Posts are temporary: ExtenderKit folds them up when the player plugs into a base again.
/// (World plan: "extender post". Built as an air pocket, not as a pipe node: PipeTether is untouched.)
public class ExtenderPost : MonoBehaviour
{
    public static readonly List<ExtenderPost> All = new List<ExtenderPost>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); }

    public float radius = 5f;
    public Color color = new Color(0.35f, 0.95f, 1f);

    LineRenderer ring;
    float age;

    /// Is this ground point inside some post's pocket?
    public static bool Pocket(Vector3 p)
    {
        for (int i = 0; i < All.Count; i++)
        {
            var e = All[i];
            if (e == null) continue;
            Vector3 d = p - e.transform.position; d.y = 0f;
            if (d.sqrMagnitude <= e.radius * e.radius) return true;
        }
        return false;
    }

    public static ExtenderPost Place(Vector3 pos, float radius, Material material)
    {
        pos.y = GroundUtil.Height(pos, pos.y);
        var go = new GameObject("Air Post");
        go.transform.position = pos;
        var post = go.AddComponent<ExtenderPost>();
        post.radius = radius;
        post.Build(material);
        OutpostFX.Puff(pos + Vector3.up * 0.3f, 1.6f, Color.Lerp(post.color, Color.white, 0.5f), 12);
        OutpostFX.Sparkle(pos + Vector3.up * 1.2f, post.color, 1.8f, 24);
        return post;
    }

    void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        AirSupply.AirPocketAt = Pocket;
    }

    void OnDisable() { All.Remove(this); }

    void Build(Material material)
    {
        var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(pole.GetComponent<Collider>());
        pole.name = "Pole";
        pole.transform.SetParent(transform, false);
        pole.transform.localPosition = new Vector3(0f, 0.9f, 0f);
        pole.transform.localScale = new Vector3(0.14f, 0.9f, 0.14f);
        var top = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(top.GetComponent<Collider>());
        top.name = "Lamp";
        top.transform.SetParent(transform, false);
        top.transform.localPosition = new Vector3(0f, 1.95f, 0f);
        top.transform.localScale = Vector3.one * 0.42f;
        if (material != null)
        {
            pole.GetComponent<MeshRenderer>().sharedMaterial = material;
            top.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        var lightGo = new GameObject("Light");
        lightGo.transform.SetParent(transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 2.2f, 0f);
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point; l.color = color; l.range = radius + 1f; l.intensity = 5f; l.shadows = LightShadows.None;

        gameObject.AddComponent<FogRevealer>().radius = radius + 0.6f;

        var ringGo = new GameObject("Ring");
        ringGo.transform.SetParent(transform, false);
        ring = ringGo.AddComponent<LineRenderer>();
        ring.useWorldSpace = true;
        ring.loop = true;
        ring.sharedMaterial = Resources.Load<Material>("FX/ParticleSolid");
        ring.startWidth = ring.endWidth = 0.12f;
        ring.startColor = ring.endColor = new Color(color.r, color.g, color.b, 0.85f);
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        const int n = 48;
        ring.positionCount = n;
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            Vector3 p = transform.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
            p.y = GroundUtil.Height(p, transform.position.y) + 0.12f;
            ring.SetPosition(i, p);
        }
    }

    void Update()
    {
        age += Time.deltaTime;
        float s = age < 0.25f ? Mathf.SmoothStep(0.2f, 1f, age / 0.25f) : 1f;
        transform.localScale = new Vector3(1f, s, 1f);
    }

    /// Folds the post up (it goes back into the kit).
    public void FoldUp()
    {
        OutpostFX.Puff(transform.position + Vector3.up * 0.5f, 1.4f, Color.Lerp(color, Color.white, 0.5f), 10);
        Destroy(gameObject);
    }
}
