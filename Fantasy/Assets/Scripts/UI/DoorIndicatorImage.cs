using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class DoorIndicatorImage : MonoBehaviour
{
    [Header("Luzes (máximo = quantidade de imagens atribuídas)")]
    [SerializeField] private Image firstImage;
    [SerializeField] private Image secondImage;
    [SerializeField] private Image thirdImage;
    [SerializeField] private Image fourthImage;

    [Header("Reset por nível")]
    [Tooltip("Se vazio, procura um LevelSpawnController na cena.")]
    [SerializeField] private LevelSpawnController levelSpawner;

    [Header("Busca de geradores")]
    [SerializeField, Min(0.05f)] private float searchInterval = 0.25f;
    [Tooltip("Para a busca depois desse tempo sem aparecer nenhum gerador novo.")]
    [SerializeField, Min(0f)] private float settleTime = 3f;
    [Tooltip("Para a busca depois desse tempo caso nenhum gerador tenha sido encontrado.")]
    [SerializeField, Min(0f)] private float maxSearchTime = 10f;

    [Header("Cores")]
    [SerializeField] private Color incompleteColor = Color.red;
    [SerializeField] private Color completeColor = Color.green;

    private readonly HashSet<ButtonInteractable> registeredButtons = new HashSet<ButtonInteractable>();
    private readonly List<Image> indicatorImages = new List<Image>();
    private Coroutine searchCoroutine;

    private int MaxLights => indicatorImages.Count;

    private void Awake()
    {
        Image[] all = { firstImage, secondImage, thirdImage, fourthImage };

        indicatorImages.Clear();
        foreach (Image img in all)
        {
            if (img != null) indicatorImages.Add(img);
        }
    }

    private void OnEnable()
    {
        if (levelSpawner == null)
            levelSpawner = FindAnyObjectByType<LevelSpawnController>();

        if (levelSpawner != null)
            levelSpawner.Spawned += OnLevelSpawned;

        Rescan();
    }

    private void OnDisable()
    {
        if (levelSpawner != null)
            levelSpawner.Spawned -= OnLevelSpawned;

        StopSearch();
    }

    private void OnDestroy()
    {
        StopSearch();
        ClearRegistered();
    }

    private void OnLevelSpawned(LevelSpawnController spawner)
    {
        Rescan();
    }

    /// <summary>
    /// Zera as luzes, esquece os geradores atuais e procura de novo.
    /// É chamado sozinho a cada nível carregado pelo LevelSpawnController.
    /// </summary>
    public void Rescan()
    {
        StopSearch();
        ClearRegistered();
        UpdateIndicators();
        StartSearch();
    }

    private void ClearRegistered()
    {
        foreach (ButtonInteractable button in registeredButtons)
        {
            if (button != null)
                button.OnPressedChanged -= OnButtonStateChanged;
        }

        registeredButtons.Clear();
    }

    private void StartSearch()
    {
        if (!isActiveAndEnabled || MaxLights == 0) return;

        searchCoroutine = StartCoroutine(SearchForButtonsRoutine());
    }

    private void StopSearch()
    {
        if (searchCoroutine != null)
        {
            StopCoroutine(searchCoroutine);
            searchCoroutine = null;
        }
    }

    private IEnumerator SearchForButtonsRoutine()
    {
        // espera 1 frame: o mapa anterior só é destruído no fim do frame em que o novo é criado
        yield return null;

        WaitForSecondsRealtime wait = new WaitForSecondsRealtime(searchInterval);

        float startTime = Time.unscaledTime;
        float lastFoundTime = startTime;

        while (true)
        {
            if (ScanOnce())
            {
                lastFoundTime = Time.unscaledTime;
                UpdateIndicators();
            }

            if (registeredButtons.Count >= MaxLights) break;

            float now = Time.unscaledTime;
            bool settled = registeredButtons.Count > 0 && now - lastFoundTime >= settleTime;
            bool timedOut = now - startTime >= maxSearchTime;

            if (settled || timedOut) break;

            yield return wait;
        }

        UpdateIndicators();
        searchCoroutine = null;
    }

    private bool ScanOnce()
    {
        registeredButtons.RemoveWhere(b => b == null);

        ButtonInteractable[] foundButtons = FindObjectsByType<ButtonInteractable>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        bool foundNew = false;

        foreach (ButtonInteractable button in foundButtons)
        {
            if (registeredButtons.Count >= MaxLights) break;

            if (button != null && registeredButtons.Add(button))
            {
                button.OnPressedChanged += OnButtonStateChanged;
                foundNew = true;
            }
        }

        return foundNew;
    }

    private void OnButtonStateChanged(ButtonInteractable button)
    {
        UpdateIndicators();
    }

    private void UpdateIndicators()
    {
        int total = 0;
        int solved = 0;

        foreach (ButtonInteractable button in registeredButtons)
        {
            if (button == null) continue;

            total++;
            if (button.IsPressed) solved++;
        }

        int lights = indicatorImages.Count;
        int litCount;

        if (total <= 0)
            litCount = 0;
        else if (solved >= total)
            litCount = lights;
        else
            litCount = (solved * lights) / total;

        for (int i = 0; i < lights; i++)
        {
            indicatorImages[i].color = i < litCount ? completeColor : incompleteColor;
        }
    }
}