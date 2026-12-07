using System;
using UnityEngine;

public static class BrightnessSettings
{
    private const string Key = "settings.brightness.intensity";

    public static event Action<float> Changed;

    public static bool HasSavedValue => PlayerPrefs.HasKey(Key);

    public static float Intensity => PlayerPrefs.GetFloat(Key, 1f);

    public static void Set(float intensity)
    {
        intensity = Mathf.Max(0f, intensity);
        PlayerPrefs.SetFloat(Key, intensity);
        Changed?.Invoke(intensity);
    }

    public static void Save()
    {
        PlayerPrefs.Save();
    }
}