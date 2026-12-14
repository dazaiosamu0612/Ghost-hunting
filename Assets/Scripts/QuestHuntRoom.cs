using System.Collections.Generic;
using Meta.XR.EnvironmentDepth;
using Meta.XR.MRUtilityKit;
using UnityEngine;
using UnityEngine.Android;
using UnityEngine.XR.OpenXR;
using Kind = GhostHuntPrototype.GhostKind;

[DefaultExecutionOrder(-50)]
public sealed class QuestHuntRoom : MonoBehaviour
{
    [SerializeField] private Camera headset;
    [SerializeField] private Transform controllerAim;
    [SerializeField] private Transform handAnchor;
    [SerializeField] private Transform rack;
    [SerializeField] private LineRenderer pointer;
    [SerializeField] private EnvironmentDepthManager depth;
    [SerializeField] private Material shadowCloth;
    [SerializeField] private Material shadowSkin;
    [SerializeField] private Material anomalyMaterial;

    private const OVRInput.Controller Right = OVRInput.Controller.RTouch;
    private static readonly LabelFilter Walls = new LabelFilter(MRUKAnchor.SceneLabels.WALL_FACE);
    private static readonly LabelFilter PlaySurfaces = new LabelFilter(MRUKAnchor.SceneLabels.FLOOR |
        MRUKAnchor.SceneLabels.TABLE | MRUKAnchor.SceneLabels.STORAGE | MRUKAnchor.SceneLabels.COUCH |
        MRUKAnchor.SceneLabels.OTHER);
    private const string RoomPermission = "com.oculus.permission.USE_SCENE";
    private MRUKRoom room;
    private bool requesting;
    private Vector3 origin;
    private Vector3 roomCenter;
    private float floorY;
    private readonly List<MRUKAnchor> furniture = new List<MRUKAnchor>();

