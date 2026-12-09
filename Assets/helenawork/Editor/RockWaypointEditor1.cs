using UnityEngine;
using UnityEditor;

public class RockWaypointEditor : EditorWindow
{
    [SerializeField] private MeshCollider rock;
    [SerializeField] private Transform parent;
    [SerializeField] private float offset = 0.01f;
    [SerializeField] private string waypointName = "AcornPlacement";
    [SerializeField] private bool placing;
    [SerializeField] private float previousOffset = 0.05f;
    [SerializeField] private bool showPath = true;
    [SerializeField] private string lastHit = "No waypoint placed yet.";

    [MenuItem("Tools/Rock Waypoints")]
    private static void Open() => GetWindow<RockWaypointEditor>("Rock Waypoints");

    private void OnEnable() => SceneView.duringSceneGui += OnSceneGUI;
    private void OnDisable() => SceneView.duringSceneGui -= OnSceneGUI;

    private void OnGUI()
    {
        EditorGUILayout.HelpBox("Assign the rock Mesh Collider and an optional Waypoints parent. Start placement, then click a visible rock face in Scene view. Escape stops placement.", MessageType.Info);
        rock = (MeshCollider)EditorGUILayout.ObjectField("Rock collider", rock, typeof(MeshCollider), true);
        parent = (Transform)EditorGUILayout.ObjectField("Waypoints parent", parent, typeof(Transform), true);
        waypointName = EditorGUILayout.TextField("Waypoint name", waypointName);
        offset = EditorGUILayout.FloatField("Normal offset (world units)", offset);
        showPath = EditorGUILayout.Toggle("Show path", showPath);
        using (new EditorGUI.DisabledScope(rock == null || rock.sharedMesh == null || EditorApplication.isPlaying))
        {
            if (GUILayout.Button(placing ? "Stop placement" : "Start placement"))
            {
                placing = !placing;
                SceneView.RepaintAll();
            }
        }
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Update Existing Waypoints", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Enter the offset originally used for these waypoints. The new offset is the Normal offset above. Only apply to waypoints with the same previous offset and unchanged surface-normal rotation.", MessageType.Info);
        previousOffset = EditorGUILayout.FloatField("Previous offset", previousOffset);
        using (new EditorGUI.DisabledScope(parent == null || EditorApplication.isPlaying))
        {
            if (GUILayout.Button("Apply Offset to Selected Waypoints")) UpdateOffsets(false);
            if (GUILayout.Button("Apply Offset to All Waypoints")) UpdateOffsets(true);
        }
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Last surface hit", EditorStyles.boldLabel);
        EditorGUILayout.SelectableLabel(lastHit, EditorStyles.textArea, GUILayout.Height(105));
        if (GUILayout.Button("Copy hit information")) EditorGUIUtility.systemCopyBuffer = lastHit;
        SceneView.RepaintAll();
    }

    private void UpdateOffsets(bool all)
    {
        if (parent == null) return;
        var points = new System.Collections.Generic.List<Transform>();
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform point = parent.GetChild(i);
            if (all || System.Array.IndexOf(Selection.transforms, point) >= 0)
                points.Add(point);
        }
        if (points.Count == 0)
        {
            EditorUtility.DisplayDialog("No waypoints selected", "Select direct children of the Waypoints parent in the Hierarchy.", "OK");
            return;
        }
        float delta = offset - previousOffset;
        if (Mathf.Approximately(delta, 0f)) return;
        if (!EditorUtility.DisplayDialog("Update waypoint offsets",
            "Move " + points.Count + " waypoint(s) from offset " + previousOffset + " to " + offset +
            " along their local up direction? This assumes they retain their original surface-normal rotation and previous offset.", "Apply", "Cancel")) return;
        Undo.RecordObjects(points.ToArray(), "Update Rock Waypoint Offsets");
        foreach (Transform point in points)
        {
            point.position += point.up * delta;
            PrefabUtility.RecordPrefabInstancePropertyModifications(point);
            if (point.gameObject.scene.IsValid())
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(point.gameObject.scene);
        }
        lastHit = "Updated " + points.Count + " waypoint(s) from " + previousOffset + " to " + offset +
            ". Existing hit UVs are not recalculated. Set Previous offset to the actual current value before applying again.";
        if (all) previousOffset = offset;
        SceneView.RepaintAll();
        Repaint();
    }

    private void OnSceneGUI(SceneView view)
    {
        if (parent != null)
        {
            Handles.color = Color.yellow;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                float size = HandleUtility.GetHandleSize(child.position) * 0.06f;
                if (Event.current.type == EventType.Repaint)
                    Handles.SphereHandleCap(0, child.position, Quaternion.identity, size, EventType.Repaint);
                Handles.Label(child.position + Vector3.up * size, child.name);
                if (showPath && i > 0) Handles.DrawDottedLine(parent.GetChild(i - 1).position, child.position, 4f);
            }
        }
        if (!placing || rock == null || rock.sharedMesh == null || !rock.enabled || !rock.gameObject.activeInHierarchy || EditorApplication.isPlaying) return;
        Event e = Event.current;
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
        {
            placing = false; e.Use(); Repaint(); view.Repaint(); return;
        }
        if (e.alt) return;
        if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
        Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
        if (!rock.Raycast(ray, out RaycastHit hit, Mathf.Infinity)) return;
        Vector3 pos = hit.point + hit.normal * offset;
        if (e.type == EventType.Repaint)
        {
            Handles.color = Color.cyan;
            float size = HandleUtility.GetHandleSize(hit.point) * 0.08f;
            Handles.DrawWireDisc(hit.point, hit.normal, size);
            Handles.DrawLine(hit.point, pos + hit.normal * size);
            Handles.Label(pos, "Click to place: " + waypointName);
        }
        if (e.type == EventType.MouseMove) view.Repaint();
        if (e.type != EventType.MouseDown || e.button != 0 || e.control || e.command || e.shift) return;
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Place Rock Waypoint");
        if (parent == null)
        {
            GameObject root = new GameObject("Waypoints");
            Undo.RegisterCreatedObjectUndo(root, "Create Waypoints parent");
            Undo.SetTransformParent(root.transform, rock.transform, "Parent Waypoints");
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;
            parent = root.transform;
        }
        string baseName = string.IsNullOrWhiteSpace(waypointName) ? "Waypoint" : waypointName.Trim();
        string uniqueName = baseName;
        int suffix = 2;
        while (parent.Find(uniqueName) != null) uniqueName = baseName + "_" + suffix++;
        GameObject point = new GameObject(uniqueName);
        Undo.RegisterCreatedObjectUndo(point, "Create Waypoint");
        Undo.SetTransformParent(point.transform, parent, "Parent Waypoint");
        point.transform.position = pos;
        // Local +Y points away from the surface. Character facing is independent.
        point.transform.rotation = Quaternion.FromToRotation(Vector3.up, hit.normal);
        Undo.CollapseUndoOperations(group);
        string uv = rock.convex ? "Unavailable (convex collider)" : hit.textureCoord.ToString("F5");
        lastHit = uniqueName + "\nSurface world: " + hit.point.ToString("F5") +
            "\nSurface rock-local: " + rock.transform.InverseTransformPoint(hit.point).ToString("F5") +
            "\nWorld normal: " + hit.normal.ToString("F5") + "\nUV0: " + uv +
            "\nWaypoint world: " + pos.ToString("F5") + "\nTriangle: " + hit.triangleIndex;
        Debug.Log(lastHit, point);
        Selection.activeGameObject = point;
        e.Use(); Repaint(); view.Repaint();
    }
}
