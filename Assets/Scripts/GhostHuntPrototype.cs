using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Tool = GhostToolDisplay.ToolType;

/// <summary>Runs the hunt in a tracked Quest room or the desktop preview scene.</summary>
public sealed class GhostHuntPrototype : MonoBehaviour
{
    public enum GhostKind { Knocker, Shadow, Poltergeist }

    private sealed class Ghost
    {
        public GameObject Root;
        public GhostKind Kind;
        public bool Weakened;
        public float WeakenedAt;
        public Vector3 FallStart;
        public Vector3 FallTarget;
        public float Phase;
        public Vector3 BasePosition;
        public Quaternion BaseRotation;
        public GhostPrototypeActor Actor;
        public GhostBehaviorCue Cue;
        public bool Revealed;
        public bool Discovered;
        public float RevealDistance;
    }

    private readonly List<Ghost> ghosts = new List<Ghost>();
    private readonly List<Ghost> ghostPool = new List<Ghost>();
    private readonly List<GhostToolDisplay> toolDisplays = new List<GhostToolDisplay>();
    private Camera playerCamera;
    private QuestHuntRoom quest;
    private QuestHuntUi questUi;
    private int questStartFrame;
    private float huntTime;
    private int found;
    private int completedWaves;
    private string lastDiscovery = "";
    private Vector3 PlayerPosition => quest != null ? quest.PlayerPosition : playerTransform.position;
    private Ray AimRay => quest != null ? quest.Aim : new Ray(playerCamera.transform.position, playerCamera.transform.forward);
    private bool UvActive => heldTool != null && CurrentTool == Tool.Uv &&
        (quest != null ? quest.UseHeld : Mouse.current != null && Mouse.current.leftButton.isPressed && Cursor.lockState == CursorLockMode.Locked);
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
    private bool pickUpTrapAfterCapture;
    private const float CaptureRadius = 1.65f;
    private const float CaptureDuration = 0.62f;
    private Ghost captive;
    private float captureStarted;
    private Vector3 captureStart;
    private Vector3 captureDestination;
    private Quaternion previousView;
    private float shadowPauseUntil;
    private float nextGhostSound;
    private float nextPropThrow;
    private bool finished;
    private bool paused;
    private bool questClockPaused;
    private float timeScaleBeforePause;
    private bool audioPausedBeforePause;
    private string status = "Выбери прибор из ряда рядом с игроком.";
    private Vector2 look;
    private Transform playerTransform;


    private void Awake()
    {
        quest = GetComponent<QuestHuntRoom>();
        questUi = GetComponent<QuestHuntUi>();
        playerCamera = quest != null ? quest.Headset : Camera.main;
        var playerObject = GameObject.FindWithTag("Player");
        playerTransform = playerObject != null ? playerObject.transform : null;
        if (playerCamera == null || playerTransform == null)
        {
            Debug.LogError("Ghost Hunting: в сцене нужны Main Camera и объект Player с тегом Player.");
            enabled = false;
            return;
        }

        handAnchor = quest != null ? quest.HandAnchor : playerCamera.transform.Find("Held Item Anchor");
        if (handAnchor == null)
        {
            Debug.LogError("Ghost Hunting: в Main Camera не найден объект Held Item Anchor.");
            enabled = false;
            return;
        }

        previousView = playerCamera.transform.rotation;
        uvBeam = playerCamera.transform.Find("UV Beam")?.GetComponent<Light>();
        toolDisplays.AddRange(FindObjectsByType<GhostToolDisplay>(FindObjectsInactive.Include, FindObjectsSortMode.None));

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

        if (quest == null)
        {
            StartWave();
            Cursor.lockState = CursorLockMode.Locked;
        }
    }

    private void Update()
    {
        if (quest != null)
        {
            UpdateQuest();
            return;
        }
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
        if (uvBeam != null) uvBeam.enabled = UvActive;
        UpdateGhosts();
        UpdateTrap();

        if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
        {
            ResetRun();
        }
    }

