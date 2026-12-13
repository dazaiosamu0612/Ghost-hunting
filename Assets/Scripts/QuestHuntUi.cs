using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DefaultExecutionOrder(-40)]
public sealed class QuestHuntUi : MonoBehaviour
{
    private enum Page { Main, Rules, Settings, Room, Hunt, Results }
    private const string VolumeKey = "GhostHunt.MasterVolume";

    [SerializeField] private QuestHuntRoom room;
    [SerializeField] private GhostHuntPrototype hunt;
    [SerializeField] private RectTransform menuCanvas;
    [SerializeField] private GameObject main;
    [SerializeField] private GameObject rules;
    [SerializeField] private GameObject settings;
    [SerializeField] private GameObject roomSetup;
    [SerializeField] private GameObject results;
    [SerializeField] private GameObject hud;
    [SerializeField] private Button play;
    [SerializeField] private Button openSettings;
    [SerializeField] private Button quit;
    [SerializeField] private Button acceptRules;
    [SerializeField] private Button backFromRules;
    [SerializeField] private Button backFromSettings;
    [SerializeField] private Button scanRoom;
    [SerializeField] private Button backFromRoom;
    [SerializeField] private Button replay;
    [SerializeField] private Button mainMenu;
    [SerializeField] private RectTransform volumeTrack;
    [SerializeField] private Image volumeFill;
    [SerializeField] private RectTransform volumeKnob;
    [SerializeField] private Text volumeValue;
    [SerializeField] private Text roomMessage;
    [SerializeField] private Text hudWave;
    [SerializeField] private Text hudFound;
    [SerializeField] private Text hudCaptured;
    [SerializeField] private Text hudTime;
    [SerializeField] private Text hudReading;
    [SerializeField] private Text depthMessage;
    [SerializeField] private Image uvProgress;
    [SerializeField] private Text finalWaves;
    [SerializeField] private Text finalTime;

    private Button[] buttons;
    private Button hovered;
    private Page page;
    private bool rulesSeen;
    private bool adjusting;
    private bool waitingForHeadPose;
    private bool placedWithRoom;
    private float finishMainPlacementAt;
    private float volume;

    public bool IsHunting => page == Page.Hunt;

    private void Start()
    {
        buttons = new[] { play, openSettings, quit, acceptRules, backFromRules, backFromSettings,
            scanRoom, backFromRoom, replay, mainMenu };
        play.onClick.AddListener(() => { if (rulesSeen) Begin(); else Show(Page.Rules); });
        openSettings.onClick.AddListener(() => Show(Page.Settings));
        quit.onClick.AddListener(Application.Quit);
        acceptRules.onClick.AddListener(() => { rulesSeen = true; Begin(); });
        backFromRules.onClick.AddListener(() => Show(Page.Main));
        backFromSettings.onClick.AddListener(() => Show(Page.Main));
        scanRoom.onClick.AddListener(room.RequestRoom);
        backFromRoom.onClick.AddListener(() => Show(Page.Main));
        replay.onClick.AddListener(Begin);
        mainMenu.onClick.AddListener(() => Show(Page.Main));
        SetVolume(PlayerPrefs.GetFloat(VolumeKey, 1f));
        Show(Page.Main);
    }

    private void Update()
    {
        if (page == Page.Room)
        {
            SetText(roomMessage, room.RoomStatus);
            if (room.IsReady)
            {
                Begin();
                return;
            }
        }

        if (IsHunting) return;
        var tracked = room.ControllerTracked;
        var ray = room.Aim;
        var pressed = room.TriggerPressed;
        var held = room.TriggerHeld;
#if UNITY_EDITOR
        if (!tracked && Mouse.current != null)
        {
            ray = room.Headset.ScreenPointToRay(Mouse.current.position.ReadValue());
            pressed = Mouse.current.leftButton.wasPressedThisFrame;
            held = Mouse.current.leftButton.isPressed;
        }
#endif
        if (Intersect(ray, menuCanvas, out var menuPoint, out var distance) && menuCanvas.rect.Contains(menuPoint))
            room.UpdateMenuPointer(distance);
        else
            room.UpdateMenuPointer(2f);
        if (!tracked && !Application.isEditor)
        {
            Highlight(null);
            return;
        }
        if (page == Page.Settings && Intersect(ray, volumeTrack, out var track, out _))
        {
            adjusting = (adjusting && held) || (pressed && volumeTrack.rect.Contains(track));
            if (adjusting)
            {
                SetVolume(Mathf.InverseLerp(volumeTrack.rect.xMin, volumeTrack.rect.xMax, track.x));
                Highlight(null);
                return;
            }
        }
        else
        {
            adjusting = false;
        }

        Button button = null;
        foreach (var candidate in buttons)
        {
            if (!candidate.isActiveAndEnabled || !candidate.interactable) continue;
            var rect = (RectTransform)candidate.transform;
            if (Intersect(ray, rect, out var local, out _) && rect.rect.Contains(local))
            {
                button = candidate;
                break;
            }
        }
        Highlight(button);
        if (pressed && hovered != null) hovered.onClick.Invoke();
    }

