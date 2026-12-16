using UnityEngine;

// Gives a scaled primitive (Cube, Cylinder...) UVs in metres, so a tiling texture keeps its size on a long wall
// instead of stretching. Each vertex uses the two axes that its face lies along (picked from the vertex normal).
// Runs once in Awake; the copied mesh is destroyed with the object.
// shortcut: the UVs are made from the scale at Awake; an object that is rescaled later keeps the old ones.
public class WorldUV : MonoBehaviour
{
    [Tooltip("Metres of wall per texture repeat")]
    [SerializeField] float tileSize = 2f;

    Mesh copy;

    void Awake() => copy = Apply(GetComponent<MeshFilter>(), tileSize);

    void OnDestroy()
    {
        if (copy != null) Destroy(copy);
    }

    // Returns the new mesh (already assigned to the filter) so the caller can destroy it, or null if there is none.
    public static Mesh Apply(MeshFilter mf, float tileSize)
    {
        if (mf == null || mf.sharedMesh == null) return null;

        Mesh src = mf.sharedMesh;
        Mesh m = Instantiate(src);
        m.name = src.name + " (WorldUV)";
        Vector3[] verts = m.vertices;
        Vector3[] normals = m.normals;
        Vector3 scale = mf.transform.lossyScale;
        var uvs = new Vector2[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 p = Vector3.Scale(verts[i], scale);
            Vector3 n = normals[i];
            float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
            Vector2 uv;
            if (ax >= ay && ax >= az) uv = new Vector2(p.z, p.y);
            else if (ay >= az) uv = new Vector2(p.x, p.z);
            else uv = new Vector2(p.x, p.y);
            uvs[i] = uv / tileSize;
        }
        m.uv = uvs;
        mf.sharedMesh = m;
        return m;
    }
}