    public void StartQuestHunt()
    {
        if (quest == null || !quest.IsReady) return;
        quest.SetToolsVisible(true);
        foreach (var ghost in ghostPool)
        {
            ghost.Cue?.SetQuestFloor(quest.FloorY);
            quest.ConfigureActor(ghost.Actor);
        }
        previousView = playerCamera.transform.rotation;
        questStartFrame = Time.frameCount;
        ResetRun();
        UpdateQuestHud();
    }

    private void UpdateQuest()
    {
        if (!quest.IsReady || questUi == null || !questUi.IsHunting || finished) return;
        if (Time.frameCount == questStartFrame) return;
        if (quest.PausePressed)
        {
            SetQuestPaused(!paused);
            return;
        }
        if (paused) return;

        huntTime += Time.deltaTime;
        if (quest.DropPressed && heldTool != null)
            DropHeldTool();
        else if (quest.UsePressed && heldTool != null && CurrentTool == Tool.Trap)
            TryTrap();
        else if (quest.TriggerPressed)
            TrySelectTool();
        UpdateGhosts();
        UpdateTrap();
        if (finished) return;
        quest.UpdatePointer(UvActive);
        UpdateQuestHud();
    }

    private void UpdateQuestHud()
    {
        var reading = paused ? "Пауза · A — продолжить" :
            heldTool != null && CurrentTool == Tool.Emf && emfTarget != null &&
            emfTarget.Root.activeInHierarchy ? EmfReading() : lastDiscovery;
        questUi?.UpdateHud(wave, found, captured, waveTarget, huntTime, reading, aimProgress / 2f, quest.DepthAvailable);
    }

    private void SetQuestPaused(bool value)
    {
        if (paused == value) return;
        paused = value;
        if (paused)
        {
            timeScaleBeforePause = Time.timeScale;
            audioPausedBeforePause = AudioListener.pause;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            questClockPaused = true;
            quest.HidePointer();
        }
        else
        {
            RestoreQuestClock();
            previousView = playerCamera.transform.rotation;
        }
        UpdateQuestHud();
    }

    private void OnDisable()
    {
        if (questClockPaused) RestoreQuestClock();
    }

    private void RestoreQuestClock()
    {
        Time.timeScale = timeScaleBeforePause;
        AudioListener.pause = audioPausedBeforePause;
        questClockPaused = false;
        paused = false;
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

        if (mouse.leftButton.wasPressedThisFrame) UseToolOrPickUp();
    }

    private void UseToolOrPickUp()
    {
        if (TrySelectTool() || heldTool == null) return;
        if (CurrentTool == Tool.Trap) TryTrap();
    }

    private bool TrySelectTool()
    {
        var ray = AimRay;
        var reach = quest != null ? quest.DistanceToSurface(ray, 3f) : 3f;
        if (quest != null)
        {
            // The belt moves with the player and can be newer than the last physics step.
            Physics.SyncTransforms();
            // Room geometry can meet the trap collider at the surface. Allow a small
            // contact tolerance and target the placed trap directly past ghost colliders.
            if (placedTrap != null && placedTrap.CanPickUpPlacedTrap(ray, Mathf.Min(3f, reach + 0.04f)))
            {
                PickUpPlacedTrap();
                return true;
            }

            var beltTool = FindBeltTool(ray);
            if (beltTool != null)
            {
                SelectTool(beltTool);
                return true;
            }
        }
        if (!Physics.Raycast(ray, out var hit, reach)) return false;
        var display = hit.collider.GetComponentInParent<GhostToolDisplay>();
        if (display == null) return false;

        if (display == placedTrap) PickUpPlacedTrap();
        else SelectTool(display);
        return true;
    }

    private GhostToolDisplay FindBeltTool(Ray ray)
    {
        GhostToolDisplay aimed = null;
        GhostToolDisplay nearby = null;
        var nearestHit = float.PositiveInfinity;
        var nearestHand = 0.10f * 0.10f;
        foreach (var tool in toolDisplays)
        {
            var hit = tool.BeltAimDistance(ray, 1.2f);
            if (hit < nearestHit)
            {
                aimed = tool;
                nearestHit = hit;
            }

            var handDistance = tool.BeltDistanceSquared(ray.origin);
            if (handDistance < nearestHand)
            {
                nearby = tool;
                nearestHand = handDistance;
            }
        }
        return aimed != null ? aimed : nearby;
    }

