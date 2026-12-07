using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public class GlobalLightBrightness : MonoBehaviour
{
    private const float RetryInterval = 0.25f;
    private const float RetryDuration = 3f;

    private static GlobalLightBrightness instance;

    private Light2D globalLight;
    private Coroutine searchRoutine;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null) return;

        var go = new GameObject(nameof(GlobalLightBrightness));
        DontDestroyOnLoad(go);
        instance = go.AddComponent<GlobalLightBrightness>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        BrightnessSettings.Changed += OnBrightnessChanged;

        BeginSearch();
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        BrightnessSettings.Changed -= OnBrightnessChanged;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        globalLight = null;
        BeginSearch();
    }

    private void OnBrightnessChanged(float intensity)
    {
        if (globalLight == null)
        {
            if (TryFindGlobalLight()) return;
            return;
        }

        globalLight.intensity = intensity;
    }

    private void BeginSearch()
    {
        if (searchRoutine != null) StopCoroutine(searchRoutine);
        searchRoutine = StartCoroutine(SearchRoutine());
    }

    private IEnumerator SearchRoutine()
    {
        yield return null;

        WaitForSecondsRealtime wait = new WaitForSecondsRealtime(RetryInterval);
        float elapsed = 0f;

        while (globalLight == null && elapsed < RetryDuration)
        {
            if (TryFindGlobalLight()) break;

            yield return wait;
            elapsed += RetryInterval;
        }

        searchRoutine = null;
    }

    private bool TryFindGlobalLight()
    {
        Light2D[] lights = FindObjectsByType<Light2D>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

        foreach (Light2D light in lights)
        {
            if (light.lightType != Light2D.LightType.Global) continue;

            globalLight = light;
            Apply();
            return true;
        }

        return false;
    }

    private void Apply()
    {
        if (globalLight == null || !BrightnessSettings.HasSavedValue) return;

        globalLight.intensity = BrightnessSettings.Intensity;
    }
}