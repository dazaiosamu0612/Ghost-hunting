using UnityEngine;

public sealed class GhostToolDisplay : MonoBehaviour
{
    public enum ToolType { Emf = 0, Uv = 1, Trap = 3 }

    public ToolType kind;
    public float phaseOffset;
    private Transform homeParent;
    private Vector3 homePosition;
    private Quaternion homeRotation;
    private Vector3 emfVisualCenter;
    private Vector3 baseScale;
    private Collider[] colliders;
    private bool homePoseCaptured;
    private bool isHeld;
    private bool isDropped;
    private Vector3 droppedPosition;
    private bool holstered;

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
        if (kind != ToolType.Trap) return;
        ApplyTrapMaterials();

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
        if (kind == ToolType.Emf)
        {
            foreach (var renderer in GetComponentsInChildren<MeshRenderer>())
            {
                if (!renderer.enabled) continue;
                emfVisualCenter = transform.InverseTransformPoint(renderer.bounds.center);
                break;
            }
        }
        homePoseCaptured = true;
    }

    private void ApplyTrapMaterials()
    {
        var glow = new Color(0.18f, 0.82f, 1f);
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
            if (part.Contains("Body") || part.Contains("Base"))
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

        if (isHeld || (holstered && !isDropped)) return;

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
        transform.localScale = baseScale;

        // The imported EMF pivot is offset from the visible case.
        var gripRotation = kind == ToolType.Emf ? Quaternion.Euler(12f, 0f, 0f) * homeRotation : Quaternion.identity;
        var gripPosition = -(gripRotation * Vector3.Scale(emfVisualCenter, baseScale));
        transform.SetLocalPositionAndRotation(gripPosition, gripRotation);
        SetCollidersEnabled(false);
    }

    public void UseBeltSlot() => holstered = true;

    private bool IsOnBelt => holstered && !isHeld && !isDropped && isActiveAndEnabled;

    public float BeltAimDistance(Ray ray, float reach)
    {
        if (!IsOnBelt) return float.PositiveInfinity;
        var distance = float.PositiveInfinity;
        foreach (var toolCollider in colliders)
            if (toolCollider.enabled && toolCollider.gameObject.activeInHierarchy &&
                toolCollider.Raycast(ray, out var hit, reach))
                distance = Mathf.Min(distance, hit.distance);
        return distance;
    }

    public float BeltDistanceSquared(Vector3 handPosition)
    {
        if (!IsOnBelt) return float.PositiveInfinity;
        var distance = float.PositiveInfinity;
        foreach (var toolCollider in colliders)
            if (toolCollider.enabled && toolCollider.gameObject.activeInHierarchy)
                distance = Mathf.Min(distance, (toolCollider.ClosestPoint(handPosition) - handPosition).sqrMagnitude);
        return distance;
    }

    public bool CanPickUpPlacedTrap(Ray ray, float reach)
    {
        if (!trapPlaced || !isActiveAndEnabled) return false;
        const float aimTolerance = 0.08f;
        foreach (var toolCollider in colliders)
        {
            if (!toolCollider.enabled || !toolCollider.gameObject.activeInHierarchy) continue;
            if (toolCollider.Raycast(ray, out _, reach)) return true;
            if ((toolCollider.ClosestPoint(ray.origin) - ray.origin).sqrMagnitude < 0.04f * 0.04f)
                return true;

            var alongRay = Vector3.Dot(toolCollider.bounds.center - ray.origin, ray.direction);
            if (alongRay < -aimTolerance || alongRay > reach) continue;

            var point = ray.GetPoint(Mathf.Max(0f, alongRay));
            if ((toolCollider.ClosestPoint(point) - point).sqrMagnitude <= aimTolerance * aimTolerance)
                return true;
        }
        return false;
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