    private void LateUpdate()
    {
        if (page == Page.Main && room.IsReady && !placedWithRoom)
        {
            placedWithRoom = true;
            finishMainPlacementAt = -1f;
            waitingForHeadPose = true;
        }
        if (!waitingForHeadPose || !room.HeadTracked) return;
        PlaceMenu();
        if (page == Page.Main && finishMainPlacementAt < 0f)
            finishMainPlacementAt = Time.unscaledTime + 0.8f;
        waitingForHeadPose = page == Page.Main && Time.unscaledTime < finishMainPlacementAt;
    }

    private void Begin()
    {
        if (!room.IsReady)
        {
            Show(Page.Room);
            return;
        }
        Show(Page.Hunt);
        hunt.StartQuestHunt();
    }

    private void Show(Page next)
    {
        if (page == Page.Settings) PlayerPrefs.Save();
        page = next;
        waitingForHeadPose = false;
        placedWithRoom = room.IsReady;
        finishMainPlacementAt = -1f;
        adjusting = false;
        Highlight(null);
        main.SetActive(next == Page.Main);
        rules.SetActive(next == Page.Rules);
        settings.SetActive(next == Page.Settings);
        roomSetup.SetActive(next == Page.Room);
        results.SetActive(next == Page.Results);
        hud.SetActive(next == Page.Hunt);
        menuCanvas.gameObject.SetActive(next != Page.Hunt);
        if (next != Page.Hunt)
        {
            room.SetToolsVisible(false);
            PlaceMenu();
            waitingForHeadPose = next == Page.Main || !room.HeadTracked;
        }
    }

    private void PlaceMenu()
    {
        var head = room.Headset.transform;
        var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.ProjectOnPlane(head.up, Vector3.up);
        var heightOffset = page == Page.Main ? 0.23f : -0.045f;
        menuCanvas.SetPositionAndRotation(head.position + forward.normalized * 1.24f + Vector3.up * heightOffset,
            Quaternion.LookRotation(forward, Vector3.up));
    }

    public void ShowResults(int waves, float seconds)
    {
        SetText(finalWaves, waves + " / 5");
        SetText(finalTime, FormatTime(seconds));
        Show(Page.Results);
    }

    public void UpdateHud(int wave, int found, int captured, int target, float seconds,
        string reading, float scan, bool depthAvailable)
    {
        SetText(hudWave, wave + " / 5");
        SetText(hudFound, found + " / " + target);
        SetText(hudCaptured, captured + " / " + target);
        SetText(hudTime, FormatTime(seconds));
        SetText(hudReading, reading);
        hudReading.enabled = !string.IsNullOrEmpty(reading);
        depthMessage.enabled = !depthAvailable;
        uvProgress.enabled = scan > 0f;
        uvProgress.fillAmount = Mathf.Clamp01(scan);
    }

    private void SetVolume(float value)
    {
        volume = Mathf.Round(Mathf.Clamp01(value) * 100f) / 100f;
        AudioListener.volume = volume;
        PlayerPrefs.SetFloat(VolumeKey, volume);
        volumeFill.fillAmount = volume;
        volumeKnob.anchoredPosition = new Vector2(Mathf.Lerp(volumeTrack.rect.xMin, volumeTrack.rect.xMax, volume), 0f);
        SetText(volumeValue, Mathf.RoundToInt(volume * 100f) + "%");
    }

    private void Highlight(Button button)
    {
        if (hovered == button) return;
        if (hovered != null) Tint(hovered, false);
        hovered = button;
        if (hovered != null) Tint(hovered, true);
    }

    private static void Tint(Button button, bool selected)
    {
        var tint = selected ? button.colors.highlightedColor : button.colors.normalColor;
        if (button.targetGraphic != null) button.targetGraphic.color = tint;
    }

    private static bool Intersect(Ray ray, RectTransform rect, out Vector2 local, out float distance)
    {
        local = default;
        if (!new Plane(rect.forward, rect.position).Raycast(ray, out distance) || distance > 4f) return false;
        local = rect.InverseTransformPoint(ray.GetPoint(distance));
        return true;
    }

    private static void SetText(Text label, string value)
    {
        if (label.text != value) label.text = value;
    }

    private static string FormatTime(float seconds)
    {
        var elapsed = Mathf.FloorToInt(seconds);
        return (elapsed / 60).ToString("00") + ":" + (elapsed % 60).ToString("00");
    }
}
