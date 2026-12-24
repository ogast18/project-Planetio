using UnityEditor;
using UnityEngine;

// Grass is made of flat upright cards. With their own normals they face sideways and look almost black from above,
// so every normal is pointed up on import: the grass is then lit like the ground it grows from.
public class GrassNormalsImport : AssetPostprocessor
{
    public override uint GetVersion() => 1;

    void OnPostprocessModel(GameObject model)
    {
        if (!assetPath.EndsWith("/DryGrass.fbx")) return;   // shortcut: by file name, a second grass model must be added here
        foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>())
        {
            Mesh mesh = filter.sharedMesh;
            var normals = new Vector3[mesh.vertexCount];
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
            mesh.normals = normals;
        }
    }
}
