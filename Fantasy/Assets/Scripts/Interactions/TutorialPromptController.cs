using System.Collections;
using UnityEngine;

[RequireComponent(typeof(Collider2D))]
public class TutorialPromptController : MonoBehaviour
{
    [Header("Visual")]
    [SerializeField] private SpriteRenderer spriteRenderer;

    [Header("Fade")]
    [SerializeField] private float fadeDuration = 0.5f;
    [SerializeField] private bool fadeOutOnExit = true;
    [SerializeField] private bool triggerOnlyOnce = false;
    [SerializeField] private bool useUnscaledTime = true;

    [Header("Player")]
    [SerializeField] private string playerTag = "Player";

    private Coroutine fadeCoroutine;
    private bool hasTriggered;
    private int playerCollidersInside;

    private void Reset()
    {
        var col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;

        if (spriteRenderer == null)
            spriteRenderer = GetComponentInChildren<SpriteRenderer>();
    }

    private void Awake()
    {
        GetComponent<Collider2D>().isTrigger = true;

        if (spriteRenderer == null)
            spriteRenderer = GetComponentInChildren<SpriteRenderer>();

        if (spriteRenderer == null)
            Debug.LogWarning("[TutorialPromptController] Nenhum SpriteRenderer atribuído.", this);

        SetAlpha(0f);
    }

    private void OnDisable()
    {
        // evita ficar preso se o objeto for desativado no meio do fade
        fadeCoroutine = null;
        playerCollidersInside = 0;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!other.CompareTag(playerTag)) return;

        playerCollidersInside++;

        if (playerCollidersInside > 1) return;           // já estava dentro
        if (triggerOnlyOnce && hasTriggered) return;

        hasTriggered = true;
        StartFade(1f);
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (!other.CompareTag(playerTag)) return;

        playerCollidersInside = Mathf.Max(0, playerCollidersInside - 1);

        if (playerCollidersInside > 0) return;           // ainda tem collider dentro
        if (!fadeOutOnExit) return;

        StartFade(0f);
    }

    private void StartFade(float targetAlpha)
    {
        if (!gameObject.activeInHierarchy) return;

        if (fadeCoroutine != null)
            StopCoroutine(fadeCoroutine);

        fadeCoroutine = StartCoroutine(FadeRoutine(targetAlpha));
    }

    private IEnumerator FadeRoutine(float targetAlpha)
    {
        float startAlpha = GetAlpha();
        float elapsed = 0f;

        while (elapsed < fadeDuration)
        {
            elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            SetAlpha(Mathf.Lerp(startAlpha, targetAlpha, elapsed / fadeDuration));
            yield return null;
        }

        SetAlpha(targetAlpha);
        fadeCoroutine = null;
    }

    private void SetAlpha(float alpha)
    {
        if (spriteRenderer == null) return;

        Color c = spriteRenderer.color;
        c.a = alpha;
        spriteRenderer.color = c;
    }

    private float GetAlpha()
    {
        return spriteRenderer != null ? spriteRenderer.color.a : 0f;
    }
}