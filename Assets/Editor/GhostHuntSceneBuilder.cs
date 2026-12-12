using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class GhostHuntSceneBuilder
{
    private const string RootName = "Ghost Hunting Scene";
    private const string ModelFolder = "Assets/Generated/GhostModels";

    [MenuItem("Ghost Hunting/Подготовить сцену")]
    private static void BuildScene()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("Останови Play Mode перед подготовкой сцены.");
            return;
        }

        var scene = SceneManager.GetActiveScene();
        var previousRoot = GameObject.Find(RootName);
        if (previousRoot != null) Undo.DestroyObjectImmediate(previousRoot);

        if (Camera.main != null && Camera.main.gameObject.scene == scene)
            Undo.DestroyObjectImmediate(Camera.main.gameObject);
        var oldDirectionalLight = GameObject.Find("Directional Light");
        if (oldDirectionalLight != null && oldDirectionalLight.scene == scene)
            Undo.DestroyObjectImmediate(oldDirectionalLight);

        var root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Подготовить Ghost Hunting");
        SceneManager.MoveGameObjectToScene(root, scene);

        var managerObject = Child(root.transform, "Game Manager");
        managerObject.AddComponent<GhostHuntPrototype>();

        var player = Child(root.transform, "Player");
        var controller = player.AddComponent<CharacterController>();
        controller.height = 1.7f;
        controller.radius = 0.25f;
        controller.center = new Vector3(0f, 0.85f, 0f);

        var cameraObject = Child(player.transform, "Main Camera");
        cameraObject.tag = "MainCamera";
        cameraObject.transform.localPosition = new Vector3(0f, 1.65f, 0f);
        cameraObject.AddComponent<Camera>();

        var environment = Child(root.transform, "Environment");
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Floor";
        floor.transform.SetParent(environment.transform, false);
        floor.transform.position = new Vector3(0f, -0.1f, 0f);
        floor.transform.localScale = new Vector3(30f, 0.2f, 30f);

        var lightObject = Child(environment.transform, "Room Light");
        lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        var light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 0.8f;

        EnsureFolder("Assets/Generated");
        EnsureFolder(ModelFolder);
        var pool = Child(root.transform, "Ghost Pool (25, выключены до волны)");

        for (var index = 0; index < 25; index++)
        {
            var kind = (GhostHuntPrototype.GhostKind)(index % 3);
            var ring = index / 8;
            var slot = index % 8;
            var angle = (slot * 45f + ring * 22.5f) * Mathf.Deg2Rad;
            var radius = 3.2f + ring * 1.05f;
            var ghost = Child(pool.transform, string.Format("{0} {1:00}", GhostName(kind), index + 1));
            ghost.transform.position = new Vector3(Mathf.Cos(angle) * radius, 1.25f, Mathf.Sin(angle) * radius);
            var actor = ghost.AddComponent<GhostPrototypeActor>();
            actor.kind = kind;
            actor.index = index;
            GhostHuntPrototype.BuildGhostVisual(ghost, kind);
            PersistModelAssets(ghost, kind);
            ghost.SetActive(false);
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = root;
        Debug.Log("Сцена подготовлена. Все 25 призраков находятся в выключенном пуле Hierarchy. Сохрани сцену (Ctrl+S).");
    }

    private static GameObject Child(Transform parent, string name)
    {
        var child = new GameObject(name);
        child.transform.SetParent(parent, false);
        return child;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        var separator = path.LastIndexOf('/');
        var parent = path.Substring(0, separator);
        var folder = path.Substring(separator + 1);
        AssetDatabase.CreateFolder(parent, folder);
    }

    private static void PersistModelAssets(GameObject ghost, GhostHuntPrototype.GhostKind kind)
    {
        var safeKind = kind.ToString();
        foreach (var filter in ghost.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = filter.sharedMesh;
            if (mesh == null || mesh.name == "Sphere" || mesh.name == "Cube" || AssetDatabase.Contains(mesh)) continue;
            AssetDatabase.CreateAsset(mesh, AssetDatabase.GenerateUniqueAssetPath(
                ModelFolder + "/Модель_" + safeKind + ".asset"));
        }

        foreach (var renderer in ghost.GetComponentsInChildren<Renderer>(true))
        {
            var material = renderer.sharedMaterial;
            if (material == null || AssetDatabase.Contains(material)) continue;
            AssetDatabase.CreateAsset(material, AssetDatabase.GenerateUniqueAssetPath(
                ModelFolder + "/Материал_" + safeKind + "_" + material.GetInstanceID() + ".mat"));
        }
    }

    private static string GhostName(GhostHuntPrototype.GhostKind kind)
    {
        switch (kind)
        {
            case GhostHuntPrototype.GhostKind.Knocker: return "Стукач";
            case GhostHuntPrototype.GhostKind.Shadow: return "Тень";
            default: return "Полтергейст";
        }
    }
}
