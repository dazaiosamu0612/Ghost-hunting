using UnityEngine;
using Kind = GhostHuntPrototype.GhostKind;

public sealed class GhostPrototypeActor : MonoBehaviour
{
    public Kind kind;
    public int index;

    [SerializeField] private GameObject wall;
    [SerializeField] private GameObject cracks;
    [SerializeField] private AudioSource effectAudio;
    [SerializeField] private AudioClip collapseSound;
    [SerializeField] private AudioClip captureCry;

    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    private GhostVisualRig rig;
    private Renderer anomaly;
    private Collider targetCollider;
    private GhostBehaviorCue cue;
    private MaterialPropertyBlock glow;
    private bool playedCollapse;
    private bool questLook;

    private void Awake()
    {
        rig = GetComponentInChildren<GhostVisualRig>(true);
        anomaly = transform.Find("Anomaly")?.GetComponent<Renderer>();
        targetCollider = GetComponent<Collider>();
        cue = GetComponent<GhostBehaviorCue>();
        glow = new MaterialPropertyBlock();
    }

    private void OnEnable()
    {
        playedCollapse = false;
        if (wall != null) wall.SetActive(true);
    }

    private void OnDisable()
    {
        if (wall != null) wall.SetActive(false);
    }

    public void UseQuestMaterials(Material cloth, Material skin, Material anomalyMaterial)
    {
        questLook = true;
        if (wall != null)
        {
            foreach (var renderer in wall.GetComponentsInChildren<Renderer>(true))
                if (cracks == null || !renderer.transform.IsChildOf(cracks.transform)) renderer.enabled = false;
        }
        var marker = transform.Find("Anomaly")?.GetComponent<Renderer>();
        if (marker != null && anomalyMaterial != null)
        {
            marker.sharedMaterial = anomalyMaterial;
            if (kind == Kind.Poltergeist)
            {
                marker.transform.localPosition = Vector3.down * 0.27f;
                marker.transform.localScale = new Vector3(0.20f, 0.02f, 0.20f);
            }
        }
        if (kind != Kind.Shadow || cloth == null || skin == null) return;
        var sheet = GetComponentInChildren<SkinnedMeshRenderer>(true);
        if (sheet != null) sheet.sharedMaterials = new[] { cloth, skin };
    }

    public void SetQuestWall(Vector3 position, Quaternion rotation)
    {
        if (wall != null) wall.transform.SetPositionAndRotation(position, rotation);
    }

    public bool TryScan(Ray ray, float reach, out RaycastHit hit)
    {
        hit = default;
        return targetCollider != null && targetCollider.Raycast(ray, out hit, reach);
    }

    public void PlayCapture()
    {
        if (captureCry != null && effectAudio != null)
            effectAudio.PlayOneShot(captureCry);
    }

    public void Present(bool revealed, float distance, float phase, float weakenedFor = -1f, float capture = -1f)
    {
        var strike = weakenedFor < 0f && capture < 0f && cue != null ? cue.KnockImpact : 0f;
        var visible = revealed || (cue != null && cue.ShadowFlickering);
        if (rig != null) rig.Show(kind, visible, distance, phase, strike, weakenedFor, capture);

        if (cracks != null) cracks.SetActive(strike > 0f);
        if (kind == Kind.Knocker && weakenedFor >= 0.58f && !playedCollapse)
        {
            playedCollapse = true;
            if (collapseSound != null && effectAudio != null)
                effectAudio.PlayOneShot(collapseSound);
        }

        if (anomaly == null) return;
        anomaly.enabled = !visible && kind == Kind.Poltergeist && capture < 0f;
        if (!anomaly.enabled) return;

        var color = new Color(0.12f, 0.74f, 1f);
        var pulse = 0.35f + 0.25f * Mathf.Sin(Time.time * 2.5f + index);
        if (questLook) color.a = 0.52f;
        glow.SetColor(BaseColor, color);
        glow.SetColor(EmissionColor, color * pulse);
        anomaly.SetPropertyBlock(glow);
    }
}
