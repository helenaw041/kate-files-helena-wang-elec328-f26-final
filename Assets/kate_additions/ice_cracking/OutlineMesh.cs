using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Builds a flat (optionally thick) mesh from a list of outline corners.
// Default corners match the yellow outline: vertical left edge, flat bottom,
// shorter right edge, and a slanted top running down from the left to the right.
// Edit the corners or thickness in the Inspector and the mesh updates immediately.
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class OutlineMesh : MonoBehaviour
{
    [Tooltip("Outline corners in local X/Y, in metres. The shape may be concave but must not cross itself.")]
    public Vector2[] points =
    {
        new Vector2(0f, 0f),      // bottom-left
        new Vector2(1f, 0f),      // bottom-right
        new Vector2(1f, 2.31f),   // top-right (where the slant ends)
        new Vector2(0f, 3.55f),   // top-left (peak)
    };

    [Tooltip("0 = single-sided flat sheet facing -Z. Above 0 = a solid slab with sides.")]
    [Min(0f)] public float thickness = 0.1f;

    [Tooltip("Move the pivot to the middle of the shape")]
    public bool centerPivot = true;

    Mesh mesh;

    void OnEnable() => Build();

#if UNITY_EDITOR
    void OnValidate()
    {
        EditorApplication.delayCall += () => { if (this != null) Build(); };
    }
#endif

    public void Build()
    {
        if (points == null || points.Length < 3) return;

        var pts = new List<Vector2>(points);
        if (SignedArea(pts) < 0f) pts.Reverse();               // make counter-clockwise

        // bounds (for pivot and UVs)
        Vector2 min = pts[0], max = pts[0];
        foreach (var p in pts) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
        if (centerPivot)
        {
            Vector2 c = (min + max) * 0.5f;
            for (int i = 0; i < pts.Count; i++) pts[i] -= c;
            min -= c; max -= c;
        }
        Vector2 size = max - min;
        if (size.x < 1e-5f) size.x = 1f;
        if (size.y < 1e-5f) size.y = 1f;

        List<int> tri2D = Triangulate(pts);

        var v  = new List<Vector3>();
        var n  = new List<Vector3>();
        var uv = new List<Vector2>();
        var t  = new List<int>();

        float zF = -thickness * 0.5f;
        float zB =  thickness * 0.5f;

        // front face (faces -Z, like Unity's Quad)
        int baseF = v.Count;
        foreach (var p in pts)
        {
            v.Add(new Vector3(p.x, p.y, zF));
            n.Add(Vector3.back);
            uv.Add(new Vector2((p.x - min.x) / size.x, (p.y - min.y) / size.y));
        }
        for (int i = 0; i < tri2D.Count; i += 3)
            AddTri(t, v, baseF + tri2D[i], baseF + tri2D[i + 1], baseF + tri2D[i + 2], Vector3.back);

        if (thickness > 0f)
        {
            // back face (faces +Z)
            int baseB = v.Count;
            foreach (var p in pts)
            {
                v.Add(new Vector3(p.x, p.y, zB));
                n.Add(Vector3.forward);
                uv.Add(new Vector2(1f - (p.x - min.x) / size.x, (p.y - min.y) / size.y));
            }
            for (int i = 0; i < tri2D.Count; i += 3)
                AddTri(t, v, baseB + tri2D[i], baseB + tri2D[i + 1], baseB + tri2D[i + 2], Vector3.forward);

            // sides
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 p0 = pts[i], p1 = pts[(i + 1) % pts.Count];
                Vector2 e = p1 - p0;
                Vector3 outward = new Vector3(e.y, -e.x, 0f).normalized;   // outward for a CCW outline
                float len = e.magnitude;

                int s = v.Count;
                v.Add(new Vector3(p0.x, p0.y, zF)); v.Add(new Vector3(p1.x, p1.y, zF));
                v.Add(new Vector3(p1.x, p1.y, zB)); v.Add(new Vector3(p0.x, p0.y, zB));
                for (int k = 0; k < 4; k++) n.Add(outward);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(len, 0));
                uv.Add(new Vector2(len, 1)); uv.Add(new Vector2(0, 1));

                AddTri(t, v, s, s + 1, s + 2, outward);
                AddTri(t, v, s, s + 2, s + 3, outward);
            }
        }

        if (mesh == null)
        {
            mesh = new Mesh { name = "OutlineMesh" };
            mesh.hideFlags = HideFlags.DontSave;
        }
        mesh.Clear();
        mesh.SetVertices(v);
        mesh.SetNormals(n);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();

        GetComponent<MeshFilter>().sharedMesh = mesh;
        var col = GetComponent<MeshCollider>();
        if (col != null) col.sharedMesh = mesh;
    }

    // ---------- helpers ----------
    // Adds a triangle wound so that its visible side faces 'want'
    static void AddTri(List<int> t, List<Vector3> v, int a, int b, int c, Vector3 want)
    {
        Vector3 nrm = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
        if (Vector3.Dot(nrm, want) < 0f) { t.Add(a); t.Add(c); t.Add(b); }
        else                             { t.Add(a); t.Add(b); t.Add(c); }
    }

    static float Cross2(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    static float SignedArea(List<Vector2> p)
    {
        float area = 0f;
        for (int i = 0; i < p.Count; i++) area += Cross2(p[i], p[(i + 1) % p.Count]);
        return area * 0.5f;
    }

    static bool PointInTri(Vector2 pt, Vector2 a, Vector2 b, Vector2 c)
    {
        return Cross2(b - a, pt - a) >= 0f && Cross2(c - b, pt - b) >= 0f && Cross2(a - c, pt - c) >= 0f;
    }

    // Ear-clipping triangulation for a counter-clockwise simple polygon
    static List<int> Triangulate(List<Vector2> p)
    {
        var idx = new List<int>();
        for (int i = 0; i < p.Count; i++) idx.Add(i);
        var tris = new List<int>();

        int guard = 0;
        while (idx.Count > 3 && guard++ < 1000)
        {
            bool clipped = false;
            for (int i = 0; i < idx.Count; i++)
            {
                int i0 = idx[(i + idx.Count - 1) % idx.Count];
                int i1 = idx[i];
                int i2 = idx[(i + 1) % idx.Count];
                Vector2 a = p[i0], b = p[i1], c = p[i2];

                if (Cross2(b - a, c - b) <= 0f) continue;          // reflex corner, not an ear

                bool inside = false;
                foreach (int j in idx)
                {
                    if (j == i0 || j == i1 || j == i2) continue;
                    if (PointInTri(p[j], a, b, c)) { inside = true; break; }
                }
                if (inside) continue;

                tris.Add(i0); tris.Add(i1); tris.Add(i2);
                idx.RemoveAt(i);
                clipped = true;
                break;
            }
            if (!clipped) break;   // degenerate outline
        }
        if (idx.Count == 3) { tris.Add(idx[0]); tris.Add(idx[1]); tris.Add(idx[2]); }
        return tris;
    }

    // Draws the outline in the Scene view when selected
    void OnDrawGizmosSelected()
    {
        if (points == null || points.Length < 2) return;
        Vector2 min = points[0], max = points[0];
        foreach (var p in points) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
        Vector2 c = centerPivot ? (min + max) * 0.5f : Vector2.zero;

        Gizmos.color = Color.yellow;
        Gizmos.matrix = transform.localToWorldMatrix;
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 a = points[i] - c, b = points[(i + 1) % points.Length] - c;
            Gizmos.DrawLine(new Vector3(a.x, a.y, 0f), new Vector3(b.x, b.y, 0f));
        }
    }

#if UNITY_EDITOR
    // Right-click the component header -> "Save Mesh As Asset" to keep a permanent copy
    [ContextMenu("Save Mesh As Asset")]
    void SaveMeshAsset()
    {
        Build();
        string path = EditorUtility.SaveFilePanelInProject("Save outline mesh", "OutlineMesh", "asset", "Choose where to save the mesh");
        if (string.IsNullOrEmpty(path)) return;
        Mesh copy = Instantiate(mesh);
        copy.hideFlags = HideFlags.None;
        AssetDatabase.CreateAsset(copy, path);
        AssetDatabase.SaveAssets();
        Debug.Log("Saved outline mesh to " + path);
    }
#endif
}
