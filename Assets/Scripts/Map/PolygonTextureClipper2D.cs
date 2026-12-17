using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine.Rendering.Universal;
#endif

// Fills a PolygonCollider2D with a tiling texture (cave rocks). The collider is the only shape to edit: in Edit Mode the
// mesh and the ShadowCaster2D follow it automatically. UVs are world-space, so overlapping rocks join without a seam.
// Reshape the points instead of scaling the object, and don't add a Rigidbody2D (CreateMesh would stop being world-space).
[ExecuteAlways]
[RequireComponent(typeof(PolygonCollider2D))]
[RequireComponent(typeof(MeshFilter))]
[RequireComponent(typeof(MeshRenderer))]
public class PolygonTextureClipper2D : MonoBehaviour {
    [Header("Texture Tiling")]
    [Tooltip("Texture repeats per world unit")]
    [SerializeField] Vector2 uvScale = new Vector2(0.06f, 0.06f);

    [SerializeField] Vector2 uvOffset = Vector2.zero;

    [Header("2D Sorting")] 
    [SerializeField] string sortingLayerName = "Default";

    [SerializeField] int sortingOrder = 0;

    PolygonCollider2D polyCollider;
    MeshFilter meshFilter;
    MeshRenderer meshRenderer;
    Mesh generatedMesh;

    void OnEnable() {
        RebuildMesh();
    }

    // Also runs before a domain reload, which would lose the reference and leak the mesh
    void OnDisable() {
        ReleaseMesh();
    }

    void OnDestroy() {
        ReleaseMesh();
    }

    void CacheComponents() {
        if (polyCollider == null) polyCollider = GetComponent<PolygonCollider2D>();
        if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
        if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();
    }

    [ContextMenu("Rebuild Mesh")]
    public void RebuildMesh() {
        CacheComponents();
        ReleaseMesh();

        if (polyCollider == null || meshFilter == null)
            return;

        Physics2D.SyncTransforms(); // CreateMesh reads the physics pose, which lags behind a just-moved transform

#if UNITY_EDITOR
        builtShape = polyCollider.GetShapeHash();
        builtMatrix = transform.localToWorldMatrix;
        SyncShadowShape();
#endif

        // Matches the PolygonCollider2D, holes and multiple paths included
        generatedMesh = polyCollider.CreateMesh(false, false);
        if (generatedMesh == null)
            return;

        generatedMesh.name = "PolygonClippedMesh";
        generatedMesh.hideFlags = HideFlags.DontSave; // rebuilt on load, never stored in scenes or prefabs

        // Without a Rigidbody2D, CreateMesh returns world positions: use them for the UVs, then convert them to local
        Vector3[] vertices = generatedMesh.vertices;
        Vector2[] uvs = new Vector2[vertices.Length];
        for (int i = 0; i < vertices.Length; i++) {
            uvs[i] = new Vector2(
                vertices[i].x * uvScale.x + uvOffset.x,
                vertices[i].y * uvScale.y + uvOffset.y
            );
            vertices[i].z = transform.position.z;
            vertices[i] = transform.InverseTransformPoint(vertices[i]);
        }
        generatedMesh.vertices = vertices;
        generatedMesh.uv = uvs;
        generatedMesh.RecalculateBounds();

        meshFilter.sharedMesh = generatedMesh;

        if (meshRenderer != null) {
            meshRenderer.sortingLayerName = sortingLayerName;
            meshRenderer.sortingOrder = sortingOrder;
        }
    }

    void ReleaseMesh() {
        if (generatedMesh == null) return;
        if (Application.isPlaying) Destroy(generatedMesh);
        else DestroyImmediate(generatedMesh);
        generatedMesh = null;
    }

#if UNITY_EDITOR
    uint builtShape;
    Matrix4x4 builtMatrix;
    bool rebuildQueued;

    void OnValidate() {
        if (rebuildQueued)
            return;

        rebuildQueued = true;
        EditorApplication.delayCall += () => {
            if (this == null)
                return;

            rebuildQueued = false;
            if (isActiveAndEnabled) RebuildMesh();
        };
    }

    // Edit Mode: follow the collider while it is being reshaped or moved
    void Update() {
        if (Application.isPlaying || polyCollider == null) return;
        if (polyCollider.GetShapeHash() != builtShape || transform.localToWorldMatrix != builtMatrix) RebuildMesh();
    }

    // ShadowCaster2D has no public setter for its shape, so write the serialized path. It holds one outline (no holes)
    void SyncShadowShape() {
        if (Application.isPlaying || polyCollider.pathCount == 0 || !TryGetComponent(out ShadowCaster2D caster)) return;

        Vector2[] points = polyCollider.GetPath(0);
        Vector3[] current = caster.shapePath;
        bool same = current != null && current.Length == points.Length;
        for (int i = 0; same && i < points.Length; i++) same = (Vector2)current[i] == points[i] + polyCollider.offset;
        if (same) return;

        var data = new SerializedObject(caster);
        var path = data.FindProperty("m_ShapePath");
        path.arraySize = points.Length;
        int hash = 17;
        for (int i = 0; i < points.Length; i++) {
            Vector3 point = points[i] + polyCollider.offset;
            path.GetArrayElementAtIndex(i).vector3Value = point;
            hash = unchecked(hash * 31 + point.GetHashCode());
        }
        data.FindProperty("m_ShapePathHash").intValue = hash; // a new hash makes the caster rebuild its shadow mesh
        data.FindProperty("m_ShadowCastingSource").intValue = 1; // ShapeEditor: use the path above
        data.ApplyModifiedPropertiesWithoutUndo();
    }
#endif
}
