using UnityEngine;
using Kind = GhostHuntPrototype.GhostKind;

public sealed class GhostVisualRig : MonoBehaviour
{
    [SerializeField] private Transform model;
    [SerializeField] private Transform shadowLeftLeg;
    [SerializeField] private Transform shadowRightLeg;
    [SerializeField] private Transform leftArm;
    [SerializeField] private Transform rightArm;
    [SerializeField] private GameObject eyes;
    [SerializeField] private GameObject face;
    [SerializeField] private Transform[] tails;
    [SerializeField] private Transform[] sparks;
    [SerializeField] private Transform ring;

    private static readonly int Strength = Shader.PropertyToID("_Strength");
    private Renderer[] surfaces;
    private MaterialPropertyBlock properties;

    private void Awake()
    {
        surfaces = model.GetComponentsInChildren<Renderer>(true);
        properties = new MaterialPropertyBlock();
    }

    public void Show(Kind kind, bool visible, float distance, float phase, float strike,
        float weakenedFor, float captureProgress)
    {
        var weakened = weakenedFor >= 0f;
        var capturing = captureProgress >= 0f;
        Toggle(model.gameObject, visible || capturing);
        if (ring != null) Toggle(ring.gameObject, capturing && kind == Kind.Poltergeist);
        if (!visible && !capturing) return;

        var strength = weakened ? Mathf.Clamp01(weakenedFor / 0.58f) : 0f;
        var size = kind == Kind.Poltergeist ? 0.55f : 1f;
        model.localScale = Vector3.one * size *
            (capturing ? Mathf.Lerp(1f, 0.07f, captureProgress * captureProgress) : 1f);
        if (kind == Kind.Knocker)
        {
            var stepped = Mathf.Floor(phase * 5f) / 5f;
            leftArm.localRotation = Quaternion.Euler(Mathf.Sin(stepped) * 7f * (1f - strength), 0f, -12f * strike);
            rightArm.localRotation = Quaternion.Euler(74f * strike, 0f, Mathf.Cos(stepped) * 11f * (1f - strength));
            model.localRotation = Quaternion.Euler(strength * 67f, 0f, 0f);
        }
        else if (kind == Kind.Shadow)
        {
            var amplitude = Mathf.Lerp(8f, 13f, 1f - Mathf.InverseLerp(2f, 5f, distance)) * (1f - strength);
            if (shadowLeftLeg != null && shadowRightLeg != null)
            {
                shadowLeftLeg.localRotation = Quaternion.Euler(Mathf.Sin(phase * 2.45f) * amplitude, 0f, Mathf.Sin(phase * 1.8f) * 3f);
                shadowRightLeg.localRotation = Quaternion.Euler(Mathf.Sin(phase * 2.45f + 1.9f) * amplitude, 0f, Mathf.Cos(phase * 1.8f) * 3f);
            }
            Toggle(eyes, !weakened);
            Toggle(face, weakened && strength > 0.62f);
        }
        else
        {
            var electric = capturing ? 2f : 1f;
            var tick = Mathf.Floor(phase * 14f) / 14f;
            leftArm.localRotation = Quaternion.Euler(Mathf.Sin(tick * 9f) * 31f * electric, 0f, 20f * Mathf.Sin(tick * 7f));
            rightArm.localRotation = Quaternion.Euler(Mathf.Cos(tick * 8f) * 27f * electric, 0f, -16f * Mathf.Sin(tick * 10f));
            for (var i = 0; i < tails.Length; i++)
                tails[i].localRotation = Quaternion.Euler(Mathf.Sin(phase * 8f + i) * 34f, 0f, Mathf.Cos(phase * 6f + i) * 21f);
            for (var i = 0; i < sparks.Length; i++)
            {
                var angle = phase * (6f + i * 0.3f) + i * 2.4f;
                var radius = 0.44f + 0.08f * Mathf.Sin(angle * 2f);
                sparks[i].localPosition = new Vector3(radius * Mathf.Cos(angle),
                    Mathf.Sin(angle * 0.7f + i) * 0.61f, radius * Mathf.Sin(angle));
            }
            if (capturing) ring.localScale = Vector3.one * Mathf.Lerp(0.3f, 2.4f, captureProgress);
            strength = capturing ? 1f : 0f;
        }

        properties.SetFloat(Strength, strength);
        foreach (var renderer in surfaces)
            renderer.SetPropertyBlock(properties);
    }

    private static void Toggle(GameObject target, bool value)
    {
        if (target != null && target.activeSelf != value) target.SetActive(value);
    }
}
