using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CentipedeAudio : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private CentipedeBiteKill biteKill;
    [SerializeField] private HeadSpriteFacing headSpriteFacing;

    [Header("SFX Names")]
    [SerializeField] private string biteSoundName = "CentipedeBite";
    [SerializeField] private string spasmSoundName = "CentipedeSpasm";
    [SerializeField] private string loopSoundName = "CentipedeLoop";
    [SerializeField] private string[] stepSoundNames = { "CentipideStep", "CentipideStep2" };

    [Header("Volume")]
    [SerializeField, Range(0f, 1f)] private float biteVolume = 1f;
    [SerializeField, Range(0f, 1f)] private float spasmVolume = 0.8f;
    [SerializeField, Range(0f, 1f)] private float stepVolume = 0.6f;
    [SerializeField, Range(0f, 1f)] private float loopVolume = 1f;

    [Header("Steps")]
    [SerializeField, Min(0f)] private float minStepInterval = 0.08f;
    [SerializeField, Range(0f, 1f)] private float legChanceMin = 0.3f;
    [SerializeField, Range(0f, 1f)] private float legChanceMax = 0.9f;
    [SerializeField, Min(0f)] private float maxStepDelay = 0.05f;

    [Header("Distance")]
    [SerializeField] private bool useDistanceFalloff = true;
    [SerializeField, Min(0f)] private float fullVolumeDistance = 3f;
    [SerializeField, Min(0.1f)] private float silentDistance = 15f;
    [SerializeField, Min(0f)] private float loopHysteresis = 1f;
    [SerializeField] private string playerTag = "Player";

    private readonly Dictionary<LegIK2D, float> legChances = new Dictionary<LegIK2D, float>();

    private Transform listener;
    private float nextStepTime;
    private bool loopPlaying;

    private Vector2 SourcePosition => headSpriteFacing != null
        ? (Vector2)headSpriteFacing.transform.position
        : (Vector2)transform.position;

    private void Reset()
    {
        biteKill = GetComponentInChildren<CentipedeBiteKill>();
        if (biteKill == null) biteKill = GetComponentInParent<CentipedeBiteKill>();

        headSpriteFacing = GetComponentInChildren<HeadSpriteFacing>();
        if (headSpriteFacing == null) headSpriteFacing = GetComponentInParent<HeadSpriteFacing>();
    }

    private void OnValidate()
    {
        if (Application.isPlaying && loopPlaying && SoundManager.Instance != null)
            SoundManager.Instance.SetLoopingVolume(loopVolume);
    }

    private void OnEnable()
    {
        if (biteKill != null) biteKill.OnPlayerKilled += HandleBite;
        if (headSpriteFacing != null) headSpriteFacing.OnTrembleStarted += HandleSpasm;
        LegIK2D.OnAnyStepStarted += HandleStep;
    }

    private void OnDisable()
    {
        if (biteKill != null) biteKill.OnPlayerKilled -= HandleBite;
        if (headSpriteFacing != null) headSpriteFacing.OnTrembleStarted -= HandleSpasm;
        LegIK2D.OnAnyStepStarted -= HandleStep;

        legChances.Clear();
        StopLoop();
    }

    private void Update()
    {
        UpdateLoop();
    }

    private void HandleBite()
    {
        Play(biteSoundName, biteVolume, false);
    }

    private void HandleSpasm()
    {
        Play(spasmSoundName, spasmVolume * DistanceFactor(SourcePosition), false);
    }

    private void HandleStep(LegIK2D leg)
    {
        if (Random.value > GetLegChance(leg)) return;
        if (Time.time < nextStepTime) return;

        string sound = PickStepSound();
        if (string.IsNullOrEmpty(sound)) return;

        float volume = stepVolume * DistanceFactor(leg.FootWorldPos);
        if (volume <= 0.01f) return;

        nextStepTime = Time.time + minStepInterval;

        float delay = maxStepDelay > 0f ? Random.Range(0f, maxStepDelay) : 0f;

        if (delay <= 0f)
            Play(sound, volume, true);
        else
            StartCoroutine(PlayStepDelayed(sound, delay, volume));
    }

    private string PickStepSound()
    {
        if (stepSoundNames == null || stepSoundNames.Length == 0) return null;

        return stepSoundNames[Random.Range(0, stepSoundNames.Length)];
    }

    private float GetLegChance(LegIK2D leg)
    {
        if (!legChances.TryGetValue(leg, out float chance))
        {
            chance = Random.Range(Mathf.Min(legChanceMin, legChanceMax), Mathf.Max(legChanceMin, legChanceMax));
            legChances[leg] = chance;
        }

        return chance;
    }

    private IEnumerator PlayStepDelayed(string sound, float delay, float volume)
    {
        yield return new WaitForSeconds(delay);

        Play(sound, volume, true);
    }

    private void UpdateLoop()
    {
        if (string.IsNullOrEmpty(loopSoundName)) return;

        float limit = loopPlaying ? silentDistance : Mathf.Max(0f, silentDistance - loopHysteresis);
        bool inRange = !useDistanceFalloff
            || !TryGetDistance(SourcePosition, out float distance)
            || distance <= limit;

        if (inRange && !loopPlaying)
            StartLoop();
        else if (!inRange && loopPlaying)
            StopLoop();
    }

    private void StartLoop()
    {
        if (SoundManager.Instance == null) return;

        SoundManager.Instance.PlayLoopingSFX(loopSoundName, loopVolume);
        loopPlaying = true;
    }

    private void StopLoop()
    {
        if (!loopPlaying) return;

        loopPlaying = false;

        if (SoundManager.Instance != null)
            SoundManager.Instance.StopLoopingSFX();
    }

    private bool TryGetDistance(Vector2 from, out float distance)
    {
        distance = 0f;

        if (listener == null)
        {
            GameObject player = GameObject.FindGameObjectWithTag(playerTag);
            if (player != null) listener = player.transform;
        }

        if (listener == null) return false;

        distance = Vector2.Distance(from, listener.position);
        return true;
    }

    private float DistanceFactor(Vector2 from)
    {
        if (!useDistanceFalloff) return 1f;
        if (!TryGetDistance(from, out float distance)) return 1f;

        return Mathf.Clamp01(Mathf.InverseLerp(silentDistance, fullVolumeDistance, distance));
    }

    private static void Play(string soundName, float volume, bool randomPitch)
    {
        if (string.IsNullOrEmpty(soundName) || volume <= 0f || SoundManager.Instance == null) return;

        SoundManager.Instance.PlaySFX(soundName, volume, randomPitch);
    }
}