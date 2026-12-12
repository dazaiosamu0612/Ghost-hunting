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

    private void Awake()
    {
        CacheHomePose();
        ApplyPlaceholderMaterials();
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
            var color = part.Contains("Body") || part.Contains("Handle") || part.Contains("Base")
                ? new Color(0.08f, 0.10f, 0.14f) : glow;
            var material = renderer.material;
            material.color = color;
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * 0.35f);
        }
    }

    private void Update()
    {
        if (isHeld || isDropped) return;

        transform.localPosition = homePosition + Vector3.up * (Mathf.Sin(Time.time * 1.6f + phaseOffset) * 0.035f);
        transform.localRotation = homeRotation * Quaternion.Euler(0f, Mathf.Sin(Time.time * 0.8f + phaseOffset) * 7f, 0f);
    }

    public void PickUp(Transform handAnchor)
    {
        CacheHomePose();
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
        isHeld = false;
        isDropped = false;
        transform.SetParent(homeParent, false);
        transform.SetLocalPositionAndRotation(homePosition, homeRotation);
        transform.localScale = baseScale;
        SetCollidersEnabled(true);
    }

    public void DropAt(Vector3 groundPosition)
    {
        isHeld = false;
        isDropped = true;
        transform.SetParent(null, false);
        transform.SetPositionAndRotation(groundPosition, Quaternion.identity);

        // Align the bottom of the model with the surface.
        var bottom = groundPosition.y;
        foreach (var renderer in GetComponentsInChildren<Renderer>())
            bottom = Mathf.Min(bottom, renderer.bounds.min.y);
        transform.position += Vector3.up * (groundPosition.y - bottom + 0.01f);
        SetCollidersEnabled(true);
    }

    private void SetCollidersEnabled(bool value)
    {
        foreach (var toolCollider in colliders)
            toolCollider.enabled = value;
    }
}
