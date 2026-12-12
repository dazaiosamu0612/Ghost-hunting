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
    private Transform handAnchor;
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
    private bool hasSelectedTool;
    private string status = "Выбери прибор из ряда рядом с игроком.";
    private Vector2 look;
    private Transform playerTransform;


    private void Awake()
    {
        playerCamera = Camera.main;
        var playerObject = GameObject.FindWithTag("Player");
        playerTransform = playerObject != null ? playerObject.transform : null;
        if (playerCamera == null || playerTransform == null)
        {
            Debug.LogError("Ghost Hunting: в сцене нужны Main Camera и объект Player с тегом Player.");
            enabled = false;
            return;
        }

        handAnchor = playerCamera.transform.Find("Held Item Anchor");
        if (handAnchor == null)
        {
            Debug.LogError("Ghost Hunting: в Main Camera не найден объект Held Item Anchor.");
            enabled = false;
            return;
        }

        toolDisplays.AddRange(FindObjectsOfType<GhostToolDisplay>());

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
            playerTransform.rotation = Quaternion.Euler(0f, look.x, 0f);
        }

        var x = ((Keyboard.current != null && Keyboard.current.dKey.isPressed) ? 1f : 0f) - ((Keyboard.current != null && Keyboard.current.aKey.isPressed) ? 1f : 0f);
        var z = ((Keyboard.current != null && Keyboard.current.wKey.isPressed) ? 1f : 0f) - ((Keyboard.current != null && Keyboard.current.sKey.isPressed) ? 1f : 0f);
        var move = playerTransform.right * x + playerTransform.forward * z;
        var speed = Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed ? 4.5f : 2.7f;
        playerTransform.position += move.normalized * speed * Time.deltaTime;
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
        if (!hasSelectedTool) return;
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
        hasSelectedTool = true;
        aimProgress = 0f;
        status = "Выбран прибор: " + ToolName(tool) + ".";
        foreach (var display in toolDisplays)
            display.SetSelected((int)display.kind == (int)tool, handAnchor);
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

        if (aimed == null || aimed.Weakened || !hasSelectedTool || !IsMatchingTool(aimed))
        {
            aimProgress = 0f;
            if (aimed != null && !aimed.Weakened)
                status = !hasSelectedTool
                    ? "Сначала выбери прибор из ряда рядом с игроком."
                    : "Это " + GhostName(aimed.Kind) + ". Нужен прибор: " + RequiredTool(aimed.Kind) + ".";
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
                var destination = playerTransform.position;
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
            var distance = Vector3.Distance(playerTransform.position, ghost.Root.transform.position);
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

        status = hasSelectedTool
            ? "Волна " + wave + ": поймай " + waveTarget + " призраков."
            : "Волна " + wave + ": выбери прибор из ряда рядом с игроком.";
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
        GUI.Label(new Rect(32, 55, 320, 24), "Поймано: " + captured + "/" + waveTarget + "    Прибор: " + (hasSelectedTool ? ToolName(currentTool) : "не выбран"));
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


}
