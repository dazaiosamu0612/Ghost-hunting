using UnityEngine;

public sealed class GhostBehaviorCue : MonoBehaviour
{
    [SerializeField] private AudioSource knocks;
    [SerializeField] private GameObject shadowSilhouette;
    [SerializeField] private Transform furniture;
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
    private Vector3[] propPositions;
    private Quaternion[] propRotations;

    public bool OwnsSilhouette(Renderer renderer)
    {
        return shadowSilhouette != null && renderer.transform.IsChildOf(shadowSilhouette.transform);
    }

    public bool OwnsSurface(Transform surface)
    {
        return furniture != null && surface != null && surface.IsChildOf(furniture);
    }

    public void SetFurnitureVisible(bool value)
    {
        if (furniture != null) furniture.gameObject.SetActive(value);
    }

    private void OnEnable()
    {
        nextKnock = Time.time + 0.7f;
        nextFlicker = Time.time + 0.35f;
        flickerUntil = 0f;
        nextThrow = Time.time + 1.15f;
        throwCount = 0;
        if (furniture == null || propPositions != null) return;

        propPositions = new Vector3[props.Length];
        propRotations = new Quaternion[props.Length];
        for (var i = 0; i < props.Length; i++)
        {
            propPositions[i] = props[i].localPosition;
            propRotations[i] = props[i].localRotation;
        }
    }

    private void OnDisable()
    {
        if (shadowSilhouette != null) shadowSilhouette.SetActive(false);
        if (knocks != null) knocks.Stop();
        if (furniture == null || propPositions == null) return;

        RestoreProps();
        foreach (var fragment in fragments) fragment.gameObject.SetActive(false);
        flyingProp = null;
    }

    private void RestoreProps()
    {
        for (var i = 0; i < props.Length; i++)
        {
            props[i].SetLocalPositionAndRotation(propPositions[i], propRotations[i]);
            props[i].gameObject.SetActive(true);
        }
    }

    public void Tick(Camera view, bool revealed, bool weakened)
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
            UpdateSilhouette(view, revealed);

        if (furniture != null && furniture.gameObject.activeInHierarchy)
            UpdateThrownObjects();
    }

    private void UpdateSilhouette(Camera view, bool revealed)
    {
        var point = view.WorldToViewportPoint(shadowSilhouette.transform.position);
        var peripheral = point.z > 0f && point.y > 0.08f && point.y < 0.92f &&
            ((point.x > 0.03f && point.x < 0.26f) || (point.x > 0.74f && point.x < 0.97f));

        if (revealed || !peripheral)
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

    private void UpdateThrownObjects()
    {
        if (flyingProp == null)
        {
            if (Time.time < nextThrow || props.Length == 0) return;
            if (throwCount >= props.Length)
            {
                RestoreProps();
                throwCount = 0;
                nextThrow = Time.time + 0.9f;
                return;
            }
            flyingProp = props[throwCount];
            release = flyingProp.position;
            releaseRotation = flyingProp.rotation;
            var direction = Quaternion.Euler(0f, throwCount * 125f, 0f) * furniture.forward;
            landing = furniture.position + direction * 1.25f + Vector3.up * 0.07f;
            throwStarted = Time.time;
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
        nextThrow = Time.time + (throwCount == props.Length ? 5f : 2.8f);
    }
}
