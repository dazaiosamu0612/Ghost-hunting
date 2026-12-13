using UnityEngine;

public sealed class GhostBehaviorCue : MonoBehaviour
{
    [SerializeField] private AudioSource knocks;
    [SerializeField] private AudioSource ambientSound;
    private float? questFloor;
    [SerializeField] private Transform throwOrigin;
    [SerializeField] private Transform[] props;
    [SerializeField] private Transform[] fragments;
    [SerializeField] private AudioSource impact;

    private const float FlightTime = 0.62f;
    private const float BreakTime = 0.33f;
    private float nextAmbient;
    private float nextKnock;
    private float knockStarted = float.NegativeInfinity;
    private float nextFlicker;
    private float flickerUntil;
    private float nextThrow;
    private float throwStarted;
    private int throwCount;
    private Transform flyingProp;
    private Vector3 release;
    private Vector3 landing;
    private Quaternion releaseRotation;

    public bool ShadowFlickering { get; private set; }

    public float KnockImpact
    {
        get
        {
            var elapsed = Time.time - knockStarted;
            return Mathf.Max(Strike(elapsed - 0.018f), Mathf.Max(Strike(elapsed - 0.224f), Strike(elapsed - 0.476f)));
        }
    }

    private static float Strike(float elapsed)
    {
        return elapsed >= 0f && elapsed < 0.15f ? 1f - elapsed / 0.15f : 0f;
    }

    public void SetQuestFloor(float height) => questFloor = height;

    private void OnEnable()
    {
        if (ambientSound != null) ambientSound.loop = false;
        nextAmbient = Time.time + Random.Range(4f, 9f);
        nextKnock = Time.time + Random.Range(3f, 7f);
        knockStarted = float.NegativeInfinity;
        ShadowFlickering = false;
        nextFlicker = Time.time + 0.35f;
        flickerUntil = 0f;
        nextThrow = Time.time + Random.Range(5f, 9f);
        throwCount = 0;
    }

    private void OnDisable()
    {
        ShadowFlickering = false;
        if (knocks != null) knocks.Stop();
        if (ambientSound != null) ambientSound.Stop();
        if (throwOrigin == null) return;

        if (flyingProp != null) flyingProp.gameObject.SetActive(false);
        foreach (var fragment in fragments) fragment.gameObject.SetActive(false);
        if (impact != null) impact.Stop();
        flyingProp = null;
    }

    public void Tick(GhostHuntPrototype.GhostKind kind, bool revealed, bool weakened, Vector3 playerPosition,
        ref float nextGhostSound, ref float nextPropThrow)
    {
        var now = Time.time;
        if (weakened)
        {
            if (ambientSound != null && ambientSound.isPlaying) ambientSound.Stop();
            if (knocks != null && knocks.isPlaying) knocks.Stop();
        }
        else if (now >= nextGhostSound)
        {
            if (knocks != null && now >= nextKnock)
            {
                knocks.Play();
                knockStarted = now;
                nextKnock = now + Random.Range(9f, 14f);
                nextGhostSound = now + ClipDuration(knocks) + 3.5f;
            }
            else if (ambientSound != null && now >= nextAmbient)
            {
                ambientSound.Play();
                var duration = ClipDuration(ambientSound);
                nextAmbient = now + duration + Random.Range(9f, 15f);
                nextGhostSound = now + duration + 3.5f;
            }
        }

        if (kind == GhostHuntPrototype.GhostKind.Shadow)
            UpdateSilhouette(revealed);

        if (throwOrigin != null)
            UpdateThrownObjects(!revealed, playerPosition, ref nextPropThrow);
    }

    private static float ClipDuration(AudioSource source) =>
        source.clip != null ? source.clip.length / Mathf.Max(Mathf.Abs(source.pitch), 0.1f) : 0f;

    private void UpdateSilhouette(bool revealed)
    {
        if (revealed)
        {
            flickerUntil = 0f;
            ShadowFlickering = false;
            return;
        }

        if (Time.time >= nextFlicker)
        {
            flickerUntil = Time.time + 0.23f;
            nextFlicker = Time.time + Random.Range(1.3f, 2.6f);
        }

        ShadowFlickering = Time.time < flickerUntil &&
            (flickerUntil - Time.time > 0.13f || flickerUntil - Time.time < 0.08f);
    }

    private void UpdateThrownObjects(bool allowNewThrow, Vector3 playerPosition, ref float nextPropThrow)
    {
        if (flyingProp == null)
        {
            if (!allowNewThrow || Time.time < Mathf.Max(nextThrow, nextPropThrow) || props.Length == 0) return;
            flyingProp = props[throwCount % props.Length];
            var towardPlayer = Vector3.ProjectOnPlane(playerPosition - transform.position, Vector3.up);
            var direction = towardPlayer.sqrMagnitude > 0.01f ? towardPlayer.normalized : throwOrigin.forward;
            var travel = Mathf.Clamp(towardPlayer.magnitude, 0.9f, 3.8f);
            release = transform.position - Vector3.up * 0.22f + direction * 0.15f;
            releaseRotation = Quaternion.LookRotation(direction);
            landing = new Vector3(release.x, (questFloor ?? throwOrigin.position.y) + 0.07f, release.z) + direction * travel;
            throwStarted = Time.time;
            nextPropThrow = throwStarted + FlightTime + BreakTime + 5f;
            flyingProp.SetPositionAndRotation(release, releaseRotation);
            flyingProp.gameObject.SetActive(true);
        }

        var elapsed = Time.time - throwStarted;
        if (elapsed < FlightTime)
        {
            var progress = elapsed / FlightTime;
            flyingProp.SetPositionAndRotation(
                Vector3.Lerp(release, landing, progress) + Vector3.up * (progress * (1f - progress) * 2.16f),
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
        nextThrow = Time.time + Random.Range(8f, 12f);
    }
}
