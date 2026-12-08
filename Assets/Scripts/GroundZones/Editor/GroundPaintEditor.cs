using UnityEditor;
using UnityEngine;

/// Scene view brush for GroundPaint: pick an area (or Nothing) in the inspector and drag over the map.
/// The overlay shows the cells; the real ground is rebuilt when the mouse is released.
[CustomEditor(typeof(GroundPaint))]
public class GroundPaintEditor : Editor
{
    public static bool painting;      // public: the Level Kit palette switches the brush on and picks the area
    public static int brush = 2;        // brush radius in cells
    public static int selected = 1;     // 0 = nothing (hole), n = areas[n - 1]
    bool stroke, changed;

    void OnEnable() { Undo.undoRedoPerformed += OnUndo; }
    void OnDisable() { Undo.undoRedoPerformed -= OnUndo; }

    void OnUndo()
    {
        var p = target as GroundPaint;
        if (p != null) { p.MarkDirty(); p.Apply(); }
    }

    public override void OnInspectorGUI()
    {
        var p = (GroundPaint)target;
        DrawDefaultInspector();
        EditorGUILayout.Space();

        var old = GUI.backgroundColor;
        if (painting) GUI.backgroundColor = new Color(1f, 0.75f, 0.3f);
        if (GUILayout.Button(painting ? "PAINTING - click here to stop" : "Paint in the Scene view", GUILayout.Height(30)))
        {
            painting = !painting;
            SceneView.RepaintAll();
        }
        GUI.backgroundColor = old;

        brush = EditorGUILayout.IntSlider("Brush size (cells)", brush, 1, 10);
        EditorGUILayout.LabelField("Paint with");
        selected = Mathf.Clamp(selected, 0, p.areas.Count);
        if (PaletteButton("Nothing (a hole: water, lava, void...)", new Color(0.15f, 0.15f, 0.2f), selected == 0)) selected = 0;
        for (int i = 0; i < p.areas.Count; i++)
        {
            var a = p.areas[i];
            if (PaletteButton((i + 1) + "  " + a.name + (a.biome != null ? "   (" + a.biome.name + ")" : "   (no biome set)"), a.colour, selected == i + 1)) selected = i + 1;
        }

        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Fill the whole grid with the selected") &&
                EditorUtility.DisplayDialog("Fill the whole grid", "Every cell becomes '" + (selected == 0 ? "Nothing" : p.areas[selected - 1].name) + "'.", "Fill", "Cancel"))
            {
                Undo.RecordObject(p, "Fill Ground Paint");
                p.Fill((byte)selected);
                EditorUtility.SetDirty(p);
                p.Apply();
            }
            if (GUILayout.Button("Apply to the ground now")) p.Apply();
        }
        EditorGUILayout.HelpBox("Drag in the Scene view to paint. The ground is rebuilt when you let go (about a second on the big map). Alt + drag still orbits the camera. Ctrl+Z works.", MessageType.Info);
    }

    static bool PaletteButton(string label, Color colour, bool on)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            Rect sw = GUILayoutUtility.GetRect(22f, 20f, GUILayout.Width(22f));
            EditorGUI.DrawRect(sw, new Color(colour.r, colour.g, colour.b, 1f));
            return GUILayout.Toggle(on, label, "Button") && !on;
        }
    }

    void OnSceneGUI()
    {
        if (!painting) return;
        var p = (GroundPaint)target;
        Event e = Event.current;
        int id = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);

        float y = p.transform.position.y + p.overlayHeight;
        if (e.type == EventType.Repaint) DrawOverlay(p, y);

        Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
        var plane = new Plane(Vector3.up, new Vector3(0f, y, 0f));
        if (!plane.Raycast(ray, out float dist)) return;
        Vector3 hit = ray.GetPoint(dist);
        float radius = (brush - 0.5f) * p.cellSize;

        Handles.color = selected == 0 ? Color.black : Color.white;
        Handles.DrawWireDisc(hit, Vector3.up, radius, 2.5f);

        if (e.alt || e.button != 0) return;
        if (e.type == EventType.MouseDown || (e.type == EventType.MouseDrag && stroke))
        {
            if (!stroke) { Undo.RecordObject(p, "Paint Ground"); stroke = true; changed = false; }
            if (p.PaintCircle(hit, radius, (byte)selected)) { changed = true; EditorUtility.SetDirty(p); }
            e.Use();
        }
        else if (e.type == EventType.MouseUp && stroke)
        {
            stroke = false;
            if (changed) p.Apply();
            e.Use();
        }
        else if (e.type == EventType.MouseMove) SceneView.RepaintAll();
    }

    /// One rectangle per run of equal cells in a row, so a 100 x 100 grid is a few hundred rectangles, not 10 000.
    static void DrawOverlay(GroundPaint p, float y)
    {
        Vector2 o = p.Origin;
        float c = p.cellSize;
        var verts = new Vector3[4];
        var clear = new Color(0f, 0f, 0f, 0f);
        for (int z = 0; z < p.height; z++)
        {
            int x = 0;
            while (x < p.width)
            {
                byte v = p.Cell(x, z);
                int x1 = x + 1;
                while (x1 < p.width && p.Cell(x1, z) == v) x1++;
                Color face = v == 0 ? new Color(0f, 0f, 0.05f, 0.6f) : v <= p.areas.Count ? p.areas[v - 1].colour : Color.magenta;
                if (v != 0) face.a = 0.32f;
                verts[0] = new Vector3(o.x + x * c, y, o.y + z * c);
                verts[1] = new Vector3(o.x + x1 * c, y, o.y + z * c);
                verts[2] = new Vector3(o.x + x1 * c, y, o.y + (z + 1) * c);
                verts[3] = new Vector3(o.x + x * c, y, o.y + (z + 1) * c);
                Handles.DrawSolidRectangleWithOutline(verts, face, clear);
                x = x1;
            }
        }
        Handles.color = new Color(1f, 1f, 1f, 0.6f);
        Vector3 a = new Vector3(o.x, y, o.y), b = new Vector3(o.x + p.width * c, y, o.y + p.height * c);
        Handles.DrawPolyLine(a, new Vector3(b.x, y, a.z), b, new Vector3(a.x, y, b.z), a);
    }
}
