using System.Collections;
using UnityEngine;

public class LoadingScreenController : MonoBehaviour
{
    [Header("Positions")]
    [SerializeField] private GameObject[] positionMarkers;

    [Header("blink")]
    [SerializeField] private float blinkInterval = 0.4f;

    private Coroutine blinkRoutine;

    public void Show(int levelIndex)
    {
        gameObject.SetActive(true);

        StopBlink();
        HideAllMarkers();

        if (positionMarkers == null) return;
        if (levelIndex < 0 || levelIndex >= positionMarkers.Length) return;

        GameObject marker = positionMarkers[levelIndex];
        if (marker == null) return;

        blinkRoutine = StartCoroutine(BlinkRoutine(marker));
    }

    public void Hide()
    {
        StopBlink();
        HideAllMarkers();
        gameObject.SetActive(false);
    }

    private IEnumerator BlinkRoutine(GameObject marker)
    {
        bool on = true;

        while (true)
        {
            marker.SetActive(on);
            yield return new WaitForSecondsRealtime(blinkInterval);
            on = !on;
        }
    }

    private void StopBlink()
    {
        if (blinkRoutine != null)
        {
            StopCoroutine(blinkRoutine);
            blinkRoutine = null;
        }
    }

    private void HideAllMarkers()
    {
        if (positionMarkers == null) return;

        foreach (var marker in positionMarkers)
        {
            if (marker != null) marker.SetActive(false);
        }
    }

    private void OnDisable()
    {
        StopBlink();
        HideAllMarkers();
    }
}
