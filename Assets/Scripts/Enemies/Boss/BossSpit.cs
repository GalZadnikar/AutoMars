using System.Collections.Generic;
using UnityEngine;

/// One acid blob of a boss (or of a spitter, see EnemySpider > Spit). The marker (a green circle) appears on the ground at once and fills up; the blob leaves
/// the boss's mouth so that it lands exactly when the marker is full: it hurts everything in the circle and leaves a
/// puddle that hurts a little every half second for a while.
public class BossSpit : MonoBehaviour
{
    static readonly List<BossSpit> live = new List<BossSpit>();
    static Material blobMat, trailMat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { live.Clear(); blobMat = null; trailMat = null; }

    Component owner;
    System.Func<Vector3> mouth;
    GameObject source;
    Vector3 from, to;
    float t, windUp, flight, radius, damage, puddleTime, puddleDps, puddleT, tickT;
    Color color;
    BossTelegraph marker, puddle;
    Transform blob;
    bool launched, landed;

    public static int LiveCount => live.Count;

    /// A blob at `target` that lands in `windUp` seconds; it is in the air for the last `flight` of them.
    public static BossSpit Launch(EnemyBoss owner, Vector3 target, float windUp, float flight, float radius, float damage,
                                  float puddleTime, float puddleDps, Color color)
        => Launch(owner, () => owner.Mouth, target, windUp, flight, radius, damage, puddleTime, puddleDps, color);

    /// The same for anything with a mouth.
    public static BossSpit Launch(Component owner, System.Func<Vector3> mouth, Vector3 target, float windUp, float flight, float radius, float damage,
                                  float puddleTime, float puddleDps, Color color)
    {
        var go = new GameObject("Boss Spit");
        var s = go.AddComponent<BossSpit>();
        target.y = GroundUtil.Height(target, target.y);
        s.owner = owner;
        s.mouth = mouth;
        s.source = owner != null ? owner.gameObject : null;
        s.to = target;
        s.windUp = Mathf.Max(0.2f, windUp);
        s.flight = Mathf.Clamp(flight, 0.1f, s.windUp);
        s.radius = radius;
        s.damage = damage;
        s.puddleTime = puddleTime;
        s.puddleDps = puddleDps;
        s.color = color;
        s.marker = BossTelegraph.Disc(owner, target, radius, color);
        live.Add(s);
        return s;
    }

    /// Removes every blob, marker and puddle of this boss.
    public static void CancelAll(Object owner)
    {
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var s = live[i];
            if (s != null && ReferenceEquals(s.owner, owner)) s.Cancel();
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (!landed)
        {
            t += dt;
            if (marker != null) marker.progress = Mathf.Clamp01(t / windUp);
            if (!launched && t >= windUp - flight)
            {
                if (owner == null) { Cancel(); return; }
                launched = true;
                from = mouth();
                blob = MakeBlob(from);
            }
            if (blob != null)
            {
                float k = Mathf.Clamp01((t - (windUp - flight)) / flight);
                float arc = Mathf.Max(1.5f, Vector3.Distance(from, to) * 0.3f);
                blob.position = Vector3.Lerp(from, to, k) + Vector3.up * (arc * 4f * k * (1f - k));
            }
            if (t >= windUp) Land();
            return;
        }

        // the puddle
        puddleT -= dt;
        tickT -= dt;
        if (tickT <= 0f && puddleDps > 0f)
        {
            tickT = 0.5f;
            EnemyBoss.HurtPuddle(source, to, radius * 0.75f, puddleDps * 0.5f, 0.5f);
        }
        if (puddleT <= 0f)
        {
            if (puddle != null) puddle.Cancel();
            Destroy(gameObject);
        }
    }

    void Land()
    {
        landed = true;
        if (blob != null) Destroy(blob.gameObject);
        if (marker != null) marker.Hit();
        CombatFX.Hit(to + Vector3.up * 0.3f, Vector3.up, color, 1.7f);
        EnemyBoss.HurtCircle(source, to, radius, damage, 4f, 0.25f, true);
        if (puddleTime > 0f)
        {
            puddle = BossTelegraph.Puddle(owner, to, radius * 0.8f, Color.Lerp(color, Color.black, 0.15f));
            puddleT = puddleTime;
            tickT = 0.6f;
        }
        else Destroy(gameObject);
    }

    public void Cancel()
    {
        if (marker != null) marker.Cancel();
        if (puddle != null) puddle.Cancel();
        if (blob != null) Destroy(blob.gameObject);
        Destroy(gameObject);
    }

    void OnDestroy()
    {
        live.Remove(this);
        if (blob != null) Destroy(blob.gameObject);
    }

    Transform MakeBlob(Vector3 pos)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "Acid Blob";
        Destroy(go.GetComponent<Collider>());
        go.transform.position = pos;
        go.transform.localScale = Vector3.one * 0.55f;
        var r = go.GetComponent<MeshRenderer>();
        if (blobMat == null)
        {
            blobMat = Resources.Load<Material>("BossFX/Boss Acid");
            if (blobMat == null) { blobMat = new Material(Shader.Find("Universal Render Pipeline/Unlit")); blobMat.SetColor("_BaseColor", color); }
        }
        r.sharedMaterial = blobMat;
        if (!(owner is EnemyBoss))
        {
            // a small spitter has its own colour of goo
            var b = new MaterialPropertyBlock();
            b.SetColor("_BaseColor", color);
            r.SetPropertyBlock(b);
            go.transform.localScale = Vector3.one * 0.42f;
        }
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var tr = go.AddComponent<TrailRenderer>();
        if (trailMat == null)
        {
            trailMat = Resources.Load<Material>("BossFX/Boss Telegraph");
            if (trailMat == null) trailMat = new Material(Shader.Find("Sprites/Default"));
        }
        tr.sharedMaterial = trailMat;
        tr.time = 0.25f;
        tr.startWidth = 0.4f;
        tr.endWidth = 0f;
        Color c0 = color; c0.a = 0.85f;
        Color c1 = color; c1.a = 0f;
        tr.startColor = c0;
        tr.endColor = c1;
        tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }
}