    private void PickUpPlacedTrap()
    {
        if (captive != null)
            pickUpTrapAfterCapture = true;
        else if (placedTrap != null)
            SelectTool(placedTrap);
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
        if (quest != null)
            heldTool.ReturnToRow();
        else
            heldTool.DropAt(playerTransform.position + playerTransform.forward * 1.15f + Vector3.up * 1.15f);
        heldTool = null;
        aimProgress = 0f;
        status = quest != null ? "Прибор вернулся на пояс." :
            "Прибор оставлен в воздухе. Наведи прицел и нажми ЛКМ, чтобы взять.";
    }

    private void UpdateGhosts()
    {
        var ray = AimRay;
        Ghost aimed = null;
        var canAim = quest == null || quest.ControllerTracked;
        var reach = quest != null ? quest.DistanceToSurface(ray, 12f) : 12f;
        if (canAim && Physics.Raycast(ray, out var hit, reach))
            aimed = FindGhost(hit.transform);

        var turnSpeed = Quaternion.Angle(previousView, playerCamera.transform.rotation) / Mathf.Max(Time.deltaTime, 0.001f);
        previousView = playerCamera.transform.rotation;
        if (turnSpeed > 240f) shadowPauseUntil = Time.time + 0.45f;

        var usingEmf = heldTool != null && CurrentTool == Tool.Emf && (quest == null || quest.UseHeld);
        emfTarget = usingEmf && canAim ? FindEmfTarget(ray) : null;

        foreach (var ghost in ghosts)
        {
            if (ghost == captive) continue;
            UpdateGhostMotion(ghost);

            var distance = Vector3.Distance(PlayerPosition, ghost.Root.transform.position);
            var close = distance <= 2f;
            var detecting = ghost == emfTarget;
            var inLight = ghost == aimed && UvActive;
            if (ghost.Kind == GhostKind.Poltergeist)
            {
                var horizontalDistance = Vector3.ProjectOnPlane(ghost.Root.transform.position - PlayerPosition, Vector3.up);
                var nearby = quest == null ? close : horizontalDistance.sqrMagnitude < ghost.RevealDistance * ghost.RevealDistance;
                ghost.Revealed |= detecting || (nearby && CanSee(ghost));
            }
            else if (ghost.Kind != GhostKind.Shadow)
                ghost.Revealed |= close || inLight;
            if (detecting && ghost.Kind == GhostKind.Shadow && !ghost.Weakened && distance <= 3f)
                Weaken(ghost);

            var visible = ghost.Revealed || detecting;
            ghost.Cue?.Tick(ghost.Kind, visible, ghost.Weakened, PlayerPosition, ref nextGhostSound, ref nextPropThrow);
            var weakenedFor = ghost.Weakened ? Time.time - ghost.WeakenedAt : -1f;
            ghost.Actor.Present(visible, distance, ghost.Phase, weakenedFor);
            if (quest != null && !ghost.Discovered && (detecting || (visible && CanSee(ghost))))
                Discover(ghost);
        }

        var scanning = aimed != null && !aimed.Weakened && aimed.Kind == GhostKind.Knocker && UvActive;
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

    private void Discover(Ghost ghost)
    {
        if (ghost.Discovered) return;
        ghost.Discovered = true;
        found++;
        lastDiscovery = DetectionLabel(ghost.Kind);
    }

    private void UpdateGhostMotion(Ghost ghost)
    {
        if (ghost.Weakened)
        {
            if (ghost.Kind == GhostKind.Knocker)
            {
                var progress = Mathf.Clamp01((Time.time - ghost.WeakenedAt) / 0.58f);
                var fall = Vector3.Lerp(ghost.FallStart, ghost.FallTarget, progress * progress);
                ghost.Root.transform.position = fall;
            }
            return;
        }

        if (ghost.Kind == GhostKind.Shadow && Time.time < shadowPauseUntil) return;
        ghost.Phase += Time.deltaTime;
        var phase = ghost.Phase;
        var stepped = Mathf.Floor(phase * 5f) / 5f;
        var jitter = Mathf.Floor(phase * 14f) / 14f;
        var strike = ghost.Cue != null ? ghost.Cue.KnockImpact : 0f;
        var offset = ghost.Kind switch
        {
            GhostKind.Knocker => new Vector3(Mathf.Sin(stepped * 1.75f) * 0.21f,
                Mathf.Cos(stepped * 2.2f) * 0.12f, -strike * 0.18f),
            GhostKind.Shadow => new Vector3(Mathf.Sin(phase * 0.65f) * 0.8f, Mathf.Sin(phase * 1.7f) * 0.065f,
                Mathf.Cos(phase * 0.5f) * 0.26f),
            _ => new Vector3(Mathf.Cos(phase) * 0.43f + Mathf.Sin(jitter * 19f) * 0.09f,
                Mathf.Sin(jitter * 17f) * 0.11f, Mathf.Sin(phase) * 0.43f)
        };
        if (quest != null && ghost.Kind == GhostKind.Poltergeist)
            offset *= 0.18f;
        var position = ghost.BasePosition + ghost.BaseRotation * offset;
        if (quest == null || quest.Contains(position)) ghost.Root.transform.position = position;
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

        var fromEye = position - playerCamera.transform.position;
        if (quest != null && quest.DistanceToSurface(new Ray(playerCamera.transform.position, fromEye.normalized), fromEye.magnitude) < fromEye.magnitude - 0.04f)
            return false;
        return !Physics.Linecast(playerCamera.transform.position, position, out var hit) ||
            FindGhost(hit.transform) == ghost;
    }

    private void Weaken(Ghost ghost)
    {
        ghost.Weakened = true;
        ghost.Revealed = true;
        ghost.WeakenedAt = Time.time;
        if (ghost.Kind == GhostKind.Knocker)
        {
            ghost.FallStart = ghost.Root.transform.position;
            ghost.FallTarget = ghost.FallStart + ghost.BaseRotation * Vector3.forward * 0.58f;
            ghost.FallTarget.y = PlayerPosition.y + 0.32f;
        }
        aimProgress = 0f;
        status = GhostName(ghost.Kind) + " ослаблен. Поставь ловушку рядом.";
    }

    private void TryTrap()
    {
        var ray = AimRay;
        RaycastHit hit;
        var surfaceFound = quest != null ? quest.TryPlaceOnSurface(ray, 3f, out hit) :
            Physics.Raycast(ray, out hit, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
            Vector3.Dot(hit.normal, Vector3.up) >= 0.95f &&
            FindGhost(hit.transform) == null && hit.collider.GetComponentInParent<GhostToolDisplay>() == null;
        if (!surfaceFound)
        {
            status = quest != null ? "Наведи контроллер на пол или стол и нажми B." :
                "Наведи прицел на пол или стол в пределах 3 м и нажми ЛКМ.";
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
        if (captive != null)
        {
            AnimateCapture();
            return;
        }
        if (placedTrap == null || !placedTrap.IsTrapArmed) return;

        Ghost target = null;
        var nearest = CaptureRadius * CaptureRadius;
        foreach (var ghost in ghosts)
        {
            if (!ghost.Weakened && ghost.Kind != GhostKind.Poltergeist) continue;
            if (ghost.Weakened && Time.time - ghost.WeakenedAt < 0.58f) continue;
            var offset = ghost.Root.transform.position - placedTrap.TrapFieldCenter;
            var distance = offset.sqrMagnitude;
            if (offset.y < 0f || distance > nearest) continue;
            target = ghost;
            nearest = distance;
        }

        if (target == null) return;

        captive = target;
        captureStarted = Time.time;
        captureStart = target.Root.transform.position;
        captureDestination = placedTrap.TrapFieldCenter;
        placedTrap.CaptureGhost();
        target.Actor.PlayCapture();
    }

    private void AnimateCapture()
    {
        var progress = Mathf.Clamp01((Time.time - captureStarted) / CaptureDuration);
        captive.Root.transform.position = Vector3.Lerp(captureStart, captureDestination, progress * progress);
        captive.Phase += Time.deltaTime;
        var weakenedFor = captive.Weakened ? Time.time - captive.WeakenedAt : -1f;
        captive.Actor.Present(true, 0f, captive.Phase, weakenedFor, progress);
        if (progress < 1f) return;

        if (quest != null) Discover(captive);
        captive.Root.SetActive(false);
        ghosts.Remove(captive);
        captive = null;
        captured++;
        totalCaptured++;
        status = "Призрак пойман. Ловушку можно забрать.";
        if (captured >= waveTarget) CompleteWave();
        if (pickUpTrapAfterCapture)
        {
            pickUpTrapAfterCapture = false;
            PickUpPlacedTrap();
        }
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
        found = 0;
        lastDiscovery = "";
        waveTarget = 2 + wave;
        var previousWaveCount = wave - 1;
        var firstGhost = (previousWaveCount * previousWaveCount + 5 * previousWaveCount) / 2;

        for (var i = 0; i < waveTarget; i++)
        {
            var ghost = ghostPool[firstGhost + i];
            if (quest != null)
            {
                var spawn = quest.LocateGhost(ghost.Actor);
                ghost.BasePosition = spawn.position;
                ghost.BaseRotation = spawn.rotation;
                if (ghost.Kind == GhostKind.Poltergeist)
                {
                    var horizontalDistance = Vector3.ProjectOnPlane(spawn.position - PlayerPosition, Vector3.up).magnitude;
                    ghost.RevealDistance = Mathf.Clamp(horizontalDistance - 0.25f, 0.3f, 1.4f);
                }
            }
            ghost.Root.transform.SetPositionAndRotation(ghost.BasePosition, ghost.BaseRotation);
            ghost.Revealed = false;
            ghost.Discovered = false;
            ghost.Phase = Random.Range(0f, 6.28f);
            ghost.Weakened = false;
            ghost.Root.SetActive(true);
            ghost.Actor.Present(false, 20f, ghost.Phase);
            ghosts.Add(ghost);
        }

        status = heldTool != null ? "Волна " + wave + ": поймай " + waveTarget + " призраков." :
            quest != null ? "Выбери прибор на поясе." : "Выбери прибор из ряда рядом с игроком.";
    }

    private void CompleteWave()
    {
        completedWaves++;
        if (wave >= 5)
        {
            finished = true;
            if (questUi != null)
            {
                foreach (var display in toolDisplays) display.ReturnToRow();
                heldTool = null;
                placedTrap = null;
                questUi.ShowResults(completedWaves, huntTime);
            }
            status = "Охота завершена! Поймано призраков: " + totalCaptured + ". Нажми R для новой игры.";
            return;
        }
        status = "Волна пройдена. Подготовься к следующей.";
        Invoke(nameof(AdvanceWave), 2f);
    }

    private void AdvanceWave()
    {
        wave++;
        StartWave();
    }

    private void ResetRun()
    {
        if (quest != null && paused) SetQuestPaused(false);
        CancelInvoke();
        foreach (var display in toolDisplays)
            display.ReturnToRow();
        heldTool = null;
        placedTrap = null;
        pickUpTrapAfterCapture = false;
        captive = null;
        scanningGhost = null;
        emfTarget = null;
        aimProgress = 0f;
        nextGhostSound = 0f;
        nextPropThrow = 0f;
        foreach (var ghost in ghostPool) ghost.Root.SetActive(false);
        ghosts.Clear();
        wave = 1;
        totalCaptured = 0;
        completedWaves = 0;
        huntTime = 0f;
        finished = false;
        paused = false;
        StartWave();
        if (quest == null) Cursor.lockState = CursorLockMode.Locked;
    }

    private void OnGUI()
    {
        if (quest != null) return;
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
            GUI.Box(new Rect(Screen.width - 270f, Screen.height - 68f, 250f, 48f), "EMF\n" + EmfReading());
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

    private string EmfReading()
    {
        if (emfTarget == null || !emfTarget.Root.activeInHierarchy) return "Наведи EMF на аномалию";
        return DetectionLabel(emfTarget.Kind);
    }

    private static string DetectionLabel(GhostKind kind)
    {
        var prefix = kind == GhostKind.Shadow ? "Обнаружена " : "Обнаружен ";
        return prefix + GhostName(kind);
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
