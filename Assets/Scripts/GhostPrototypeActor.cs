using UnityEngine;

public sealed class GhostPrototypeActor : MonoBehaviour
{
    public GhostHuntPrototype.GhostKind kind;
    public int index;

    private void Awake()
    {
        var bodyColor = kind == GhostHuntPrototype.GhostKind.Knocker
            ? new Color(0.25f, 0.85f, 1f, 0.72f)
            : kind == GhostHuntPrototype.GhostKind.Shadow
                ? new Color(0.62f, 0.38f, 0.95f, 0.72f)
                : new Color(1f, 0.42f, 0.18f, 0.72f);

        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
        {
            var material = renderer.material;
            var part = renderer.gameObject.name;
            var color = part.Contains("Eye") ? new Color(0.9f, 1f, 1f)
                : part.Contains("Mouth") ? new Color(0.025f, 0.015f, 0.04f)
                : part.Contains("Debris") ? bodyColor * 1.3f : bodyColor;
            material.color = color;
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * 0.3f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", part.Contains("Eye") || part.Contains("Mouth") ? 1 : 0);
            material.SetFloat("_Mode", part.Contains("Eye") || part.Contains("Mouth") ? 0f : 3f);
            material.SetFloat("_Surface", part.Contains("Eye") || part.Contains("Mouth") ? 0f : 1f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.EnableKeyword("_ALPHABLEND_ON");
            material.renderQueue = part.Contains("Eye") || part.Contains("Mouth") ? 2000 : 3000;
        }
    }
}
