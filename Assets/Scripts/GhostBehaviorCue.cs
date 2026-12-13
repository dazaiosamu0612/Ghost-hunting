using UnityEngine;

public sealed class GhostBehaviorCue : MonoBehaviour
{
    [SerializeField] private AudioSource knocks;
    [SerializeField] private GameObject shadowSilhouette;
    [SerializeField] private Transform throwOrigin;
    [SerializeField] private Transform[] props;
    [SerializeField] private Transform[] fragments;
    [SerializeField] private AudioSource impact;

    private const float FlightTime = 0.62f;
    private const float BreakTime = 0.33f;
    private float nextKnock;
    private float nextFlicker;
    private float flickerUntil;
    private float nextThrow;
    private float throwStarted;
    private int throwCount;
    private Transform flyingProp;
    private Vector3 release;
    private Vector3 landing;
    private Quaternion releaseRotation;

    public bool OwnsSilhouette(Renderer renderer)
    {
        return shadowSilhouette != null && renderer.transform.IsChildOf(shadowSilhouette.transform);
    }

    private void OnEnable()
    {
        nextKnock = Time.time + 0.7f;
        nextFlicker = Time.time + 0.35f;
        flickerUntil = 0f;
        nextThrow = Time.time + 1.15f;
        throwCount = 0;
    }

    private void OnDisable()
    {
        if (shadowSilhouette != null) shadowSilhouette.SetActive(false);
        if (knocks != null) knocks.Stop();
        if (throwOrigin == null) return;

        if (flyingProp != null) flyingProp.gameObject.SetActive(false);
        foreach (var fragment in fragments) fragment.gameObject.SetActive(false);
        if (impact != null) impact.Stop();
        flyingProp = null;
    }

    public void Tick(bool revealed, bool weakened)
    {
        if (knocks != null)
        {
            if (weakened)
            {
                if (knocks.isPlaying) knocks.Stop();
            }
            else if (Time.time >= nextKnock)
            {
                knocks.Play();
                nextKnock = Time.time + Random.Range(3.2f, 4.7f);
            }
        }

        if (shadowSilhouette != null)
            UpdateSilhouette(revealed);

        if (throwOrigin != null)
            UpdateThrownObjects(!revealed);
    }

    private void UpdateSilhouette(bool revealed)
    {
        if (revealed)
        {
            flickerUntil = 0f;
            shadowSilhouette.SetActive(false);
            return;
        }

        if (Time.time >= nextFlicker)
        {
            flickerUntil = Time.time + 0.23f;
            nextFlicker = Time.time + Random.Range(1.3f, 2.6f);
        }

        var flickering = Time.time < flickerUntil &&
            (flickerUntil - Time.time > 0.13f || flickerUntil - Time.time < 0.08f);
        if (shadowSilhouette.activeSelf != flickering)
            shadowSilhouette.SetActive(flickering);
    }

    private void UpdateThrownObjects(bool allowNewThrow)
    {
        if (flyingProp == null)
        {
            if (!allowNewThrow || Time.time < nextThrow || props.Length == 0) return;
            flyingProp = props[throwCount % props.Length];
            var direction = Quaternion.Euler(0f, (throwCount % 8) * 125f, 0f) * throwOrigin.forward;
            release = transform.position - Vector3.up * 0.22f + direction * 0.15f;
            releaseRotation = Quaternion.LookRotation(direction);
            landing = new Vector3(release.x, throwOrigin.position.y + 0.07f, release.z) + direction * 1.25f;
            throwStarted = Time.time;
            flyingProp.SetPositionAndRotation(release, releaseRotation);
            flyingProp.gameObject.SetActive(true);
        }

        var elapsed = Time.time - throwStarted;
        if (elapsed < FlightTime)
        {
            var progress = elapsed / FlightTime;
            flyingProp.SetPositionAndRotation(
                Vector3.Lerp(release, landing, progress) + Vector3.up * (Mathf.Sin(progress * Mathf.PI) * 0.54f),
                Quaternion.Euler(progress * 260f, progress * 130f, 0f) * releaseRotation);
            return;
        }

        if (flyingProp.gameObject.activeSelf)
        {
            flyingProp.gameObject.SetActive(false);
            if (impact != null)
            {
                impact.transform.position = landing;
                impact.Play();
            }
        }

        var breakProgress = Mathf.Clamp01((elapsed - FlightTime) / BreakTime);
        for (var i = 0; i < fragments.Length; i++)
        {
            var direction = Quaternion.Euler(0f, 360f * i / fragments.Length, 0f) * Vector3.forward;
            fragments[i].position = landing + direction * (breakProgress * 0.26f) +
                Vector3.up * (Mathf.Sin(breakProgress * Mathf.PI) * 0.12f);
            fragments[i].gameObject.SetActive(breakProgress < 1f);
        }

        if (breakProgress < 1f) return;
        throwCount++;
        flyingProp = null;
        nextThrow = Time.time + 2.8f;
    }
}
