using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
[RequireComponent(typeof(PolygonCollider2D))]
[RequireComponent(typeof(MeshFilter))]
[RequireComponent(typeof(MeshRenderer))]
public class PolygonTextureClipper2D : MonoBehaviour {
    [Header("Texture Tiling")] 
    [SerializeField] Vector2 uvScale = new Vector2(0.25f, 0.25f);

    [SerializeField] Vector2 uvOffset = Vector2.zero;

    [Header("2D Sorting")] 
    [SerializeField] string sortingLayerName = "Default";

    [SerializeField] int sortingOrder = 0;

    PolygonCollider2D polyCollider;
    MeshFilter meshFilter;
    MeshRenderer meshRenderer;
    Mesh generatedMesh;
    bool rebuildQueued;

    void OnEnable() {
        CacheComponents();
        RebuildMesh();
    }

    void OnValidate() {
#if UNITY_EDITOR
        if (rebuildQueued)
            return;

        rebuildQueued = true;
        EditorApplication.delayCall += () => {
            if (this == null)
                return;

            rebuildQueued = false;
            CacheComponents();
            RebuildMesh();
        };
#endif
    }

    void CacheComponents() {
        if (polyCollider == null) polyCollider = GetComponent<PolygonCollider2D>();
        if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
        if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();
    }

    [ContextMenu("Rebuild Mesh")]
    public void RebuildMesh() {
        CacheComponents();

        if (polyCollider == null || meshFilter == null)
            return;

        if (generatedMesh != null) {
            if (Application.isPlaying) Destroy(generatedMesh);
            else DestroyImmediate(generatedMesh);
            generatedMesh = null;
        }

        // Generate local-space mesh matching the PolygonCollider2D (supports holes/multiple paths)
        generatedMesh = polyCollider.CreateMesh(false, false);
        if (generatedMesh == null)
            return;

        generatedMesh.name = "PolygonClippedMesh";

        // Project planar UVs so textures repeat seamlessly across the polygon
        Vector3[] vertices = generatedMesh.vertices;
        Vector2[] uvs = new Vector2[vertices.Length];
        for (int i = 0; i < vertices.Length; i++) {
            uvs[i] = new Vector2(
                vertices[i].x * uvScale.x + uvOffset.x,
                vertices[i].y * uvScale.y + uvOffset.y
            );
        }
        generatedMesh.uv = uvs;

        meshFilter.sharedMesh = generatedMesh;

        if (meshRenderer != null) {
            meshRenderer.sortingLayerName = sortingLayerName;
            meshRenderer.sortingOrder = sortingOrder;
        }
    }

    void OnDestroy() {
        if (!generatedMesh) return;
        if (Application.isPlaying) Object.Destroy(generatedMesh);
        else Object.DestroyImmediate(generatedMesh);
        generatedMesh = null;
    }
}
