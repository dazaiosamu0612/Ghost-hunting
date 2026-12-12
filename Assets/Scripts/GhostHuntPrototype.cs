using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// A dependency-free playable desktop prototype for the Ghost Hunting project.
/// It intentionally uses Unity's built-in primitives so the core loop can be
/// reviewed before Meta XR/MRUK packages and a Quest scene are configured.
/// </summary>
public sealed class GhostHuntPrototype : MonoBehaviour
{
    private enum Tool { Emf, Uv, Flash, Trap }
    public enum GhostKind { Knocker, Shadow, Poltergeist }

    private sealed class Ghost
    {
        public GameObject Root;
        public GhostKind Kind;
        public float Progress;
        public bool Weakened;
        public float Phase;
        public Vector3 BasePosition;
    }

    private readonly List<Ghost> ghosts = new List<Ghost>();
    private readonly List<Ghost> ghostPool = new List<Ghost>();
    private readonly List<GhostToolDisplay> toolDisplays = new List<GhostToolDisplay>();
    private Camera playerCamera;
    private Tool currentTool;
    private int wave = 1;
    private int captured;
    private int totalCaptured;
    private int waveTarget;
    private float waveElapsed;
    private float aimProgress;
    private float flashReadyAt;
    private bool finished;
    private bool paused;
    private string status = "Найди призрака. Наведи прицел и используй подходящий прибор.";
    private Vector2 look;
    private CharacterController controller;

    private static readonly Color KnockerColor = new Color(0.35f, 0.9f, 1f);
    private static readonly Color ShadowColor = new Color(0.72f, 0.55f, 1f);
    private static readonly Color PoltergeistColor = new Color(1f, 0.45f, 0.25f);
    private static readonly Dictionary<GhostKind, Mesh> GhostMeshes = new Dictionary<GhostKind, Mesh>();
    private static readonly Dictionary<string, Material> GhostMaterials = new Dictionary<string, Material>();

    private void Awake()
    {
        playerCamera = Camera.main;
        controller = FindObjectOfType<CharacterController>();
        if (playerCamera == null || controller == null)
        {
            Debug.LogError("Ghost Hunting: в сцене нужны Main Camera и CharacterController. Используй меню Ghost Hunting > Подготовить сцену.");
            enabled = false;
            return;
        }

        toolDisplays.AddRange(FindObjectsOfType<GhostToolDisplay>());
        SelectTool(currentTool);

        var actors = FindObjectsOfType<GhostPrototypeActor>(true);
        System.Array.Sort(actors, (a, b) => a.index.CompareTo(b.index));
        foreach (var actor in actors)
        {
            var ghost = new Ghost
            {
                Root = actor.gameObject,
                Kind = actor.kind,
                BasePosition = actor.transform.position,
                Phase = Random.Range(0f, 6.28f)
            };
            ghost.Root.SetActive(false);
            ghostPool.Add(ghost);
        }

        if (ghostPool.Count < 25)
        {
            Debug.LogError("Ghost Hunting: в сцене должен быть пул из 25 призраков. Выполни Ghost Hunting > Подготовить сцену.");
            enabled = false;
            return;
        }

        StartWave();
        Cursor.lockState = CursorLockMode.Locked;
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            paused = !paused;
            Cursor.lockState = paused ? CursorLockMode.None : CursorLockMode.Locked;
        }

