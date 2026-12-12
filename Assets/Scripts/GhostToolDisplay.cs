using UnityEngine;

public sealed class GhostToolDisplay : MonoBehaviour
{
    public enum ToolType { Emf, Uv, Flash, Trap }

    public ToolType kind;
    public float phaseOffset;
    private Vector3 homePosition;
    private Vector3 baseScale;
    private bool selected;

    private void Awake()
    {
        homePosition = transform.localPosition;
        baseScale = transform.localScale;
        ApplyPlaceholderMaterials();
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
        transform.localPosition = homePosition + Vector3.up * (Mathf.Sin(Time.time * 1.6f + phaseOffset) * 0.035f);
        transform.localRotation = Quaternion.Euler(0f, Mathf.Sin(Time.time * 0.8f + phaseOffset) * 7f, 0f);
        var targetScale = baseScale * (selected ? 1.12f : 1f);
        transform.localScale = Vector3.Lerp(transform.localScale, targetScale, Time.deltaTime * 8f);
    }

    public void SetSelected(bool value)
    {
        selected = value;
    }
}
