using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Planetio/Bake Hangar Icons: renders a 3/4 view of every hull, turret, base attribute and the base into a 256x256
// PNG with a transparent background (Assets/Art/Icons/<asset name>.png), imports it as a Sprite and puts it in the
// asset's "icon" field. Run it again after a model changes; it overwrites the same files.
public static class HangarIconBaker
{
    const int Size = 256;
    const string Folder = "Assets/Art/Icons";

    [MenuItem("Planetio/Bake Hangar Icons")]
    static void BakeAll()
    {
        Directory.CreateDirectory(Folder);

        // A private scene: the models never touch the open scene, and the camera sees only them.
        Scene scene = EditorSceneManager.NewPreviewScene();
        var rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };

        var lightGo = new GameObject("IconLight");
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        SceneManager.MoveGameObjectToScene(lightGo, scene);

        var camGo = new GameObject("IconCamera");
        var cam = camGo.AddComponent<Camera>();
        cam.scene = scene;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.fieldOfView = 30f;
        SceneManager.MoveGameObjectToScene(camGo, scene);

        int done = 0;
        try
        {
            foreach (string guid in AssetDatabase.FindAssets("t:HullStats"))
                done += BakeAsset(AssetDatabase.LoadAssetAtPath<HullStats>(AssetDatabase.GUIDToAssetPath(guid)), scene, cam, rt) ? 1 : 0;
            foreach (string guid in AssetDatabase.FindAssets("t:TurretStats"))
                done += BakeAsset(AssetDatabase.LoadAssetAtPath<TurretStats>(AssetDatabase.GUIDToAssetPath(guid)), scene, cam, rt) ? 1 : 0;
            foreach (string guid in AssetDatabase.FindAssets("t:BaseAttribute"))
                done += BakeAsset(AssetDatabase.LoadAssetAtPath<BaseAttribute>(AssetDatabase.GUIDToAssetPath(guid)), scene, cam, rt) ? 1 : 0;
            foreach (string guid in AssetDatabase.FindAssets("t:BaseStats"))
                done += BakeAsset(AssetDatabase.LoadAssetAtPath<BaseStats>(AssetDatabase.GUIDToAssetPath(guid)), scene, cam, rt) ? 1 : 0;
        }
        finally
        {
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(lightGo);
            EditorSceneManager.ClosePreviewScene(scene);
            rt.Release();
            Object.DestroyImmediate(rt);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }
        Debug.Log("Hangar icons baked: " + done);
    }

    // The model comes from the asset's level 1 (base: tier 1) look. Returns false if there is none.
    static bool BakeAsset(ScriptableObject asset, Scene scene, Camera cam, RenderTexture rt)
    {
        if (asset == null) return false;
        GameObject prefab = null;
        if (asset is HullStats h) prefab = h.GetVisualPrefab(1);
        else if (asset is TurretStats t) prefab = t.GetVisualPrefab(1);
        else if (asset is BaseAttribute a) prefab = a.iconModel != null ? a.iconModel : a.At(1)?.visualPrefab;
        else if (asset is BaseStats b && b.tiers != null && b.tiers.Length > 0) prefab = b.tiers[0].visualPrefab;
        if (prefab == null) { Debug.LogWarning("No model to bake an icon for " + asset.name, asset); return false; }

        var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        try
        {
            // The base's lids are hidden, so its open slot shows.
            foreach (Transform part in model.GetComponentsInChildren<Transform>(true))
                if (part.name.StartsWith("Base_Cap_")) part.gameObject.SetActive(false);
            Frame(cam, model);

            // URP: render through a render request (Camera.Render is only a fallback for pipelines without it).
            var request = new RenderPipeline.StandardRequest { destination = rt };
            cam.targetTexture = null;
            if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
            else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;

            string path = Folder + "/" + asset.name + ".png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;   // Multiple (a new file's default here) has no main Sprite to load
            importer.mipmapEnabled = false;
            importer.maxTextureSize = Size;
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();

            var serialized = new SerializedObject(asset);
            serialized.FindProperty("icon").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }
        finally
        {
            Object.DestroyImmediate(model);
        }
        return true;
    }

    // A 3/4 view from the front-right and a bit above, far enough away to fit the whole model.
    static void Frame(Camera cam, GameObject model)
    {
        // Only meshes: particle and trail renderers have huge bounds that would shrink the model to a dot.
        Bounds bounds = default;
        bool any = false;
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
        {
            if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
            if (any) bounds.Encapsulate(r.bounds); else { bounds = r.bounds; any = true; }
        }
        if (!any) return;

        float radius = bounds.extents.magnitude;
        float distance = radius / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.8f;   // the bounding sphere is loose, so a bit closer fills the icon
        Vector3 direction = new Vector3(1f, 0.7f, 1f).normalized;   // the models face +Z
        cam.transform.position = bounds.center + direction * distance;
        cam.transform.LookAt(bounds.center);

        // The 0.8 above crops tall thin models (a mast): back off until every bounds corner is inside the icon.
        for (int step = 0; step < 12 && !CornersInView(cam, bounds); step++)
        {
            distance *= 1.1f;
            cam.transform.position = bounds.center + direction * distance;
        }
        cam.nearClipPlane = Mathf.Max(0.01f, distance - radius * 1.2f);
        cam.farClipPlane = distance + radius * 1.2f;
    }

    static bool CornersInView(Camera cam, Bounds b)
    {
        for (int i = 0; i < 8; i++)
        {
            Vector3 c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
            Vector3 v = cam.WorldToViewportPoint(c);
            if (v.x < 0.02f || v.x > 0.98f || v.y < 0.02f || v.y > 0.98f) return false;
        }
        return true;
    }
}
