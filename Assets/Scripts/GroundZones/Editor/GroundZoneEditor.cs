using UnityEditor;
using UnityEngine;

/// Scene view outline + open-side arrow for CraterZone / HeightZone, draggable polygon points,
/// and the wall slope in the inspector (above 45 degrees the player can't walk up).
[CustomEditor(typeof(GroundZone), true)]
public class GroundZoneEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var z = (GroundZone)target;
        EditorGUILayout.Space();
        float s = z.MaxSlope;
        EditorGUILayout.HelpBox($"Steepest wall: {s:0}°  " + (s > 50f ? "(blocks player and spiders)" : s > 45f ? "(blocks the player)" : "(walkable)"),
            s > 45f ? MessageType.Warning : MessageType.Info);

        if (z is HeightZone h && (h.shape == HeightZone.Shape.Polygon || h.shape == HeightZone.Shape.Path))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Add Point"))
                {
                    Undo.RecordObject(h, "Add Point");
                    int n = h.points.Count;
                    Vector3 a = n > 0 ? h.points[n - 1] : Vector3.zero, b = n > 1 ? h.points[0] : a + Vector3.right * 3f;
                    h.points.Add((a + b) * 0.5f + (n > 1 ? Vector3.zero : Vector3.forward * 3f));
                    GroundZone.NotifyChanged();
                }
                if (GUILayout.Button("Remove Last") && h.points.Count > 3)
                {
                    Undo.RecordObject(h, "Remove Point");
                    h.points.RemoveAt(h.points.Count - 1);
                    GroundZone.NotifyChanged();
                }
            }
        }
    }

    void OnSceneGUI()
    {
        var z = (GroundZone)target;
        var t = z.transform;
        var rot = Quaternion.Euler(0f, t.eulerAngles.y, 0f);
        Vector3 c = t.position;
        Handles.color = new Color(1f, 0.6f, 0.2f, 0.9f);

        float ring = 4f;
        if (z is CraterZone cz)
        {
            Handles.DrawWireDisc(c, Vector3.up, cz.radius);
            Handles.color = new Color(1f, 0.6f, 0.2f, 0.4f);
            Handles.DrawWireDisc(c, Vector3.up, Mathf.Max(0f, cz.radius - cz.wall));
            ring = cz.radius;
        }
        else if (z is HeightZone h)
        {
            switch (h.shape)
            {
                case HeightZone.Shape.Circle: Handles.DrawWireDisc(c, Vector3.up, h.radius); ring = h.radius; break;
                case HeightZone.Shape.Box:
                {
                    Vector3 e = new Vector3(h.boxSize.x * 0.5f, 0f, h.boxSize.y * 0.5f);
                    Handles.DrawPolyLine(c + rot * new Vector3(-e.x, 0, -e.z), c + rot * new Vector3(-e.x, 0, e.z),
                        c + rot * new Vector3(e.x, 0, e.z), c + rot * new Vector3(e.x, 0, -e.z), c + rot * new Vector3(-e.x, 0, -e.z));
                    ring = e.z; break;
                }
                default:
                {
                    int n = h.points.Count;
                    for (int i = 0; i < n; i++)
                    {
                        Vector3 w = c + rot * h.points[i];
                        if (h.shape == HeightZone.Shape.Path) { if (i + 1 < n) Handles.DrawLine(w, c + rot * h.points[i + 1], 2f); }
                        else if (n > 2) Handles.DrawLine(w, c + rot * h.points[(i + 1) % n], 2f);
                        EditorGUI.BeginChangeCheck();
                        Vector3 moved = Handles.FreeMoveHandle(w, HandleUtility.GetHandleSize(w) * 0.12f, Vector3.zero, Handles.SphereHandleCap);
                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(h, "Move Height Zone Point");
                            Vector3 local = Quaternion.Inverse(rot) * (moved - c); local.y = 0f;
                            h.points[i] = local;
                            GroundZone.NotifyChanged();
                        }
                        ring = Mathf.Max(ring, h.points[i].magnitude);
                    }
                    break;
                }
            }
        }

        if (z.openWidth > 0f)
        {
            Handles.color = new Color(0.3f, 1f, 0.4f, 0.9f);
            Vector3 fwd = rot * Vector3.forward;
            Handles.DrawWireArc(c, Vector3.up, Quaternion.Euler(0, -z.openWidth * 0.5f, 0) * fwd, z.openWidth, ring + 0.3f, 3f);
            Handles.ArrowHandleCap(0, c + fwd * ring, Quaternion.LookRotation(fwd), Mathf.Max(1.5f, z.rampLength * 0.5f), EventType.Repaint);
        }
    }
}
