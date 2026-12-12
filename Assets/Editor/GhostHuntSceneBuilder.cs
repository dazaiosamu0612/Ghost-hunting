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

        EnsureFolder("Assets/Generated");
        EnsureFolder(ModelFolder);
        EnsureFolder("Assets/Generated/ToolMaterials");
        var floatingTools = Child(player.transform, "Floating Tools (перед игроком)");
        BuildFloatingTool(floatingTools.transform, GhostToolDisplay.ToolType.Emf, new Vector3(0f, 1.50f, 1.25f), 0);
        BuildFloatingTool(floatingTools.transform, GhostToolDisplay.ToolType.Uv, new Vector3(0f, 1.20f, 1.25f), 1);
        BuildFloatingTool(floatingTools.transform, GhostToolDisplay.ToolType.Flash, new Vector3(0f, 0.90f, 1.25f), 2);
        BuildFloatingTool(floatingTools.transform, GhostToolDisplay.ToolType.Trap, new Vector3(0f, 0.60f, 1.25f), 3);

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

    private static void BuildFloatingTool(Transform parent, GhostToolDisplay.ToolType type, Vector3 position, int index)
    {
        var root = Child(parent, ToolName(type));
        root.transform.localPosition = position;
        var display = root.AddComponent<GhostToolDisplay>();
        display.kind = type;
        display.phaseOffset = index * 1.3f;
        var bounds = root.AddComponent<BoxCollider>();
        bounds.size = type == GhostToolDisplay.ToolType.Uv
            ? new Vector3(0.18f, 0.18f, 0.48f)
            : new Vector3(0.28f, 0.30f, 0.20f);

        var color = ToolColor(type);
        var material = GetToolMaterial(type, color);
        var dark = GetToolMaterial(type + "_корпус", new Color(0.08f, 0.10f, 0.14f));

        if (type == GhostToolDisplay.ToolType.Emf)
        {
            AddPart(root.transform, PrimitiveType.Cube, "Корпус EMF", Vector3.zero, new Vector3(0.22f, 0.26f, 0.11f), dark, Quaternion.identity);
            AddPart(root.transform, PrimitiveType.Cube, "Экран EMF", new Vector3(0f, 0.035f, 0.061f), new Vector3(0.15f, 0.10f, 0.015f), material, Quaternion.identity);
            AddPart(root.transform, PrimitiveType.Sphere, "Световой датчик", new Vector3(0f, -0.085f, 0.065f), new Vector3(0.05f, 0.05f, 0.025f), material, Quaternion.identity);
        }
        else if (type == GhostToolDisplay.ToolType.Uv)
        {
            AddPart(root.transform, PrimitiveType.Cylinder, "УФ-фонарь", Vector3.zero, new Vector3(0.08f, 0.22f, 0.08f), dark, Quaternion.Euler(90f, 0f, 0f));
            AddPart(root.transform, PrimitiveType.Sphere, "УФ-линза", new Vector3(0f, 0f, 0.22f), new Vector3(0.14f, 0.14f, 0.08f), material, Quaternion.identity);
        }
        else if (type == GhostToolDisplay.ToolType.Flash)
        {
            AddPart(root.transform, PrimitiveType.Cube, "Ручка вспышки", new Vector3(0f, -0.045f, 0f), new Vector3(0.12f, 0.18f, 0.10f), dark, Quaternion.identity);
            AddPart(root.transform, PrimitiveType.Cube, "Головка вспышки", new Vector3(0f, 0.075f, 0f), new Vector3(0.24f, 0.10f, 0.18f), material, Quaternion.identity);
            AddPart(root.transform, PrimitiveType.Sphere, "Лампа вспышки", new Vector3(0f, 0.075f, 0.095f), new Vector3(0.10f, 0.06f, 0.025f), dark, Quaternion.identity);
        }
        else
        {
            AddPart(root.transform, PrimitiveType.Cube, "Основание ловушки", new Vector3(0f, -0.10f, 0f), new Vector3(0.28f, 0.07f, 0.22f), dark, Quaternion.identity);
            AddPart(root.transform, PrimitiveType.Cylinder, "Дуга ловушки", new Vector3(0f, 0.03f, 0f), new Vector3(0.10f, 0.17f, 0.10f), material, Quaternion.Euler(90f, 0f, 0f));
            AddPart(root.transform, PrimitiveType.Sphere, "Индикатор ловушки", new Vector3(0f, -0.02f, 0.115f), new Vector3(0.06f, 0.06f, 0.025f), material, Quaternion.identity);
        }
    }

    private static void AddPart(Transform parent, PrimitiveType shape, string name, Vector3 position, Vector3 scale, Material material, Quaternion rotation)
    {
        var part = GameObject.CreatePrimitive(shape);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localRotation = rotation;
        part.transform.localScale = scale;
        var collider = part.GetComponent<Collider>();
        if (collider != null) collider.enabled = false;
        part.GetComponent<Renderer>().sharedMaterial = material;
    }

    private static Material GetToolMaterial(GhostToolDisplay.ToolType type, Color color)
    {
        var path = "Assets/Generated/ToolMaterials/" + type + ".mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;

        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var material = new Material(shader) { name = type.ToString() };
        material.color = color;
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", color * 0.25f);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static Color ToolColor(GhostToolDisplay.ToolType type)
    {
        switch (type)
        {
            case GhostToolDisplay.ToolType.Emf: return new Color(0.20f, 0.95f, 0.52f);
            case GhostToolDisplay.ToolType.Uv: return new Color(0.62f, 0.30f, 1f);
            case GhostToolDisplay.ToolType.Flash: return new Color(1f, 0.62f, 0.18f);
            default: return new Color(0.20f, 0.82f, 1f);
        }
    }

    private static string ToolName(GhostToolDisplay.ToolType type)
    {
        switch (type)
        {
            case GhostToolDisplay.ToolType.Emf: return "Плавающий EMF";
            case GhostToolDisplay.ToolType.Uv: return "Плавающий УФ-фонарь";
            case GhostToolDisplay.ToolType.Flash: return "Плавающая вспышка";
            default: return "Плавающая ловушка";
        }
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
