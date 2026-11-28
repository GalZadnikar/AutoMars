using System.Collections.Generic;
using UnityEngine;

/// Cheap crash-site dressing for CrashArrival (mobile friendly, no ground rebuild):
///   DirtBurst: mesh-particle clods that fly up, bounce once on the ground and shrink away.
///   Lump:      a small low-poly dirt mound that pops out of the ground and stays (furrow along the skid).
///   Throw:     sends a piece flying (ballistic, tumbling, one bounce), then it lies where it lands.
public static class CrashFX
{
    static Mesh[] lumpMeshes;

    /// Extra ground height (x, z) not in the collider yet (the crash dent before CrashGround.Bake). Null = none.
    public static System.Func<float, float, float> ExtraHeight;

    /// Ground height including the not-yet-baked crash dent.
    public static float GroundY(Vector3 p, float fallback)
    {
        float y = GroundUtil.Height(p, fallback);
        return ExtraHeight != null ? y + ExtraHeight(p.x, p.z) : y;
    }

    /// Low-poly lump, 1 m wide and 1 m high at scale 1, pivot at its base.
    public static Mesh LumpMesh(int variant)
    {
        if (lumpMeshes == null)
        {
            lumpMeshes = new Mesh[4];
            for (int i = 0; i < lumpMeshes.Length; i++) lumpMeshes[i] = BuildLump(i * 7919 + 13);
        }
        return lumpMeshes[Mathf.Abs(variant) % lumpMeshes.Length];
    }

