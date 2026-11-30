using UnityEngine;

/// <summary>
/// Relógio de marcha da centopeia. A fase avança com a DISTÂNCIA percorrida pela cabeça
/// (um ciclo a cada strideLength), então parar a criatura para o ciclo e correr acelera os passos.
/// Cada perna calcula a própria fase a partir do segmento em que está:
/// - ao longo do corpo as fases são defasadas, formando uma onda que percorre as pernas;
/// - as pernas dos dois lados do mesmo segmento ficam em oposição de fase.
/// As pernas (LegIK2D) consultam este componente para saber quando dar cada passo.
/// </summary>
[DefaultExecutionOrder(-100)]
public class CentipedeGait : MonoBehaviour
{
    public static CentipedeGait Instance { get; private set; }

    [Header("References")]
    [Tooltip("Transform da cabeça: sua velocidade comanda a marcha.")]
    [SerializeField] private Transform head;
    [SerializeField] private BodyChainController body;

    [Header("Stride")]
    [Tooltip("Distância que o corpo percorre em um ciclo completo de passo. Maior = passos mais longos e menos frequentes. Precisa caber no alcance das pernas.")]
    [SerializeField, Min(0.1f)] private float strideLength = 1.5f;
    [Tooltip("Fração do ciclo em que a perna está no ar. O resto do ciclo ela fica plantada no chão.")]
    [SerializeField, Range(0.1f, 0.8f)] private float swingFraction = 0.35f;
    [SerializeField, Min(0.01f)] private float minSwingDuration = 0.07f;
    [SerializeField, Min(0.01f)] private float maxSwingDuration = 0.3f;

    [Header("Wave")]
    [Tooltip("Comprimento de onda em segmentos: de quantos em quantos segmentos o padrão de passos se repete ao longo do corpo.")]
    [SerializeField, Min(1f)] private float segmentsPerWave = 6f;
    [Tooltip("Ligado: a onda de passos sobe da traseira para a cabeça. Desligado: da cabeça para a traseira.")]
    [SerializeField] private bool waveFromRear = true;
    [Tooltip("Defasagem entre as pernas dos dois lados do mesmo segmento (0,5 = alternadas).")]
    [SerializeField, Range(0f, 1f)] private float oppositeSidePhase = 0.5f;

    [Header("Movement Detection")]
    [Tooltip("Abaixo desta velocidade a marcha pausa e as pernas voltam ao comportamento normal de se reposicionar.")]
    [SerializeField, Min(0f)] private float minSpeed = 0.1f;
    [SerializeField, Min(0.1f)] private float speedSmoothing = 8f;

    private Vector2 lastHeadPos;
    private Vector2 velocity;
    private float phase;
    private bool initialized;

    public Vector2 Velocity => velocity;
    public float Speed => velocity.magnitude;
    public bool Moving { get; private set; }

    // Duração do passo no ar: mais curta quanto mais rápida a criatura
    public float SwingDuration => Mathf.Clamp(swingFraction * strideLength / Mathf.Max(Speed, 0.01f), minSwingDuration, maxSwingDuration);

    // Quanto o pé pousa à frente do ponto de descanso, para ficar centrado nele durante a fase plantada
    public float Lead => strideLength * (1f - swingFraction) * 0.5f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    private void Reset()
    {
        HeadStateMovement headMovement = GetComponentInParent<HeadStateMovement>();
        if (headMovement != null) head = headMovement.transform;

        body = GetComponentInParent<BodyChainController>();
    }

    private void OnEnable()
    {
        Instance = this;
    }

    private void OnDisable()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        if (head == null)
        {
            HeadStateMovement headMovement = FindFirstObjectByType<HeadStateMovement>();
            if (headMovement != null) head = headMovement.transform;
        }

        if (body == null)
            body = FindFirstObjectByType<BodyChainController>();

        if (head == null)
            Debug.LogWarning($"{name}: cabeça não encontrada, a marcha não vai funcionar", this);
    }

    private void Update()
    {
        if (head == null) return;

        Vector2 pos = head.position;

        if (!initialized)
        {
            lastHeadPos = pos;
            initialized = true;
            return;
        }

        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        Vector2 delta = pos - lastHeadPos;
        lastHeadPos = pos;

        // Ignora teletransportes
        if (delta.magnitude > 5f) return;

        velocity = Vector2.Lerp(velocity, delta / dt, 1f - Mathf.Exp(-speedSmoothing * dt));

        float threshold = Moving ? minSpeed * 0.6f : minSpeed;
        Moving = Speed > threshold;

        if (Moving)
            phase += delta.magnitude / strideLength;
    }

    /// <summary>
    /// Fase (em ciclos) de uma perna. Cada vez que o valor cruza um número inteiro, a perna dá um passo.
    /// </summary>
    public float GetLegPhase(int segmentIndex, bool rightSide)
    {
        float waveLag = 1f / segmentsPerWave;
        float wave = (waveFromRear ? segmentIndex : -segmentIndex) * waveLag;
        float side = rightSide ? oppositeSidePhase : 0f;

        return phase + wave + side;
    }

    /// <summary>
    /// Índice do segmento que contém o transform, -1 se ele não estiver em nenhum segmento,
    /// ou -2 se o corpo ainda não está disponível.
    /// </summary>
    public int GetSegmentIndex(Transform t)
    {
        return body != null ? body.GetSegmentIndex(t) : -2;
    }
}
