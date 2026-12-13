using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Tool = GhostToolDisplay.ToolType;

/// <summary>
/// A dependency-free playable desktop prototype for the Ghost Hunting project.
/// It intentionally uses Unity's built-in primitives so the core loop can be
/// reviewed before Meta XR/MRUK packages and a Quest scene are configured.
/// </summary>
public sealed class GhostHuntPrototype : MonoBehaviour
{
    public enum GhostKind { Knocker, Shadow, Poltergeist }

    private sealed class Ghost
    {
        public GameObject Root;
        public GhostKind Kind;
        public bool Weakened;
        public float Phase;
        public Vector3 BasePosition;
        public Quaternion BaseRotation;
        public GhostPrototypeActor Actor;
        public GhostBehaviorCue Cue;
        public bool Revealed;
    }

    private readonly List<Ghost> ghosts = new List<Ghost>();
    private readonly List<Ghost> ghostPool = new List<Ghost>();
    private readonly List<GhostToolDisplay> toolDisplays = new List<GhostToolDisplay>();
    private Camera playerCamera;
    private Light uvBeam;
    private Transform handAnchor;
    private GhostToolDisplay heldTool;
    private Tool CurrentTool => heldTool.kind;
    private int wave = 1;
    private int captured;
    private int totalCaptured;
    private int waveTarget;
    private float aimProgress;
    private Ghost scanningGhost;
    private Ghost emfTarget;
    private GhostToolDisplay placedTrap;
    private const float CaptureRadius = 1.65f;
    private bool finished;
    private bool paused;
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

        uvBeam = playerCamera.transform.Find("UV Beam")?.GetComponent<Light>();
        toolDisplays.AddRange(FindObjectsByType<GhostToolDisplay>(FindObjectsSortMode.None));

        var actors = FindObjectsByType<GhostPrototypeActor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        System.Array.Sort(actors, (a, b) => a.index.CompareTo(b.index));
        foreach (var actor in actors)
        {
            var ghost = new Ghost
            {
                Root = actor.gameObject,
                Kind = actor.kind,
                Actor = actor,
                Cue = actor.GetComponent<GhostBehaviorCue>(),
                BaseRotation = actor.transform.rotation,
                BasePosition = actor.transform.position,
                Phase = Random.Range(0f, 6.28f)
            };
            ghost.Root.SetActive(false);
            ghostPool.Add(ghost);
        }

        if (ghostPool.Count < 25)
        {
            Debug.LogError("Ghost Hunting: в сцене должен быть пул из 25 призраков.");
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

        if (paused || finished)
        {
            if (uvBeam != null) uvBeam.enabled = false;
        }
        if (paused) return;
        if (finished)
        {
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) ResetRun();
            return;
        }
        HandleMovement();
        HandleToolSelection();
        if (uvBeam != null)
            uvBeam.enabled = heldTool != null && CurrentTool == Tool.Uv && Mouse.current != null &&
                Mouse.current.leftButton.isPressed && Cursor.lockState == CursorLockMode.Locked;
        UpdateGhosts();
        UpdateTrap();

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
        var mouse = Mouse.current;
        if (mouse == null) return;

        if (Cursor.lockState != CursorLockMode.Locked)
        {
            if (mouse.leftButton.wasPressedThisFrame)
                Cursor.lockState = CursorLockMode.Locked;
            return;
        }

        if (mouse.rightButton.wasPressedThisFrame && heldTool != null)
        {
            DropHeldTool();
            return;
        }

