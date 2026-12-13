using UnityEngine;

public sealed class GhostPrototypeActor : MonoBehaviour
{
    public GhostHuntPrototype.GhostKind kind;
    public int index;

    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    private Renderer[] ghostRenderers;
    private Renderer anomaly;
    private Collider targetCollider;
    private Color bodyColor;
    private MaterialPropertyBlock glow;

    private void Awake()
    {
        bodyColor = kind == GhostHuntPrototype.GhostKind.Knocker
            ? new Color(0.25f, 0.85f, 1f, 0.72f)
            : kind == GhostHuntPrototype.GhostKind.Shadow
                ? new Color(0.62f, 0.38f, 0.95f, 0.72f)
                : new Color(1f, 0.42f, 0.18f, 0.72f);

        anomaly = transform.Find("Anomaly")?.GetComponent<Renderer>();
        targetCollider = GetComponent<Collider>();
        var cue = GetComponent<GhostBehaviorCue>();
        ghostRenderers = System.Array.FindAll(GetComponentsInChildren<Renderer>(true),
            renderer => cue == null || !cue.OwnsSilhouette(renderer));
        glow = new MaterialPropertyBlock();

        foreach (var renderer in ghostRenderers)
        {
            if (renderer == anomaly) continue;
            var material = renderer.material;
            var part = renderer.gameObject.name;
            var color = part.Contains("Eye") ? new Color(0.9f, 1f, 1f)
                : part.Contains("Mouth") ? new Color(0.025f, 0.015f, 0.04f)
                : part.Contains("Debris") ? bodyColor * 1.3f : bodyColor;
            material.color = color;
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * 0.3f);
            var isFace = part.Contains("Eye") || part.Contains("Mouth");
            if (isFace) continue;

            material.SetOverrideTag("RenderType", "Transparent");
            material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.SetFloat("_Surface", 1f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = 3000;
        }
    }

    public bool TryScan(Ray ray, float reach, out RaycastHit hit)
    {
        hit = default;
        return targetCollider != null && targetCollider.Raycast(ray, out hit, reach);
    }

    public void SetAppearance(bool revealed, bool weakened)
    {
        foreach (var renderer in ghostRenderers)
        {
            if (renderer == anomaly) continue;
            renderer.enabled = revealed;
            renderer.GetPropertyBlock(glow);
            glow.SetColor(EmissionColor, renderer.sharedMaterial.GetColor(EmissionColor) * (weakened ? 5f : 1f));
            renderer.SetPropertyBlock(glow);
        }

        if (anomaly == null) return;
        anomaly.enabled = !revealed && kind != GhostHuntPrototype.GhostKind.Shadow;
        var pulse = 0.35f + 0.25f * Mathf.Sin(Time.time * 2.5f + index);
        anomaly.GetPropertyBlock(glow);
        glow.SetColor("_BaseColor", bodyColor);
        glow.SetColor(EmissionColor, bodyColor * pulse);
        anomaly.SetPropertyBlock(glow);
    }
}
