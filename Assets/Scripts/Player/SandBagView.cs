using UnityEngine;

/// The sand bag on the player's hip: a small sack that swells as it fills up, with sand looking out at the top. Gone
/// once he has the sand gun (that one has its own tank). ToolProgress adds it by itself.
public class SandBagView : MonoBehaviour
{
    [Tooltip("Where it hangs, seen from the player (right, up, forward)")]
    public Vector3 offset = new Vector3(-0.40f, 0.62f, -0.20f);
    [Tooltip("Size of the empty / the full sack")]
    public float emptySize = 0.24f, fullSize = 0.52f;
    public string bone = "Body_Upper";
    public Color cloth = new Color(0.66f, 0.45f, 0.27f), rope = new Color(0.32f, 0.21f, 0.15f), sand = new Color(1f, 0.77f, 0.27f);

    Transform sack, top;
    SuctionGun tank;
    PlayerTools tools;
    float shown, wobble, last;
    Material mCloth, mRope, mSand;

    void Start()
    {
        tools = GetComponent<PlayerTools>();
        tank = tools != null && tools.gun != null ? tools.gun : FindFirstObjectByType<SuctionGun>();
        if (tank == null) { enabled = false; return; }
        Transform on = transform;
        foreach (var t in GetComponentsInChildren<Transform>()) if (t.name == bone) { on = t; break; }
        mCloth = Mat(cloth); mRope = Mat(rope); mSand = Mat(sand);
        sack = new GameObject("Sand Bag").transform;
        sack.SetPositionAndRotation(transform.TransformPoint(offset), transform.rotation * Quaternion.Euler(0f, 0f, 10f));
        Part(PrimitiveType.Sphere, new Vector3(0f, 0f, 0f), new Vector3(1f, 1.05f, 0.86f), mCloth);
        Part(PrimitiveType.Cylinder, new Vector3(0f, 0.44f, 0f), new Vector3(0.62f, 0.05f, 0.54f), mRope);
        Part(PrimitiveType.Cylinder, new Vector3(0f, 0.53f, 0f), new Vector3(0.74f, 0.07f, 0.64f), mCloth);
        top = Part(PrimitiveType.Sphere, new Vector3(0f, 0.55f, 0f), new Vector3(0.62f, 0.3f, 0.54f), mSand);
        sack.SetParent(on, true);
        sack.gameObject.SetActive(false);
    }

    void OnDestroy() { if (mCloth != null) Destroy(mCloth); if (mRope != null) Destroy(mRope); if (mSand != null) Destroy(mSand); }

    static Material Mat(Color c)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", 0.05f);
        return m;
    }

    Transform Part(PrimitiveType type, Vector3 at, Vector3 size, Material m)
    {
        var g = GameObject.CreatePrimitive(type);
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(sack, false);
        g.transform.localPosition = at;
        g.transform.localScale = size;
        g.GetComponent<MeshRenderer>().sharedMaterial = m;
        return g.transform;
    }

    void LateUpdate()
    {
        bool gun = tools != null && tools.sandTool == PlayerTool.Gun;
        float fill = tank.unlimitedCapacity ? Mathf.Clamp01(tank.Stored / 60f) : tank.Fill;
        if (fill > last + 0.002f) wobble = 1f;
        last = fill;
        shown = Mathf.MoveTowards(shown, fill, Time.deltaTime * 1.8f);
        bool on = !gun && tools != null && tools.hasSandTool && shown > 0.01f && !Monowheel.Riding;
        if (sack.gameObject.activeSelf != on) sack.gameObject.SetActive(on);
        if (!on) return;
        wobble = Mathf.MoveTowards(wobble, 0f, Time.deltaTime * 2.5f);
        float s = Mathf.Lerp(emptySize, fullSize, shown), w = Mathf.Sin(Time.time * 26f) * 0.09f * wobble;
        // the bone may be scaled: the sack keeps its size in the world
        Vector3 p = sack.parent.lossyScale;
        sack.localScale = new Vector3(s * (1f + w) / p.x, s * (1f - w) / p.y, s * (1f + w) / p.z);
        top.localPosition = new Vector3(0f, Mathf.Lerp(0.38f, 0.60f, shown), 0f);
    }
}