        if (!mouse.leftButton.wasPressedThisFrame || TrySelectTool()) return;
        if (heldTool == null) return;
        if (CurrentTool == Tool.Trap) TryTrap();
    }

    private bool TrySelectTool()
    {
        var ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
        if (!Physics.Raycast(ray, out var hit, 3f)) return false;
        var display = hit.collider.GetComponentInParent<GhostToolDisplay>();
        if (display == null) return false;

        SelectTool(display);
        return true;
    }

    private void SelectTool(GhostToolDisplay display)
    {
        if (heldTool != null)
            heldTool.ReturnToRow();

        if (display == placedTrap) placedTrap = null;
        heldTool = display;
        heldTool.PickUp(handAnchor);
        aimProgress = 0f;
        status = "Выбран прибор: " + ToolName(CurrentTool) + ".";
    }

    private void DropHeldTool()
    {
        var dropPosition = playerTransform.position
            + playerTransform.forward * 1.15f
            + Vector3.up * 1.15f;

        heldTool.DropAt(dropPosition);
        heldTool = null;
        aimProgress = 0f;
        status = "Прибор оставлен в воздухе. Наведи прицел и нажми ЛКМ, чтобы взять.";
    }

    private void UpdateGhosts()
    {
        var ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
        Ghost aimed = null;
        if (Physics.Raycast(ray, out var hit, 12f))
            aimed = FindGhost(hit.transform);

        var usingEmf = heldTool != null && CurrentTool == Tool.Emf;
        emfTarget = usingEmf ? FindEmfTarget(ray) : null;

        foreach (var ghost in ghosts)
        {
            if (!ghost.Weakened)
            {
                ghost.Phase += Time.deltaTime;
                var phase = ghost.Phase;
                var localMotion = ghost.Kind switch
                {
                    GhostKind.Knocker => new Vector3(Mathf.Sin(phase * 0.8f) * 0.32f, 0f, 0f),
                    GhostKind.Shadow => new Vector3(0f, 0f, Mathf.Sin(phase * 0.55f) * 0.42f),
                    _ => new Vector3(Mathf.Cos(phase) * 0.5f, 0f, Mathf.Sin(phase) * 0.5f)
                };
                localMotion.y = Mathf.Sin(phase * 1.35f) * 0.035f;
                ghost.Root.transform.position = ghost.BasePosition + ghost.BaseRotation * localMotion;
            }

            var close = Vector3.Distance(playerTransform.position, ghost.Root.transform.position) <= 2f;
            var detecting = ghost == emfTarget;
            var inLight = ghost == aimed && uvBeam != null && uvBeam.enabled;
            if (ghost.Kind == GhostKind.Poltergeist)
                ghost.Revealed |= detecting || inLight || (close && CanSee(ghost));
            else if (ghost.Kind != GhostKind.Shadow)
                ghost.Revealed |= close || inLight;
            var visible = ghost.Revealed || detecting;
            ghost.Actor.SetAppearance(visible, ghost.Weakened);
            ghost.Cue?.Tick(visible, ghost.Weakened);

            if (usingEmf && ghost.Kind == GhostKind.Shadow && !ghost.Weakened &&
                Vector3.Distance(playerTransform.position, ghost.Root.transform.position) <= 3f)
                Weaken(ghost);
        }

        var scanning = aimed != null && !aimed.Weakened && aimed.Kind == GhostKind.Knocker &&
            heldTool != null && CurrentTool == Tool.Uv && Mouse.current != null &&
            Mouse.current.leftButton.isPressed && Cursor.lockState == CursorLockMode.Locked;
        if (!scanning || scanningGhost != aimed) aimProgress = 0f;
        scanningGhost = scanning ? aimed : null;
        if (scanning)
        {
            aimProgress += Time.deltaTime;
            if (aimProgress >= 2f) Weaken(aimed);
        }
        else if (aimed != null && aimed.Revealed && !aimed.Weakened)
        {
            status = "Это " + GhostName(aimed.Kind) + ". Нужен прибор: " + RequiredTool(aimed.Kind) + ".";
        }
    }

    private Ghost FindEmfTarget(Ray ray)
    {
        Ghost closest = null;
        var reach = 12f;
        foreach (var ghost in ghosts)
        {
            if (!ghost.Actor.TryScan(ray, reach, out var hit)) continue;
            closest = ghost;
            reach = hit.distance;
        }
        return closest;
    }

    private bool CanSee(Ghost ghost)
    {
        var position = ghost.Root.transform.position;
        var point = playerCamera.WorldToViewportPoint(position);
        if (point.z <= 0f || point.x < 0f || point.x > 1f || point.y < 0f || point.y > 1f)
            return false;

        return !Physics.Linecast(playerCamera.transform.position, position, out var hit) ||
            FindGhost(hit.transform) == ghost;
    }

    private void Weaken(Ghost ghost)
    {
        ghost.Weakened = true;
        ghost.Revealed = true;
        ghost.Actor.SetAppearance(true, true);
        aimProgress = 0f;
        status = GhostName(ghost.Kind) + " ослаблен. Поставь ловушку рядом.";
    }

    private void TryTrap()
    {
        var ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
        if (!Physics.Raycast(ray, out var hit, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
            Vector3.Dot(hit.normal, Vector3.up) < 0.95f ||
            FindGhost(hit.transform) != null || hit.collider.GetComponentInParent<GhostToolDisplay>() != null)
        {
            status = "Наведи прицел на пол или стол в пределах 3 м и нажми ЛКМ.";
            return;
        }

        placedTrap = heldTool;
        placedTrap.PlaceTrap(hit.point);
        heldTool = null;
        aimProgress = 0f;
        status = "Ловушка активна. Ослабь призрака в пределах купола.";
    }

    private void UpdateTrap()
    {
        if (placedTrap == null || !placedTrap.IsTrapArmed) return;

        Ghost target = null;
        var nearest = CaptureRadius * CaptureRadius;
        foreach (var ghost in ghosts)
        {
            if (!ghost.Weakened && ghost.Kind != GhostKind.Poltergeist) continue;
            var offset = ghost.Root.transform.position - placedTrap.TrapFieldCenter;
            var distance = offset.sqrMagnitude;
            if (offset.y < 0f || distance > nearest) continue;
            target = ghost;
            nearest = distance;
        }

        if (target == null) return;

        placedTrap.CaptureGhost();
        target.Root.SetActive(false);
        ghosts.Remove(target);
        captured++;
        totalCaptured++;
        status = "Призрак пойман. Ловушку можно забрать.";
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
        var previousWaveCount = wave - 1;
        var firstGhost = (previousWaveCount * previousWaveCount + 5 * previousWaveCount) / 2;

        for (var i = 0; i < waveTarget; i++)
        {
            var ghost = ghostPool[firstGhost + i];
            ghost.Root.transform.SetPositionAndRotation(ghost.BasePosition, ghost.BaseRotation);
            ghost.Revealed = false;
            ghost.Phase = Random.Range(0f, 6.28f);
            ghost.Weakened = false;
            ghost.Root.SetActive(true);
            ghost.Actor.SetAppearance(false, false);
            ghosts.Add(ghost);
        }

        status = heldTool != null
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
        foreach (var display in toolDisplays)
            display.ReturnToRow();
        heldTool = null;
        placedTrap = null;
        scanningGhost = null;
        emfTarget = null;
        aimProgress = 0f;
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
        GUI.Label(new Rect(32, 55, 320, 24), "Поймано: " + captured + "/" + waveTarget + "    Прибор: " + (heldTool != null ? ToolName(CurrentTool) : "не выбран"));
        GUI.Label(new Rect(32, 82, 320, 42), status);
        GUI.Label(new Rect(32, 122, 700, 24), "WASD — движение · мышь — обзор · ЛКМ — взять прибор или поставить ловушку · удерживать ЛКМ — УФ · ПКМ — отпустить");
        GUI.color = old;

        if (heldTool != null && CurrentTool == Tool.Emf && !paused && !finished)
        {
            var reading = "Наведи EMF на аномалию";
            if (emfTarget != null && emfTarget.Root.activeInHierarchy)
            {
                var detected = emfTarget.Kind == GhostKind.Shadow ? "Обнаружена " : "Обнаружен ";
                reading = detected + GhostName(emfTarget.Kind);
            }
            GUI.Box(new Rect(Screen.width - 270f, Screen.height - 68f, 250f, 48f), "EMF\n" + reading);
        }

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
            default: return "ловушка";
        }
    }

    private static string RequiredTool(GhostKind kind)
    {
        return kind == GhostKind.Knocker ? "УФ-фонарь" : kind == GhostKind.Shadow ? "EMF-сканер" : "ловушка";
    }

    private static string GhostName(GhostKind kind)
    {
        return kind == GhostKind.Knocker ? "Стукач" : kind == GhostKind.Shadow ? "Тень" : "Полтергейст";
    }


}
