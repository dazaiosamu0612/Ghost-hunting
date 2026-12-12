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