    public Camera Headset => headset;
    public Transform HandAnchor => handAnchor;
    public bool IsReady => room != null;
    public bool Contains(Vector3 point) => room != null && room.IsPositionInRoom(point, false);
    public Ray Aim => new Ray(controllerAim.position, controllerAim.forward);
    public bool HeadTracked => OVRPlugin.GetNodePositionTracked(OVRPlugin.Node.EyeCenter) &&
        OVRPlugin.GetNodeOrientationTracked(OVRPlugin.Node.EyeCenter);
    public bool ControllerTracked => OVRInput.GetControllerPositionTracked(Right) && OVRInput.GetControllerOrientationTracked(Right);
    public bool TriggerPressed => ControllerTracked && OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger, Right);
    public bool TriggerHeld => ControllerTracked && OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger, Right);
    public bool UsePressed => ControllerTracked && OVRInput.GetDown(OVRInput.RawButton.B, Right);
    public bool UseHeld => ControllerTracked && OVRInput.Get(OVRInput.RawButton.B, Right);
    public bool PausePressed => OVRInput.GetDown(OVRInput.RawButton.A, Right);
    public bool DropPressed => ControllerTracked && OVRInput.GetDown(OVRInput.Button.PrimaryHandTrigger, Right);
    public Vector3 PlayerPosition => new Vector3(headset.transform.position.x, floorY, headset.transform.position.z);
    public float FloorY => floorY;
    public bool DepthAvailable => depth != null && depth.IsDepthAvailable;
    public string RoomStatus { get; private set; } = "Разреши доступ к пространству и загрузи комнату Quest.";

    public void SetToolsVisible(bool visible)
    {
        if (rack == null || rack.gameObject.activeSelf == visible) return;
        if (visible) PositionBelt(true);
        rack.gameObject.SetActive(visible);
    }

    private void LateUpdate()
    {
        if (rack != null && rack.gameObject.activeSelf) PositionBelt(false);
    }

    private void PositionBelt(bool snap)
    {
        var head = headset.transform;
        var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        var rotation = rack.rotation;
        if (forward.sqrMagnitude > 0.04f)
        {
            var turn = Quaternion.LookRotation(forward);
            // Small head turns should leave the holsters in place.
            if (snap) rotation = turn;
            else rotation = Quaternion.RotateTowards(rotation, turn,
                Mathf.Min(210f * Time.deltaTime, Mathf.Max(0f, Quaternion.Angle(rotation, turn) - 25f)));
        }

        var height = floorY + (head.position.y - floorY) * 0.64f;
        var center = new Vector3(head.position.x, height, head.position.z);
        rack.SetPositionAndRotation(center + rotation * new Vector3(0f, 0f, 0.32f), rotation);
    }

    private static bool IsMetaSimulator => Application.isEditor &&
        OpenXRRuntime.name?.IndexOf("Meta XR Simulator", System.StringComparison.OrdinalIgnoreCase) >= 0;

    private void Awake()
    {
        // The simulator can supply scene data. Use the first sample room when it has none.
        if (!IsMetaSimulator) return;
        var utility = FindFirstObjectByType<MRUK>();
        if (utility == null) return;
        utility.SceneSettings.DataSource = MRUK.SceneDataSource.DeviceWithPrefabFallback;
        utility.SceneSettings.RoomIndex = 0;
    }

    private void Start()
    {
        if (rack != null)
            foreach (var tool in rack.GetComponentsInChildren<GhostToolDisplay>(true))
                tool.UseBeltSlot();
#if UNITY_ANDROID && !UNITY_EDITOR
        if (depth != null && EnvironmentDepthManager.IsSupported) depth.enabled = true;
#endif
        SetToolsVisible(false);
        Shader.SetGlobalFloat("_GhostHuntMrFade", 1f);
        if (MRUK.Instance != null) MRUK.Instance.RegisterSceneLoadedCallback(FindRoom);
    }

    private void OnDestroy()
    {
        if (MRUK.Instance != null) MRUK.Instance.SceneLoadedEvent.RemoveListener(FindRoom);
        Shader.SetGlobalFloat("_GhostHuntMrFade", 0f);
    }

    private void Update()
    {
        if (room != null) return;
        if (MRUK.Instance != null && MRUK.Instance.IsInitialized) FindRoom();
    }

    public async void RequestRoom()
    {
        if (requesting) return;
        var utility = MRUK.Instance;
        if (utility == null || (!Application.isMobilePlatform && !HeadTracked))
        {
            RoomStatus = "Подключи Quest Link или запусти Meta XR Simulator.";
            return;
        }
        if (Application.isMobilePlatform && !Permission.HasUserAuthorizedPermission(RoomPermission))
        {
            var callbacks = new PermissionCallbacks();
            callbacks.PermissionGranted += _ => RequestRoom();
            callbacks.PermissionDenied += _ => RoomStatus = "Включи доступ к пространству в настройках Quest и попробуй снова.";
            Permission.RequestUserPermission(RoomPermission, callbacks);
            return;
        }

        requesting = true;
        RoomStatus = "Загружаю комнату Quest…";
        try
        {
            var result = await utility.LoadSceneFromDevice(requestSceneCaptureIfNoDataFound: Application.isMobilePlatform);
            if (this == null) return;
            var sampleRooms = utility.SceneSettings.RoomPrefabs;
            if (IsMetaSimulator && result == MRUK.LoadDeviceResult.NoRoomsFound && sampleRooms is { Length: > 0 })
                await utility.LoadSceneFromPrefab(sampleRooms[0]);
            if (this == null) return;
            FindRoom();
            if (room == null)
                RoomStatus = Application.isMobilePlatform
                    ? "Комната не найдена. Заверши настройку пространства в Quest."
                    : "Комната не найдена. Для Link сохрани разметку в Quest и включи пространственные данные.";
        }
        catch (System.Exception exception)
        {
            if (this == null) return;
            Debug.LogWarning("Ghost Hunting: " + exception.Message, this);
            RoomStatus = "Не удалось загрузить комнату. Проверь настройку пространства и попробуй снова.";
        }
        finally
        {
            if (this != null) requesting = false;
        }
    }

    private void FindRoom()
    {
        if (room != null || MRUK.Instance == null) return;
        var candidate = MRUK.Instance.GetCurrentRoom();
        if (candidate == null || candidate.FloorAnchors.Count == 0) return;
        var outline = candidate.GetRoomOutline();
        if (outline.Count < 3) return;

        room = candidate;
        floorY = candidate.FloorAnchors[0].transform.position.y;
        foreach (var corner in outline) roomCenter += corner;
        roomCenter /= outline.Count;
        if (!room.IsPositionInRoom(roomCenter, false)) roomCenter = PlayerPosition;
        origin = room.IsPositionInRoom(PlayerPosition, false) ? PlayerPosition : roomCenter;
        var furnitureLabels = MRUKAnchor.SceneLabels.TABLE | MRUKAnchor.SceneLabels.COUCH | MRUKAnchor.SceneLabels.STORAGE;
        foreach (var anchor in room.Anchors)
            if ((anchor.Label & furnitureLabels) != 0 && anchor.VolumeBounds.HasValue) furniture.Add(anchor);

    }

    public Pose LocateGhost(GhostPrototypeActor actor)
    {
        var direction = Quaternion.Euler(0f, actor.index * 137.50776f, 0f) * Vector3.forward;
        if (actor.kind == Kind.Poltergeist) return LocatePoltergeist(direction, actor.index);

        var floorRay = new Ray(origin + Vector3.up * 0.85f, direction);
        var position = ClampToRoom(origin + direction * 0.8f);
        var facing = -direction;
        if (room.Raycast(floorRay, 20f, Walls, out var wallHit))
        {
            facing = Vector3.ProjectOnPlane(wallHit.normal, Vector3.up).normalized;
            if (facing.sqrMagnitude < 0.01f) facing = -direction;
            if (Vector3.Dot(facing, origin - wallHit.point) < 0f) facing = -facing;
            position = ClampToRoom(wallHit.point + facing * (actor.kind == Kind.Knocker ? 0.34f : 0.58f));
            var rotation = Quaternion.LookRotation(facing);
            if (actor.kind == Kind.Knocker)
                actor.SetQuestWall(new Vector3(wallHit.point.x, floorY + 1.22f, wallHit.point.z), rotation);
        }
        position.y = floorY + 1.20f;
        return new Pose(position, Quaternion.LookRotation(facing));
    }

    private Pose LocatePoltergeist(Vector3 direction, int index)
    {
        var player = PlayerPosition;
        var forward = Vector3.ProjectOnPlane(headset.transform.forward, Vector3.up).normalized;
        var position = roomCenter + Vector3.up * 0.65f;
        var best = float.NegativeInfinity;
        for (var i = 0; i < furniture.Count; i++)
        {
            var anchor = furniture[(index + i) % furniture.Count];
            var bounds = anchor.VolumeBounds.Value;
            var center = anchor.transform.TransformPoint(bounds.center);
            var rayHeight = bounds.extents.magnitude + 0.2f;
            if (!anchor.Raycast(new Ray(center + Vector3.up * rayHeight, Vector3.down), rayHeight * 2f, out var top))
                continue;
            if (top.point.y > floorY + 1.45f || !Contains(top.point)) continue;
            var score = PoltergeistSpawnScore(top.point, player, forward);
            if (score <= best) continue;
            best = score;
            position = top.point + Vector3.up * 0.30f;
        }

        if (float.IsNegativeInfinity(best))
        {
            var rayOrigin = (Contains(player) ? player : origin) + Vector3.up * 0.85f;
            for (var i = 0; i < 8; i++)
            {
                var heading = Quaternion.Euler(0f, i * 45f, 0f) * direction;
                if (!room.Raycast(new Ray(rayOrigin, heading), 20f, Walls, out var wallHit)) continue;
                var candidate = wallHit.point - heading * 0.24f;
                if (!Contains(candidate)) continue;
                var score = PoltergeistSpawnScore(candidate, player, forward);
                if (score <= best) continue;
                best = score;
                position = new Vector3(candidate.x, floorY + 0.65f, candidate.z);
            }
        }

        var facing = Vector3.ProjectOnPlane(player - position, Vector3.up);
        return new Pose(position, Quaternion.LookRotation(facing.sqrMagnitude > 0.01f ? facing : -direction));
    }

    private static float PoltergeistSpawnScore(Vector3 point, Vector3 player, Vector3 forward)
    {
        var offset = Vector3.ProjectOnPlane(point - player, Vector3.up);
        var distance = offset.magnitude;
        var directlyAhead = Mathf.InverseLerp(0.55f, 1f, Vector3.Dot(forward, offset.normalized));
        return Mathf.Min(distance, 3f) - Mathf.Max(0f, 1.65f - distance) * 3f - directlyAhead * 1.1f;
    }

    private Vector3 ClampToRoom(Vector3 point)
    {
        var floorPoint = new Vector3(point.x, floorY, point.z);
        return room.IsPositionInRoom(floorPoint, false) ? floorPoint : origin;
    }

    public bool TryPlaceOnSurface(Ray ray, float reach, out RaycastHit hit)
    {
        hit = default;
        return room != null && room.Raycast(ray, reach, out hit, out var anchor) &&
            PlaySurfaces.PassesFilter(anchor.Label) &&
            Vector3.Dot(hit.normal, Vector3.up) > 0.9f;
    }

    public float DistanceToSurface(Ray ray, float max)
    {
        return room != null && room.Raycast(ray, max, out var hit) ? hit.distance : max;
    }

    public void UpdatePointer(bool uvActive)
    {
        if (pointer == null) return;
        pointer.enabled = ControllerTracked && IsReady;
        if (!pointer.enabled) return;
        var ray = Aim;
        var reach = DistanceToSurface(ray, uvActive ? 7f : 3f);
        if (Physics.Raycast(ray, out var hit, reach)) reach = hit.distance;
        pointer.startColor = uvActive ? new Color(0.55f, 0.22f, 1f, 0.8f) : new Color(0.35f, 0.92f, 1f, 0.63f);
        pointer.endColor = pointer.startColor;
        pointer.SetPosition(0, ray.GetPoint(0.04f));
        pointer.SetPosition(1, ray.GetPoint(reach));
    }

    public void ConfigureActor(GhostPrototypeActor actor)
    {
        actor.UseQuestMaterials(shadowCloth, shadowSkin, anomalyMaterial);
    }

    public void UpdateMenuPointer(float distance)
    {
        if (pointer == null) return;
        pointer.enabled = ControllerTracked;
        if (!pointer.enabled) return;
        var ray = Aim;
        pointer.startColor = new Color(0.35f, 0.92f, 1f, 0.76f);
        pointer.endColor = pointer.startColor;
        pointer.SetPosition(0, ray.GetPoint(0.04f));
        pointer.SetPosition(1, ray.GetPoint(Mathf.Max(0.04f, distance - 0.008f)));
    }

    public void HidePointer()
    {
        if (pointer != null) pointer.enabled = false;
    }
}
