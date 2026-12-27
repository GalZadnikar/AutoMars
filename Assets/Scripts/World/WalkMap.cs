using System.Collections.Generic;
using UnityEngine;

/// WALK MAP - the way round the rocks. It knows which spots of the ground can be walked on (no rock wall, no deep sand,
/// no building, no steep slope) and keeps a "this way to the player" map around him, so monsters that hunt him come
/// round the corner instead of pushing against a wall. It makes itself when it is first asked and looks at the ground
/// bit by bit, so nothing has to be baked or set up; change the level as you like.
/// The yellow trail uses it too (Trail): the way from the player to his goal, round the rocks, through sand he can dig.
public class WalkMap : MonoBehaviour
{
    const int Size = 256, Mask = Size - 1;     // the grid wraps round: only the part near the player is kept
    const int Reach = 40;                      // cells around the player the way is known for (1 cell = 1 m)
    const int LooksPerFrame = 260;             // spots looked at per frame at most
    const float Refresh = 0.3f;

    static WalkMap instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; }

    static WalkMap Get()
    {
        if (instance == null && Application.isPlaying) instance = new GameObject("Walk Map").AddComponent<WalkMap>();
        return instance;
    }

    // what is known about a spot
    readonly int[] keyX = new int[Size * Size], keyZ = new int[Size * Size];
    readonly byte[] state = new byte[Size * Size];      // 0 = not looked at, 1 = free, 2 = blocked, 3 = sand he can dig away, 4 = sand too hard for his tool
    readonly float[] lookedAt = new float[Size * Size];
    // the way to the player: steps from here, per cell of the window around him
    const int W = Reach * 2 + 1;
    readonly int[] cost = new int[W * W];
    int[] costNext = new int[W * W];
    readonly Queue<int> open = new Queue<int>();
    int originX, originZ;
    bool ready;
    float nextAt, wantedUntil;
    int looks, budget = LooksPerFrame;
    BlockoutWalls[] walls = new BlockoutWalls[0];
    float wallsAt = -99f;
    static readonly Collider[] touch = new Collider[12];

    // ------------------------------------------------------------------ asking

    /// Which way to walk from here to get to the player. False = no way is known (yet).
    public static bool Way(Vector3 from, out Vector3 dir)
    {
        dir = Vector3.zero;
        var m = Get();
        if (m == null) return false;
        m.wantedUntil = Time.time + 2f;
        return m.ready && m.Step(from, out dir);
    }

    /// Nothing stands between the two points (at walking height).
    public static bool FreeLine(Vector3 a, Vector3 b)
    {
        var m = Get();
        if (m == null) return true;
        m.wantedUntil = Time.time + 2f;
        Vector3 d = b - a; d.y = 0f;
        float len = d.magnitude;
        int n = Mathf.CeilToInt(len / 0.7f);
        for (int i = 1; i <= n; i++)
        {
            Vector3 p = a + d * (i / (float)Mathf.Max(1, n));
            if (!m.Free(Cell(p.x), Cell(p.z), true)) return false;
        }
        return true;
    }

    /// Can somebody stand here?
    public static bool IsFree(Vector3 p)
    {
        var m = Get();
        return m == null || m.Free(Cell(p.x), Cell(p.z), true);
    }

    /// The way to the player is known now (it is worked out a moment after somebody asks for the first time).
    public static bool Ready => instance != null && instance.ready;

    /// Steps to the player from here (-1 = no way known).
    public static int Distance(Vector3 from)
    {
        var m = Get();
        if (m == null) return -1;
        m.wantedUntil = Time.time + 2f;
        if (!m.ready) return -1;
        int c = m.CostAt(Cell(from.x), Cell(from.z));
        return c == int.MaxValue ? -1 : c / 5;
    }

    /// A spot monsters can come from: they can walk to the player from there, it is between min and max metres away and
    /// out of the picture. Prefers the side `towards` points to (zero = any side).
    public static bool FindSpawn(float min, float max, Vector3 towards, out Vector3 spot)
    {
        spot = Vector3.zero;
        var m = Get();
        var player = PlayerHealth.Instance;
        if (m == null || player == null) return false;
        m.wantedUntil = Time.time + 2f;
        if (!m.ready) return false;
        Vector3 pp = player.transform.position;
        var cam = Camera.main;
        float bestScore = float.MinValue;
        for (int i = 0; i < 90; i++)
        {
            float a = Random.value * Mathf.PI * 2f, r = Random.Range(min, max);
            Vector3 p = pp + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            int c = m.CostAt(Cell(p.x), Cell(p.z));
            if (c == int.MaxValue || c / 5 > max * 2.2f) continue;
            p.y = GroundUtil.Height(p, pp.y);
            float score = Random.value;
            if (cam != null)
            {
                Vector3 v = cam.WorldToViewportPoint(p + Vector3.up * 0.5f);
                bool onScreen = v.z > 0f && v.x > -0.05f && v.x < 1.05f && v.y > -0.05f && v.y < 1.05f;
                var fog = FogOfWar.Instance;
                if (onScreen && (fog == null || fog.IsVisible(p))) score -= 4f;
                else if (onScreen) score -= 1f;
            }
            if (towards.sqrMagnitude > 0.01f) score += Vector3.Dot((p - pp).normalized, towards.normalized) * 1.6f;
            if (score > bestScore) { bestScore = score; spot = p; }
        }
        return bestScore > -3.5f;
    }

    // ------------------------------------------------------------------ the way

    static int Cell(float v) => Mathf.FloorToInt(v);

    void Update()
    {
        var player = PlayerHealth.Instance;
        if (player == null) return;
        looks = 0;
        if (Time.time < trailUntil) TrailStep(player.transform.position);
        if (Time.time > wantedUntil || Time.time < nextAt) return;
        bool all = Flood(player.transform.position);
        nextAt = Time.time + (all ? Refresh : 0f);   // still looking at new ground: go on next frame
    }

    // ------------------------------------------------------------------ the way for the yellow trail

    const int VisitsPerFrame = 1600;           // cells worked through per frame at most
    const int TrailLooks = 110;                // new spots looked at per frame at most for the trail
    int[] tCost;
    byte[] tState;                             // what every cell of the window is, taken when a new way is started
    readonly Queue<int> tOpen = new Queue<int>();
    readonly List<Vector3> tPath = new List<Vector3>(), tCells = new List<Vector3>();
    readonly List<bool> tSand = new List<bool>();
    Vector3 tTarget, tDone;                    // where the trail is wanted to, and where the finished way leads to
    float tRadius, trailUntil, tNextAt;
    int tox, toz, tVersion, tScan, tFirst, tPower = -1, tStage;     // stage: 0 = waits, 1 = looks at the ground, 2 = finds the way
    bool tHas;

    /// The way from the player to `target` as corner points on the ground (y = 0): round the rocks, through sand only where
    /// it is shorter and his tool can dig it, and not along the walls if there is room. Ask every frame; it is worked out
    /// bit by bit. `version` changes when there is a new way. False = none is known (yet): draw a straight line.
    public static bool Trail(Vector3 target, float radius, List<Vector3> way, ref int version)
    {
        var m = Get();
        if (m == null) return false;
        m.trailUntil = Time.time + 1f;
        target.y = 0f;
        if ((target - m.tTarget).sqrMagnitude > 1f) { m.tTarget = target; m.tNextAt = 0f; m.tStage = 0; }
        m.tRadius = radius;
        if (!m.tHas || (target - m.tDone).sqrMagnitude > 2.5f) return false;
        if (version != m.tVersion) { version = m.tVersion; way.Clear(); way.AddRange(m.tPath); }
        return way.Count > 1;
    }

    static bool Shut(int s) => s == 2 || s == 4;

    /// What a cell is in the snapshot (outside of it: shut).
    int Snap(int cx, int cz)
    {
        cx -= tox; cz -= toz;
        return cx < 0 || cz < 0 || cx >= W || cz >= W ? 2 : tState[cz * W + cx];
    }

    void TrailStep(Vector3 me)
    {
        me.y = 0f;
        budget = TrailLooks;
        if (tStage == 0 && Time.time >= tNextAt)
        {
            // nothing in between: a straight line will do
            Vector3 to = tTarget - me;
            float len = to.magnitude;
            if (len < tRadius + 1.5f || (len < Reach && Wide(me, tTarget - to / len * Mathf.Min(tRadius, len * 0.5f), 0, false)))
            {
                tPath.Clear(); tPath.Add(me); tPath.Add(tTarget);
                Finish(0.35f);
            }
            else
            {
                if (tCost == null) { tCost = new int[W * W]; tState = new byte[W * W]; }
                tox = Cell(me.x) - Reach; toz = Cell(me.z) - Reach;
                tScan = 0;
                tFirst = Random.Range(0, W * W);
                tStage = 1;
                if (SandField.ToolPower != tPower)
                {
                    // a better (or no) shovel: the hard sand has to be asked again
                    tPower = SandField.ToolPower;
                    for (int i = 0; i < state.Length; i++) if (state[i] >= 3) lookedAt[i] = -99f;
                }
            }
        }
        if (tStage == 1)
        {
            // (it starts somewhere else every time, so that every part gets looked at again, not only the first rows)
            for (; tScan < tState.Length; tScan++)
            {
                int i = tScan + tFirst; if (i >= tState.Length) i -= tState.Length;
                int x = i % W, z = i / W;
                sandAge = Mathf.Abs(x - Reach) < 12 && Mathf.Abs(z - Reach) < 12 ? SandAge : 7f;   // he digs near himself
                int s = Look(tox + x, toz + z, false);
                if (s == 0) break;   // enough new ground for this frame
                tState[i] = (byte)s;
            }
            sandAge = SandAge;
            if (tScan >= tState.Length)
            {
                for (int i = 0; i < tCost.Length; i++) tCost[i] = int.MaxValue;
                tOpen.Clear();
                tCost[Reach * W + Reach] = 0;
                tOpen.Enqueue(Reach * W + Reach);
                tStage = 2;
            }
        }
        else if (tStage == 2)
        {
            Spread(VisitsPerFrame);
            if (tOpen.Count == 0)
            {
                TraceBack(me);
                tStage = 0;
                Finish(0.45f);
            }
        }
        budget = LooksPerFrame;
    }

    /// Fills the cost map of the trail: 5 a metre, 7 across, more next to a wall, five times as much through sand.
    void Spread(int left)
    {
        const int Edge = W - 1;
        while (tOpen.Count > 0 && left-- > 0)
        {
            int i = tOpen.Dequeue();
            int x = i % W, z = i / W, here = tCost[i];
            if (x == 0 || z == 0 || x == Edge || z == Edge) continue;   // (the way ends at the rim of the window)
            bool e = Shut(tState[i + 1]), w = Shut(tState[i - 1]), n = Shut(tState[i + W]), s = Shut(tState[i - W]);
            int tight = ((e ? 1 : 0) + (w ? 1 : 0) + (n ? 1 : 0) + (s ? 1 : 0)) * 3;
            if (!e) Touch(i + 1, here + tight, 5);
            if (!w) Touch(i - 1, here + tight, 5);
            if (!n) Touch(i + W, here + tight, 5);
            if (!s) Touch(i - W, here + tight, 5);
            // no cutting across a corner
            if (!e && !n) Touch(i + W + 1, here + tight, 7);
            if (!w && !n) Touch(i + W - 1, here + tight, 7);
            if (!e && !s) Touch(i - W + 1, here + tight, 7);
            if (!w && !s) Touch(i - W - 1, here + tight, 7);
        }
    }

    void Touch(int to, int cost, int step)
    {
        byte s = tState[to];
        if (Shut(s)) return;
        cost += s == 3 ? step * 5 : step;
        if (cost >= tCost[to]) return;
        tCost[to] = cost;
        tOpen.Enqueue(to);
    }

    void Finish(float again)
    {
        tHas = tPath.Count > 1;
        tDone = tTarget;
        tVersion++;
        tNextAt = Time.time + again;
    }

    /// From the cell nearest to the target back to the player, then only the corners of it.
    void TraceBack(Vector3 me)
    {
        tPath.Clear();
        // a cell right at the target, whatever it costs to get there; else the one that brings him nearest
        float at = tRadius + 1.6f, best = float.MaxValue;
        bool inside = Mathf.Abs(Cell(tTarget.x) - tox - Reach) < Reach && Mathf.Abs(Cell(tTarget.z) - toz - Reach) < Reach;
        int end = -1;
        for (int pass = 0; pass < 2 && end < 0; pass++)
            for (int i = 0; i < tCost.Length; i++)
            {
                if (tCost[i] == int.MaxValue) continue;
                float dx = tox + i % W + 0.5f - tTarget.x, dz = toz + i / W + 0.5f - tTarget.z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (pass == 0 && d > at) continue;
                float score = tCost[i] + d * (pass == 0 ? 6f : inside ? 20f : 10f);
                if (score < best) { best = score; end = i; }
            }
        if (end < 0) return;
        tCells.Clear(); tSand.Clear();
        for (int guard = 0; guard < W * 6; guard++)
        {
            int x = end % W, z = end / W, here = tCost[end], next = -1, low = here;
            tCells.Add(new Vector3(tox + x + 0.5f, 0f, toz + z + 0.5f));
            tSand.Add(tState[end] == 3);
            if (here == 0) break;
            for (int k = 0; k < 8; k++)
            {
                int nx = x + Dx[k], nz = z + Dz[k];
                if (nx < 0 || nz < 0 || nx >= W || nz >= W) continue;
                int c = tCost[nz * W + nx];
                if (c >= low) continue;
                if (k >= 4 && (Shut(tState[z * W + nx]) || Shut(tState[nz * W + x]))) continue;
                low = c; next = nz * W + nx;
            }
            if (next < 0) break;
            end = next;
        }
        tCells.Reverse(); tSand.Reverse();
        // pull it straight: from each corner to the furthest cell he can walk to in a straight line
        tPath.Add(me);
        int from = 0;
        while (from < tCells.Count - 1)
        {
            int to = from + 1, sand = 0, miss = 0;
            for (int i = from + 1; i < tCells.Count && i < from + 26; i++)
            {
                if (tSand[i]) sand++;
                if (Wide(tPath[tPath.Count - 1], tCells[i], sand, true)) { to = i; miss = 0; }
                else if (++miss > 6) break;
            }
            tPath.Add(tCells[to]);
            from = to;
        }
        if ((tTarget - tPath[tPath.Count - 1]).magnitude < at) tPath.Add(tTarget);
    }

    /// He fits through on the straight line between two points. sand = cells of (diggable) sand that may lie on it.
    /// snap = look it up in the snapshot of the trail.
    bool Wide(Vector3 a, Vector3 b, int sand, bool snap)
    {
        Vector3 d = b - a; d.y = 0f;
        float len = d.magnitude;
        int n = Mathf.CeilToInt(len / 0.5f), dug = 0;
        if (n == 0) return true;
        float sx = -d.z / len * 0.5f, sz = d.x / len * 0.5f;
        for (int i = 1; i <= n; i++)
        {
            float px = a.x + d.x * i / n, pz = a.z + d.z * i / n;
            int lx = Cell(px + sx), lz = Cell(pz + sz), rx = Cell(px - sx), rz = Cell(pz - sz);
            int l = snap ? Snap(lx, lz) : Look(lx, lz, false), r = snap ? Snap(rx, rz) : Look(rx, rz, false);
            if (Shut(l) || Shut(r)) return false;
            if (l == 3 || r == 3) dug++;
        }
        return dug <= sand * 3;
    }

    static readonly int[] Dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
    static readonly int[] Dz = { 0, 0, 1, -1, 1, -1, 1, -1 };

    /// Fills the cost map from the player outwards. False = part of the ground has not been looked at yet.
    bool Flood(Vector3 centre)
    {
        int px = Cell(centre.x), pz = Cell(centre.z);
        int ox = px - Reach, oz = pz - Reach;
        var c = costNext;
        for (int i = 0; i < c.Length; i++) c[i] = int.MaxValue;
        open.Clear();
        int start = Reach * W + Reach;
        c[start] = 0;
        open.Enqueue(start);
        bool all = true;
        // steps cost 5 straight and 7 across; a plain queue visits a cell again when a cheaper way turns up
        while (open.Count > 0)
        {
            int i = open.Dequeue();
            int x = i % W, z = i / W, here = c[i];
            for (int k = 0; k < 8; k++)
            {
                int nx = x + Dx[k], nz = z + Dz[k];
                if (nx < 0 || nz < 0 || nx >= W || nz >= W) continue;
                int ni = nz * W + nx, cn = here + (k < 4 ? 5 : 7);
                if (cn >= c[ni]) continue;
                int s = Look(ox + nx, oz + nz, false);
                if (s == 0) { all = false; continue; }
                if (s != 1) continue;
                // no cutting across a corner
                if (k >= 4 && (Look(ox + x + Dx[k], oz + z, false) != 1 || Look(ox + x, oz + z + Dz[k], false) != 1)) continue;
                c[ni] = cn;
                open.Enqueue(ni);
            }
        }
        System.Array.Copy(c, cost, c.Length);
        originX = ox; originZ = oz;
        ready = true;
        return all;
    }

    int CostAt(int x, int z)
    {
        int lx = x - originX, lz = z - originZ;
        return lx < 0 || lz < 0 || lx >= W || lz >= W ? int.MaxValue : cost[lz * W + lx];
    }

    /// Walks a few cells down the cost map and heads for the furthest one that can be reached in a straight line.
    bool Step(Vector3 from, out Vector3 dir)
    {
        dir = Vector3.zero;
        int x = Cell(from.x), z = Cell(from.z);
        int here = CostAt(x, z);
        if (here == int.MaxValue)
        {
            // stands on a spot that counts as blocked (against a wall): the best free neighbour
            int best = int.MaxValue, bx = x, bz = z;
            for (int r = 1; r <= 2 && best == int.MaxValue; r++)
                for (int k = 0; k < 8; k++)
                {
                    int c = CostAt(x + Dx[k] * r, z + Dz[k] * r);
                    if (c < best) { best = c; bx = x + Dx[k] * r; bz = z + Dz[k] * r; }
                }
            if (best == int.MaxValue) return false;
            dir = new Vector3(bx + 0.5f - from.x, 0f, bz + 0.5f - from.z).normalized;
            return true;
        }
        Vector3 goal = from;
        int cx = x, cz = z;
        for (int step = 0; step < 7 && here > 0; step++)
        {
            int best = here, bx = cx, bz = cz;
            for (int k = 0; k < 8; k++)
            {
                int c = CostAt(cx + Dx[k], cz + Dz[k]);
                if (c < best) { best = c; bx = cx + Dx[k]; bz = cz + Dz[k]; }
            }
            if (best >= here) break;
            Vector3 p = new Vector3(bx + 0.5f, from.y, bz + 0.5f);
            if (step > 0 && !Straight(from, p)) break;
            here = best; cx = bx; cz = bz; goal = p;
        }
        Vector3 d = goal - from; d.y = 0f;
        if (d.sqrMagnitude < 0.0001f) return false;
        dir = d.normalized;
        return true;
    }

    bool Straight(Vector3 a, Vector3 b)
    {
        Vector3 d = b - a; d.y = 0f;
        int n = Mathf.CeilToInt(d.magnitude / 0.45f);
        Vector3 side = new Vector3(-d.z, 0f, d.x).normalized * 0.3f;
        for (int i = 1; i <= n; i++)
        {
            Vector3 p = a + d * (i / (float)n);
            if (!Free(Cell(p.x + side.x), Cell(p.z + side.z), true) || !Free(Cell(p.x - side.x), Cell(p.z - side.z), true)) return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ looking at the ground

    bool Free(int x, int z, bool now) => Look(x, z, now) == 1;

    /// 0 = not known yet (this frame's looks are used up), 1 = free, 2 / 3 = blocked.
    int Look(int x, int z, bool now)
    {
        int i = ((z & Mask) << 8) | (x & Mask);
        bool mine = state[i] != 0 && keyX[i] == x && keyZ[i] == z;
        if (mine)
        {
            // rocks get smashed, sand gets dug, sites get built: look again after a while
            float old = Time.time - lookedAt[i];
            if (old < (state[i] >= 3 ? sandAge : state[i] == 2 ? 9f : 14f)) return state[i];
            if (state[i] >= 3)
            {
                // still deep sand? That is quick to ask
                byte q = Sand(new Vector3(x + 0.5f, 0f, z + 0.5f));
                if (q != 0) { state[i] = q; lookedAt[i] = Time.time + Random.Range(0f, 2f); return q; }
            }
            if (!now && looks >= budget) return state[i];
        }
        else if (!now && looks >= budget) return 0;
        looks++;
        keyX[i] = x; keyZ[i] = z;
        state[i] = Check(x + 0.5f, z + 0.5f);
        lookedAt[i] = Time.time + Random.Range(0f, 2f);   // not all at once
        return state[i];
    }

    /// 0 = no deep sand here, 3 = sand he can dig, 4 = sand too hard for his tool.
    static byte Sand(Vector3 p)
    {
        for (int i = 0; i < SandField.All.Count; i++)
        {
            var f = SandField.All[i];
            if (f != null && f.AmountAt(p) > f.blockAmount) return (byte)(f.Locked ? 4 : 3);
        }
        return 0;
    }

    const float SandAge = 2.5f;
    float sandAge = SandAge;                   // seconds until sand is asked again

    byte Check(float x, float z)
    {
        var p = new Vector3(x, 0f, z);
        float y = GroundUtil.Height(p, float.NaN);
        if (float.IsNaN(y)) return 2;
        p.y = y;
        if (Time.time - wallsAt > 5f) { wallsAt = Time.time; walls = FindObjectsByType<BlockoutWalls>(FindObjectsSortMode.None); }
        foreach (var w in walls)
        {
            if (w == null) continue;
            Vector2 o = w.Origin;
            if (w.Cell(Mathf.FloorToInt((x - o.x) / w.cellSize), Mathf.FloorToInt((z - o.y) / w.cellSize))) return 2;
        }
        float hx = GroundUtil.Height(new Vector3(x + 0.6f, y, z), y), hz = GroundUtil.Height(new Vector3(x, y, z + 0.6f), y);
        if (Mathf.Abs(hx - y) > 0.62f || Mathf.Abs(hz - y) > 0.62f) return 2;
        byte sand = Sand(p);
        if (sand != 0) return sand;
        int n = Physics.OverlapSphereNonAlloc(p + Vector3.up * 0.95f, 0.45f, touch, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = touch[i];
            if (c is CharacterController) continue;
            var h = c.GetComponentInParent<Health>();
            if (h != null && h.targetable) continue;                       // a unit, not a thing
            if (c.GetComponentInParent<LowPolyGround>() != null) continue;
            return 2;
        }
        return 1;
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        if (!ready) return;
        for (int z = 0; z < W; z++)
            for (int x = 0; x < W; x++)
            {
                int c = cost[z * W + x];
                if (c == int.MaxValue) continue;
                Gizmos.color = Color.Lerp(Color.green, Color.red, c / 250f);
                var p = new Vector3(originX + x + 0.5f, 0f, originZ + z + 0.5f);
                p.y = GroundUtil.Height(p, 0f) + 0.2f;
                Gizmos.DrawCube(p, new Vector3(0.7f, 0.05f, 0.7f));
            }
    }
#endif
}