        if (paused) return;
        if (finished)
        {
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) ResetRun();
            return;
        }
        HandleMovement();
        HandleToolSelection();
        UpdateGhosts();
        waveElapsed += Time.deltaTime;

        if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
        {
            ResetRun();
        }
    }

    private void HandleMovement()
    {
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            look.x += Mouse.current != null ? Mouse.current.delta.ReadValue().x * 0.08f : 0f;
            look.y -= Mouse.current != null ? Mouse.current.delta.ReadValue().y * 0.08f : 0f;
            look.y = Mathf.Clamp(look.y, -80f, 80f);
            playerCamera.transform.localRotation = Quaternion.Euler(look.y, 0f, 0f);
            controller.transform.rotation = Quaternion.Euler(0f, look.x, 0f);
        }

        var x = ((Keyboard.current != null && Keyboard.current.dKey.isPressed) ? 1f : 0f) - ((Keyboard.current != null && Keyboard.current.aKey.isPressed) ? 1f : 0f);
        var z = ((Keyboard.current != null && Keyboard.current.wKey.isPressed) ? 1f : 0f) - ((Keyboard.current != null && Keyboard.current.sKey.isPressed) ? 1f : 0f);
        var move = controller.transform.right * x + controller.transform.forward * z;
        controller.SimpleMove(move.normalized * ((Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed) ? 4.5f : 2.7f));
    }

    private void HandleToolSelection()
    {
        if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame) return;

        if (Cursor.lockState != CursorLockMode.Locked)
        {
            Cursor.lockState = CursorLockMode.Locked;
            return;
        }

        if (TrySelectFloatingTool()) return;
        if (currentTool == Tool.Flash) TryFlash();
        else if (currentTool == Tool.Trap) TryTrap();
    }

    private bool TrySelectFloatingTool()
    {
        var ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
        if (!Physics.Raycast(ray, out var hit, 3f)) return false;
        var display = hit.collider.GetComponentInParent<GhostToolDisplay>();
        if (display == null) return false;

        SelectTool((Tool)display.kind);
        return true;
    }

    private void SelectTool(Tool tool)
    {
        currentTool = tool;
        aimProgress = 0f;
        status = "Выбран прибор: " + ToolName(tool) + ".";
        foreach (var display in toolDisplays)
            display.SetSelected((int)display.kind == (int)tool);
    }

    private void UpdateGhosts()
    {
        if (ghosts.Count == 0) return;
        var ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
        Ghost aimed = null;
        if (Physics.Raycast(ray, out var hit, 12f))
        {
            for (var i = 0; i < ghosts.Count; i++)
            {
                if (hit.transform == ghosts[i].Root.transform ||
                    hit.transform.IsChildOf(ghosts[i].Root.transform))
                {
                    aimed = ghosts[i];
                    break;
                }
            }
        }

        if (aimed == null || aimed.Weakened || !IsMatchingTool(aimed))
        {
            aimProgress = 0f;
            if (aimed != null && !aimed.Weakened)
                status = "Это " + GhostName(aimed.Kind) + ". Нужен прибор: " + RequiredTool(aimed.Kind) + ".";
        }
        else if (currentTool == Tool.Flash)
        {
            aimProgress = 0f;
        }
        else if (Mouse.current != null && Mouse.current.leftButton.isPressed)
        {
            aimProgress += Time.deltaTime;
            if (aimProgress >= 2f)
            {
                aimed.Weakened = true;
                aimProgress = 0f;
                status = GhostName(aimed.Kind) + " ослаблен! Поставь ловушку рядом (4).";
            }
        }

        for (var i = ghosts.Count - 1; i >= 0; i--)
        {
            var ghost = ghosts[i];
            ghost.Phase += Time.deltaTime;
            // Keep the bob relative to a fixed base; never accumulate offsets.
            var hover = Mathf.Sin(ghost.Phase * 1.35f) * 0.035f;
            ghost.Root.transform.position = ghost.BasePosition + Vector3.up * hover;
            ghost.Root.transform.LookAt(playerCamera.transform.position);

            if (!ghost.Weakened)
            {
                var destination = controller.transform.position;
                destination.y = ghost.BasePosition.y;
                var flatOffset = ghost.BasePosition - destination;
                flatOffset.y = 0f;
                if (flatOffset.magnitude > 1.8f)
                    ghost.BasePosition = Vector3.MoveTowards(ghost.BasePosition, destination, (0.16f + wave * 0.035f) * Time.deltaTime);
            }
        }
    }

    private bool IsMatchingTool(Ghost ghost)
    {
        return (ghost.Kind == GhostKind.Knocker && currentTool == Tool.Uv) ||
               (ghost.Kind == GhostKind.Shadow && currentTool == Tool.Flash) ||
               (ghost.Kind == GhostKind.Poltergeist && currentTool == Tool.Emf);
    }

    private void TryFlash()
    {
        if (Time.time < flashReadyAt) return;
        flashReadyAt = Time.time + 3f;
        var ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
        if (Physics.Raycast(ray, out var hit, 12f))
        {
            var ghost = FindGhost(hit.transform);
            if (ghost != null && ghost.Kind == GhostKind.Shadow && !ghost.Weakened)
            {
                ghost.Weakened = true;
                status = "Тень ослаблена вспышкой! Поставь ловушку рядом (4).";
                return;
            }
        }
        status = "Вспышка сработала. Перезарядка 3 секунды.";
    }

    private void TryTrap()
    {
        Ghost target = null;
        var nearest = 3f;
        foreach (var ghost in ghosts)
        {
            var distance = Vector3.Distance(controller.transform.position, ghost.Root.transform.position);
            if (ghost.Weakened && distance < nearest)
            {
                target = ghost;
                nearest = distance;
            }
        }

        if (target == null)
        {
            status = "Ловушка ставится рядом с ослабленным призраком (до 3 м).";
            return;
        }

        target.Root.SetActive(false);
        ghosts.Remove(target);
        captured++;
        totalCaptured++;
        status = "Призрак пойман!";
        if (captured >= waveTarget) CompleteWave();
    }

    private Ghost FindGhost(Transform hit)
    {
        foreach (var ghost in ghosts)
            if (hit == ghost.Root.transform || hit.IsChildOf(ghost.Root.transform)) return ghost;
        return null;
    }

    private void StartWave()
    {
        captured = 0;
        waveTarget = 2 + wave;
        waveElapsed = 0f;
        var previousWaveCount = wave - 1;
        var firstGhost = (previousWaveCount * previousWaveCount + 5 * previousWaveCount) / 2;

        for (var i = 0; i < waveTarget; i++)
        {
            var ghost = ghostPool[firstGhost + i];
            ghost.BasePosition = ghost.Root.transform.position;
            ghost.Phase = Random.Range(0f, 6.28f);
            ghost.Weakened = false;
            ghost.Root.SetActive(true);
            ghosts.Add(ghost);
        }

        status = "Волна " + wave + ": поймай " + waveTarget + " призраков.";
    }

    public static void BuildGhostVisual(GameObject root, GhostKind kind)
    {
        var body = GetGhostBody(kind);
        root.AddComponent<MeshFilter>().sharedMesh = body;
        root.AddComponent<MeshRenderer>().sharedMaterial = CreateGhostMaterial(ColorFor(kind), 0.72f);
        root.AddComponent<MeshCollider>().sharedMesh = body;
        AddGhostFace(root.transform, kind);
        if (kind == GhostKind.Poltergeist) AddPoltergeistFragments(root.transform, ColorFor(kind));
    }

    private static Mesh GetGhostBody(GhostKind kind)
    {
        if (!GhostMeshes.TryGetValue(kind, out var mesh) || mesh == null)
        {
            mesh = BuildGhostBody(kind);
            GhostMeshes[kind] = mesh;
        }
        return mesh;
    }

    private static Mesh BuildGhostBody(GhostKind kind)
    {
        const int segments = 24;
        var height = kind == GhostKind.Shadow ? 1.8f : kind == GhostKind.Poltergeist ? 1.42f : 1.58f;
        var width = kind == GhostKind.Shadow ? 0.72f : kind == GhostKind.Poltergeist ? 1.08f : 0.94f;
        var depth = kind == GhostKind.Shadow ? 0.62f : kind == GhostKind.Poltergeist ? 0.82f : 0.72f;
        float[] levels = { 0.03f, 0.08f, 0.24f, 0.48f, 0.69f, 0.82f, 0.94f, 1f };
        float[] radii = kind == GhostKind.Poltergeist
            ? new[] { 0.04f, 0.34f, 0.46f, 0.40f, 0.34f, 0.38f, 0.29f, 0.025f }
            : kind == GhostKind.Shadow
                ? new[] { 0.025f, 0.16f, 0.24f, 0.27f, 0.24f, 0.31f, 0.24f, 0.02f }
                : new[] { 0.035f, 0.24f, 0.33f, 0.32f, 0.30f, 0.38f, 0.28f, 0.02f };

        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        for (var ring = 0; ring < levels.Length; ring++)
        {
            for (var segment = 0; segment <= segments; segment++)
            {
                var angle = (float)segment / segments * Mathf.PI * 2f;
                var wave = kind == GhostKind.Knocker
                    ? Mathf.Sin(angle * 5f + ring * 0.7f) * (1f - levels[ring]) * 0.12f
                    : kind == GhostKind.Shadow
                        ? Mathf.Sin(angle * 3f + ring) * 0.035f
                        : Mathf.Sin(angle * 4f + ring * 0.4f) * 0.055f;
                var radius = Mathf.Max(0.012f, radii[ring] + wave);
                vertices.Add(new Vector3(Mathf.Cos(angle) * radius * width, levels[ring] * height,
                    Mathf.Sin(angle) * radius * depth));
            }
        }

        for (var ring = 0; ring < levels.Length - 1; ring++)
        {
            for (var segment = 0; segment < segments; segment++)
            {
                var lower = ring * (segments + 1) + segment;
                var upper = lower + segments + 1;
                triangles.Add(lower); triangles.Add(upper); triangles.Add(upper + 1);
                triangles.Add(lower); triangles.Add(upper + 1); triangles.Add(lower + 1);
            }
        }

        var mesh = new Mesh { name = GhostName(kind) + " sculpted body" };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Material CreateGhostMaterial(Color tint, float alpha)
    {
        var color = tint;
        color.a = alpha;
        var key = ColorUtility.ToHtmlStringRGBA(color);
        if (GhostMaterials.TryGetValue(key, out var cached) && cached != null) return cached;

        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var material = new Material(shader);
        material.color = color;
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", tint * 0.35f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0);
        material.SetFloat("_Mode", 3f);
        material.SetFloat("_Surface", 1f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.EnableKeyword("_ALPHABLEND_ON");
        material.renderQueue = 3000;
        GhostMaterials[key] = material;
        return material;
    }

    private static void AddGhostFace(Transform root, GhostKind kind)
    {
        var eyeColor = kind == GhostKind.Shadow ? new Color(1f, 0.72f, 1f)
            : kind == GhostKind.Poltergeist ? new Color(1f, 0.82f, 0.52f)
            : new Color(0.85f, 1f, 1f);
        var eyeY = kind == GhostKind.Shadow ? 1.47f : kind == GhostKind.Poltergeist ? 1.16f : 1.28f;
        for (var side = -1; side <= 1; side += 2)
        {
            var eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            eye.name = "Glowing eye";
            eye.transform.SetParent(root, false);
            eye.transform.localPosition = new Vector3(side * 0.105f, eyeY, 0.19f);
            eye.transform.localScale = new Vector3(0.07f, 0.10f, 0.045f);
            var eyeCollider = eye.GetComponent<Collider>();
            if (Application.isPlaying) Destroy(eyeCollider);
            else eyeCollider.enabled = false;
            eye.GetComponent<Renderer>().sharedMaterial = CreateGhostMaterial(eyeColor, 1f);
        }

        var mouth = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        mouth.name = "Shadowed mouth";
        mouth.transform.SetParent(root, false);
        mouth.transform.localPosition = new Vector3(0f, eyeY - 0.16f, 0.20f);
        mouth.transform.localScale = new Vector3(0.055f, 0.075f, 0.025f);
        var mouthCollider = mouth.GetComponent<Collider>();
        if (Application.isPlaying) Destroy(mouthCollider);
        else mouthCollider.enabled = false;
        mouth.GetComponent<Renderer>().sharedMaterial = CreateGhostMaterial(new Color(0.045f, 0.025f, 0.08f), 1f);
    }

    private static void AddPoltergeistFragments(Transform root, Color tint)
    {
        for (var i = 0; i < 3; i++)
        {
            var fragment = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fragment.name = "Floating debris";
            fragment.transform.SetParent(root, false);
            var angle = i * Mathf.PI * 2f / 3f;
            fragment.transform.localPosition = new Vector3(Mathf.Cos(angle) * 0.46f, 0.58f + i * 0.13f, Mathf.Sin(angle) * 0.38f);
            fragment.transform.localRotation = Quaternion.Euler(i * 23f, i * 41f, i * 31f);
            fragment.transform.localScale = new Vector3(0.13f, 0.16f, 0.12f);
            var fragmentCollider = fragment.GetComponent<Collider>();
            if (Application.isPlaying) Destroy(fragmentCollider);
            else fragmentCollider.enabled = false;
            fragment.GetComponent<Renderer>().sharedMaterial = CreateGhostMaterial(tint * 1.25f, 0.95f);
        }
    }

    private void CompleteWave()
    {
        if (wave >= 5)
        {
            finished = true;
            status = "Охота завершена! Поймано призраков: " + totalCaptured + ". Нажми R для новой игры.";
            return;
        }
        wave++;
        status = "Волна пройдена. Подготовься к следующей.";
        Invoke(nameof(StartWave), 2f);
    }

    private void ResetRun()
    {
        CancelInvoke();
        foreach (var ghost in ghostPool) ghost.Root.SetActive(false);
        ghosts.Clear();
        wave = 1;
        totalCaptured = 0;
        finished = false;
        paused = false;
        StartWave();
        Cursor.lockState = CursorLockMode.Locked;
    }

    private void OnGUI()
    {
        var old = GUI.color;
        GUI.color = new Color(0.02f, 0.03f, 0.06f, 0.8f);
        GUI.Box(new Rect(16, 16, 350, 130), GUIContent.none);
        GUI.color = Color.white;
        GUI.Label(new Rect(32, 28, 320, 24), "GHOST HUNTING  •  ВОЛНА " + wave + "/5");
        GUI.Label(new Rect(32, 55, 320, 24), "Поймано: " + captured + "/" + waveTarget + "    Прибор: " + ToolName(currentTool));
        GUI.Label(new Rect(32, 82, 320, 42), status);
        GUI.Label(new Rect(32, 122, 700, 24), "WASD — движение · мышь — обзор · наведи взгляд на плавающий прибор и нажми ЛКМ · держи ЛКМ для сканирования");
        GUI.color = old;

        var centerX = Screen.width * 0.5f;
        var centerY = Screen.height * 0.5f;
        GUI.Label(new Rect(centerX - 5, centerY - 12, 24, 24), "+");
        if (aimProgress > 0f)
        {
            GUI.Box(new Rect(centerX - 100, centerY + 24, 200, 16), GUIContent.none);
            GUI.color = new Color(0.3f, 0.85f, 1f);
            GUI.Box(new Rect(centerX - 98, centerY + 26, 196f * Mathf.Clamp01(aimProgress / 2f), 12), GUIContent.none);
            GUI.color = old;
        }

        if (paused)
        {
            GUI.Box(new Rect(Screen.width / 2f - 120, Screen.height / 2f - 40, 240, 80), "Пауза\nНажми Esc, чтобы продолжить");
        }
    }

    private static string ToolName(Tool tool)
    {
        switch (tool)
        {
            case Tool.Emf: return "EMF-сканер";
            case Tool.Uv: return "УФ-фонарь";
            case Tool.Flash: return "вспышка";
            default: return "ловушка";
        }
    }

    private static string RequiredTool(GhostKind kind)
    {
        return kind == GhostKind.Knocker ? "УФ-фонарь" : kind == GhostKind.Shadow ? "вспышка" : "EMF-сканер";
    }

    private static string GhostName(GhostKind kind)
    {
        return kind == GhostKind.Knocker ? "Стукач" : kind == GhostKind.Shadow ? "Тень" : "Полтергейст";
    }

    private static Color ColorFor(GhostKind kind)
    {
        return kind == GhostKind.Knocker ? KnockerColor : kind == GhostKind.Shadow ? ShadowColor : PoltergeistColor;
    }
}