    static Mesh BuildLump(int seed)
    {
        var r = new System.Random(seed);
        float R(float a, float b) => a + (float)r.NextDouble() * (b - a);
        int k = r.Next(5, 8);
        var ring = new Vector3[k]; var mid = new Vector3[k];
        float rot = R(0f, 6.28f);
        for (int j = 0; j < k; j++)
        {
            float a = rot + j * Mathf.PI * 2f / k + R(-0.25f, 0.25f);
            float rad = 0.5f * R(0.75f, 1.1f);
            ring[j] = new Vector3(Mathf.Cos(a) * rad, -0.15f, Mathf.Sin(a) * rad);
            mid[j] = new Vector3(Mathf.Cos(a) * rad * 0.7f, R(0.45f, 0.7f), Mathf.Sin(a) * rad * 0.7f);
        }
        var top = new Vector3(R(-0.12f, 0.12f), R(0.85f, 1f), R(-0.12f, 0.12f));
        var v = new List<Vector3>(); var t = new List<int>();
        void Tri(Vector3 a, Vector3 b, Vector3 c) { t.Add(v.Count); v.Add(a); t.Add(v.Count); v.Add(b); t.Add(v.Count); v.Add(c); }
        for (int j = 0; j < k; j++)
        {
            int n = (j + 1) % k;
            Tri(ring[j], mid[j], mid[n]); Tri(ring[j], mid[n], ring[n]); Tri(mid[j], top, mid[n]);
        }
        var m = new Mesh { name = "CrashLump" };
        m.SetVertices(v); m.SetTriangles(t, 0);
        m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    // ---------------------------------------------------------------- dirt clods (particles)

    /// Clods thrown up from 'pos', leaning towards 'lean' (world direction, can be zero). Destroys itself.
    public static ParticleSystem DirtBurst(Vector3 pos, Vector3 lean, Material mat, int count, float speed, float size)
    {
        if (mat == null || count <= 0) return null;
        var go = new GameObject("Crash Dirt");
        go.transform.position = pos;
        Vector3 dir = (Vector3.up + lean * 0.7f).normalized;
        go.transform.rotation = Quaternion.LookRotation(dir, Mathf.Abs(dir.y) > 0.99f ? Vector3.forward : Vector3.up);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 0.2f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.45f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.35f, size);
        main.startRotation3D = true;
        main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = 1.7f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = count;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 38f;
        shape.radius = 0.7f;

        var rotLife = ps.rotationOverLifetime;
        rotLife.enabled = true;
        rotLife.separateAxes = true;
        rotLife.x = new ParticleSystem.MinMaxCurve(-8f, 8f);
        rotLife.y = new ParticleSystem.MinMaxCurve(-8f, 8f);
        rotLife.z = new ParticleSystem.MinMaxCurve(-8f, 8f);

        var sizeLife = ps.sizeOverLifetime;
        sizeLife.enabled = true;
        sizeLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.75f, 1f), new Keyframe(1f, 0f)));

        // one cheap collision plane at the ground: the clods bounce instead of sinking in
        var plane = new GameObject("Ground Plane").transform;
        plane.SetParent(go.transform, false);
        plane.SetPositionAndRotation(new Vector3(pos.x, GroundY(pos, pos.y) + 0.05f, pos.z), Quaternion.identity);
        var col = ps.collision;
        col.enabled = true;
        col.type = ParticleSystemCollisionType.Planes;
        col.SetPlane(0, plane);
        col.bounce = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
        col.dampen = new ParticleSystem.MinMaxCurve(0.4f, 0.7f);
        col.radiusScale = 0.5f;

        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.Mesh;
        pr.SetMeshes(new[] { LumpMesh(0), LumpMesh(1), LumpMesh(2), LumpMesh(3) });
        pr.sharedMaterial = mat;
        pr.alignment = ParticleSystemRenderSpace.Local;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        ps.Play();
        return ps;
    }

    // ---------------------------------------------------------------- lumps (the ground looks ploughed)

    /// A dirt mound sitting half in the ground. Starts hidden; call PopIn.Play() to make it rise.
    public static PopIn Lump(Transform parent, Vector3 pos, float width, float height, float yaw, Material mat, int variant)
    {
        var go = new GameObject("Crash Lump");
        go.transform.SetParent(parent, true);
        float y = GroundY(pos, pos.y + 2f);
        go.transform.SetPositionAndRotation(new Vector3(pos.x, y - height * 0.12f, pos.z), Quaternion.Euler(0f, yaw, 0f));
        go.AddComponent<MeshFilter>().sharedMesh = LumpMesh(variant);
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var pop = go.AddComponent<PopIn>();
        pop.target = new Vector3(width, height, width * 0.85f);
        go.transform.localScale = Vector3.zero;
        pop.enabled = false;
        return pop;
    }

    /// A copy of a prop, colliders / LODs stripped, scaled so its biggest side is 'size' m, pivot at its centre.
    public static GameObject Prop(GameObject prefab, float size)
    {
        if (prefab == null) return null;
        var holder = new GameObject("Debris");
        var inst = Object.Instantiate(prefab);
        foreach (var c in inst.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
        foreach (var l in inst.GetComponentsInChildren<LODGroup>(true)) Object.Destroy(l);
        var rs = inst.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) { Object.Destroy(inst); Object.Destroy(holder); return null; }
        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        holder.transform.position = b.center;
        inst.transform.SetParent(holder.transform, true);
        float big = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        holder.transform.localScale = Vector3.one * (size / Mathf.Max(0.01f, big));
        return holder;
    }

    /// Sends a piece flying from 'from' with 'velocity'; it tumbles, bounces once and lies where it lands.
    public static DebrisPiece Throw(GameObject piece, Vector3 from, Vector3 velocity, float rest, System.Random rnd)
    {
        if (piece == null) return null;
        piece.transform.position = from;
        piece.transform.rotation = Quaternion.Euler((float)rnd.NextDouble() * 360f, (float)rnd.NextDouble() * 360f, (float)rnd.NextDouble() * 360f);
        var d = piece.AddComponent<DebrisPiece>();
        d.velocity = velocity;
        d.spin = new Vector3((float)rnd.NextDouble() - 0.5f, (float)rnd.NextDouble() - 0.5f, (float)rnd.NextDouble() - 0.5f).normalized * (360f + (float)rnd.NextDouble() * 540f);
        d.rest = rest;
        return d;
    }
}
