using UnityEngine;

public sealed class GhostToolDisplay : MonoBehaviour
{
    public enum ToolType { Emf, Uv, Flash, Trap }

    public ToolType kind;
    public float phaseOffset;
    private Transform homeParent;
    private Vector3 homePosition;
    private Quaternion homeRotation;
    private Vector3 baseScale;
    private Collider[] colliders;
    private bool homePoseCaptured;
    private bool isHeld;
    private bool isDropped;
    private Vector3 droppedPosition;

    private AudioSource trapSound;
    private Transform trapBeam;
    private Transform trapDome;
    private Renderer[] trapIndicators;
    private Vector3 beamScale;
    private Vector3 domeScale;
    private float trapEffectStarted;
    private bool trapPlaced;
    private bool trapCaptured;

    public bool IsTrapArmed => trapPlaced && !trapCaptured && Time.time - trapEffectStarted >= 0.45f;
    public Vector3 TrapFieldCenter => transform.TransformPoint(new Vector3(0f, 0.07f, 0f));

    private void Awake()
    {
        CacheHomePose();
        if (kind == ToolType.Flash || kind == ToolType.Trap)
            ApplyPlaceholderMaterials();
        if (kind != ToolType.Trap) return;

        trapSound = GetComponent<AudioSource>();
        trapBeam = transform.Find("Capture Beam");
        trapDome = transform.Find("Capture Dome");
        if (trapBeam != null) beamScale = trapBeam.localScale;
        if (trapDome != null) domeScale = trapDome.localScale;
        var indicators = new System.Collections.Generic.List<Renderer>();
        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
            if (renderer.name.StartsWith("Trap Indicator", System.StringComparison.Ordinal))
                indicators.Add(renderer);
        trapIndicators = indicators.ToArray();
    }

    private void CacheHomePose()
    {
        if (homePoseCaptured) return;

        homeParent = transform.parent;
        homePosition = transform.localPosition;
        homeRotation = transform.localRotation;
        baseScale = transform.localScale;
        colliders = GetComponentsInChildren<Collider>(true);
        homePoseCaptured = true;
    }

    private void ApplyPlaceholderMaterials()
    {
        var glow = kind == ToolType.Emf ? new Color(0.18f, 1f, 0.48f)
            : kind == ToolType.Uv ? new Color(0.58f, 0.3f, 1f)
            : kind == ToolType.Flash ? new Color(1f, 0.62f, 0.16f)
            : new Color(0.18f, 0.82f, 1f);
        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
        {
            var part = renderer.gameObject.name;
            if (part.StartsWith("Capture ", System.StringComparison.Ordinal)) continue;
            var color = part.Contains("Body") || part.Contains("Handle") || part.Contains("Base")
                ? new Color(0.08f, 0.10f, 0.14f) : glow;
            var material = renderer.material;
            material.color = color;
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * 0.35f);
            if (kind == ToolType.Trap && (part.Contains("Body") || part.Contains("Base")))
                material.SetFloat("_Smoothness", 0.22f);
        }
    }

    private void Update()
    {
        if (trapPlaced)
        {
            UpdateTrapEffect();
            return;
        }

        if (isHeld) return;

        var restPosition = isDropped ? droppedPosition : homePosition;
        var restRotation = isDropped ? Quaternion.identity : homeRotation;
        var hover = Mathf.Sin(Time.time * 1.6f + phaseOffset) * 0.035f;
        var yaw = Mathf.Sin(Time.time * 0.8f + phaseOffset) * 7f;
        transform.SetLocalPositionAndRotation(
            restPosition + Vector3.up * hover,
            restRotation * Quaternion.Euler(0f, yaw, 0f));
    }

    public void PickUp(Transform handAnchor)
    {
        CacheHomePose();
        ClearTrapEffect();
        isHeld = true;
        isDropped = false;
        transform.SetParent(handAnchor, false);
        transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        transform.localScale = baseScale;
        SetCollidersEnabled(false);
    }

    public void ReturnToRow()
    {
        CacheHomePose();
        ClearTrapEffect();
        isHeld = false;
        isDropped = false;
        transform.SetParent(homeParent, false);
        transform.SetLocalPositionAndRotation(homePosition, homeRotation);
        transform.localScale = baseScale;
        SetCollidersEnabled(true);
    }

    public void DropAt(Vector3 position)
    {
        isHeld = false;
        isDropped = true;
        droppedPosition = position;
        transform.SetParent(null, false);
        transform.SetPositionAndRotation(droppedPosition, Quaternion.identity);
        SetCollidersEnabled(true);
    }

    public void PlaceTrap(Vector3 point)
    {
        DropAt(point);
        trapPlaced = true;
        trapCaptured = false;
        trapEffectStarted = Time.time;
        UpdateTrapEffect();
    }

    public void CaptureGhost()
    {
        trapCaptured = true;
        trapEffectStarted = Time.time;
        SetIndicatorColor(new Color(1f, 0.08f, 0.04f));
        if (trapSound != null) trapSound.Play();
    }

    private void UpdateTrapEffect()
    {
        var elapsed = Time.time - trapEffectStarted;
        var beam = trapCaptured ? 1f - Mathf.Clamp01(elapsed / 0.3f) : 1f;
        var dome = trapCaptured
            ? 1f - Mathf.Clamp01(elapsed / 0.3f)
            : Mathf.Clamp01((elapsed - 0.12f) / 0.33f);
        ScaleEffect(trapBeam, beamScale, beam);
        ScaleEffect(trapDome, domeScale, dome);
    }

    private static void ScaleEffect(Transform effect, Vector3 originalScale, float amount)
    {
        if (effect == null) return;
        effect.gameObject.SetActive(amount > 0f);
        effect.localScale = originalScale * amount;
    }

    private void ClearTrapEffect()
    {
        if (!trapPlaced) return;
        trapPlaced = false;
        trapCaptured = false;
        ScaleEffect(trapBeam, beamScale, 0f);
        ScaleEffect(trapDome, domeScale, 0f);
        SetIndicatorColor(new Color(0.18f, 0.82f, 1f));
    }

    private void SetIndicatorColor(Color color)
    {
        foreach (var indicator in trapIndicators)
        {
            indicator.material.color = color;
            indicator.material.SetColor("_EmissionColor", color * 0.8f);
        }
    }

    private void SetCollidersEnabled(bool value)
    {
        foreach (var toolCollider in colliders)
            toolCollider.enabled = value;
    }
}
