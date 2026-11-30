using UnityEngine;

public class LegIK2D : MonoBehaviour
{
    [Header("Hip")]
    [SerializeField] private Transform hip;

    [Header("Visual")]
    [SerializeField] private LineRenderer lineRenderer;
    [SerializeField] private AnimationCurve widthCurve = AnimationCurve.Linear(0f, 0.08f, 1f, 0.03f);

    [Header("Length")]
    [SerializeField] private float upperLength = 0.5f;
    [SerializeField] private float lowerLength = 0.5f;

    [Header("Elbow")]
    [SerializeField] private float elbowSide = 1f;
    [SerializeField] private float kneeSmoothSpeed = 15f;

    [Header("Rest Position")]
    [SerializeField] private Vector2 restOffset = new Vector2(0.5f, 0f);
    [SerializeField] private float stepTriggerDistance = 0.6f;
    [SerializeField] private float stepDuration = 0.15f;
    [SerializeField] private float stepOvershoot = 0.15f;
    [SerializeField] private LegIK2D waveParent;

    [Header("Gait Sync")]
    [SerializeField] private bool useGaitSync = true;

    [Header("Speed Adaptation")]
    [SerializeField] private bool adaptToSpeed = true;
    [SerializeField, Min(0f)] private float strideSpeedGain = 0.15f;
    [SerializeField, Min(0f)] private float maxTriggerDistance = 1f;
    [SerializeField, Min(0f)] private float leadTime = 0.1f;
    [SerializeField, Min(0f)] private float durationSpeedGain = 0.12f;
    [SerializeField, Min(0.01f)] private float minStepDuration = 0.07f;
    [SerializeField, Min(0.1f)] private float velocitySmoothing = 5f;

    [Header("Reach Safety")]
    [SerializeField, Range(0.5f, 1f)] private float overextendFraction = 0.92f;
    [SerializeField, Range(0.5f, 1f)] private float landingReachFraction = 0.9f;

    [Header("Step Arc")]
    [SerializeField, Min(0f)] private float stepArc = 0.08f;

    [Header("Rithm")]
    [SerializeField] private float phaseOffset = 0f;
    [SerializeField, Range(0f, 0.5f)] private float cadenceJitter = 0.15f;
    [SerializeField] private int randomSeed = 0;

    public static event System.Action<LegIK2D> OnAnyStepStarted;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        OnAnyStepStarted = null;
    }

    public bool IsStepping { get; private set; }
    public Vector2 KneeWorldPos => currentKneePos;
    public Vector2 FootWorldPos => currentFootPos;
    public Vector2 HipWorldPos => hip.position;

    private Vector2 currentFootPos;
    private Vector2 currentKneePos;
    private Vector2 stepStartPos, stepEndPos;
    private float stepTimer;
    private float currentStepDuration;
    private Vector2 lastHipPos, hipVelocityDir, hipVelocity;

    private float nextEligibleStepTime;
    private float effectiveTriggerDistance;
    private float effectiveStepDuration;

    private float autoElbowSide;

    private int gaitIndex = -2;
    private bool gaitRightSide;
    private int lastGaitCycle;
    private bool gaitCycleReady;

    private void Awake()
    {
        currentFootPos = (Vector2)hip.position + RotatedRestOffset();
        stepEndPos = currentFootPos;
        lastHipPos = hip.position;

        autoElbowSide = Mathf.Sign(restOffset.y == 0f ? 1f : restOffset.y) * elbowSide;
        gaitRightSide = restOffset.y < 0f;

        Vector2 initialDir = (currentFootPos - (Vector2)hip.position).normalized;
        Vector2 initialPerp = new Vector2(-initialDir.y, initialDir.x) * autoElbowSide;
        currentKneePos = (Vector2)hip.position + initialDir * upperLength * 0.5f + initialPerp * 0.1f;

        int seed = randomSeed != 0 ? randomSeed : GetInstanceID();
        var rng = new System.Random(seed);
        float jitterT = (float)(rng.NextDouble() * 2.0 - 1.0);

        effectiveTriggerDistance = stepTriggerDistance * (1f + jitterT * cadenceJitter);
        effectiveStepDuration = stepDuration * (1f + jitterT * cadenceJitter);
        currentStepDuration = effectiveStepDuration;

        nextEligibleStepTime = Time.time + phaseOffset;

        if (lineRenderer != null)
        {
            lineRenderer.positionCount = 3;
            lineRenderer.widthCurve = widthCurve;
            lineRenderer.widthMultiplier = 1f;
            lineRenderer.useWorldSpace = true;
        }
    }

    private void Update()
    {
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);

        Vector2 hipPos = hip.position;
        Vector2 hipDelta = hipPos - lastHipPos;
        if (hipDelta.sqrMagnitude > 0.00001f)
            hipVelocityDir = hipDelta.normalized;
        lastHipPos = hipPos;

        hipVelocity = Vector2.Lerp(hipVelocity, hipDelta / dt, 1f - Mathf.Exp(-velocitySmoothing * dt));

        Vector2 desiredRest = hipPos + RotatedRestOffset();

        CentipedeGait gait = GetActiveGait();
        bool gaitDriven = gait != null;

        bool wantStep;
        if (gaitDriven)
        {
            wantStep = ConsumeGaitCycle(gait);
        }
        else
        {
            gaitCycleReady = false;

            bool waveClear = waveParent == null || !waveParent.IsStepping;
            bool timeClear = Time.time >= nextEligibleStepTime;
            bool farEnough = Vector2.Distance(currentFootPos, desiredRest) > GetTriggerDistance();
            wantStep = waveClear && timeClear && farEnough;
        }

        bool overextended = (adaptToSpeed || gaitDriven)
            && Vector2.Distance(hipPos, currentFootPos) > (upperLength + lowerLength) * overextendFraction;

        if (!IsStepping && (wantStep || overextended))
            BeginStep(hipPos, desiredRest, gait);

        if (IsStepping)
            UpdateStep();

        SolveAndDraw(currentFootPos);
    }

    private CentipedeGait GetActiveGait()
    {
        if (!useGaitSync) return null;

        CentipedeGait gait = CentipedeGait.Instance;
        if (gait == null || !gait.Moving) return null;

        if (gaitIndex == -2)
        {
            int index = gait.GetSegmentIndex(hip);
            if (index == -2) return null;

            gaitIndex = index;
        }

        return gaitIndex >= 0 ? gait : null;
    }

    private bool ConsumeGaitCycle(CentipedeGait gait)
    {
        int cycle = Mathf.FloorToInt(gait.GetLegPhase(gaitIndex, gaitRightSide));

        if (!gaitCycleReady)
        {
            lastGaitCycle = cycle;
            gaitCycleReady = true;
            return false;
        }

        bool crossed = cycle > lastGaitCycle;
        lastGaitCycle = cycle;
        return crossed;
    }

    private float GetTriggerDistance()
    {
        if (!adaptToSpeed) return effectiveTriggerDistance;

        float scaled = effectiveTriggerDistance * (1f + strideSpeedGain * hipVelocity.magnitude);
        return Mathf.Min(scaled, Mathf.Max(maxTriggerDistance, effectiveTriggerDistance));
    }

    private void BeginStep(Vector2 hipPos, Vector2 desiredRest, CentipedeGait gait)
    {
        stepStartPos = currentFootPos;

        if (gait != null)
        {
            currentStepDuration = gait.SwingDuration;

            Vector2 velocity = gait.Velocity;
            Vector2 dir = velocity.sqrMagnitude > 0.0001f ? velocity.normalized : hipVelocityDir;

            Vector2 predictedHip = hipPos + velocity * currentStepDuration;
            stepEndPos = ClampLanding(predictedHip, predictedHip + RotatedRestOffset() + dir * gait.Lead);
        }
        else if (adaptToSpeed)
        {
            float speed = hipVelocity.magnitude;
            float scaledDuration = effectiveStepDuration / (1f + durationSpeedGain * speed);
            currentStepDuration = Mathf.Min(effectiveStepDuration, Mathf.Max(minStepDuration, scaledDuration));

            Vector2 predictedHip = hipPos + hipVelocity * currentStepDuration;
            Vector2 end = predictedHip + RotatedRestOffset() + hipVelocity * leadTime + hipVelocityDir * stepOvershoot;

            stepEndPos = ClampLanding(predictedHip, end);
        }
        else
        {
            currentStepDuration = effectiveStepDuration;
            stepEndPos = desiredRest + hipVelocityDir * stepOvershoot;
        }

        stepTimer = 0f;
        IsStepping = true;
        OnAnyStepStarted?.Invoke(this);
    }

    private Vector2 ClampLanding(Vector2 predictedHip, Vector2 end)
    {
        float maxLanding = (upperLength + lowerLength) * landingReachFraction;
        Vector2 fromHip = end - predictedHip;

        if (fromHip.magnitude > maxLanding)
            return predictedHip + fromHip.normalized * maxLanding;

        return end;
    }

    private void UpdateStep()
    {
        stepTimer += Time.deltaTime;
        float raw = Mathf.Clamp01(stepTimer / currentStepDuration);
        float t = raw * raw * (3f - 2f * raw);

        currentFootPos = Vector2.Lerp(stepStartPos, stepEndPos, t) + GetArcOffset(raw);

        if (raw >= 1f)
        {
            IsStepping = false;
            nextEligibleStepTime = Time.time;
        }
    }

    private Vector2 GetArcOffset(float raw)
    {
        if (stepArc <= 0f) return Vector2.zero;

        Vector2 stepDir = stepEndPos - stepStartPos;
        float length = stepDir.magnitude;
        if (length < 0.0001f) return Vector2.zero;
        stepDir /= length;

        Vector2 outward = RotatedRestOffset();
        outward -= stepDir * Vector2.Dot(outward, stepDir);
        if (outward.sqrMagnitude < 0.0001f) return Vector2.zero;
        outward.Normalize();

        float strideScale = Mathf.Clamp01(length / 0.3f);
        return outward * (Mathf.Sin(raw * Mathf.PI) * stepArc * strideScale);
    }

    private Vector2 RotatedRestOffset() => hip.rotation * restOffset;

    private void SolveAndDraw(Vector2 targetWorldPos)
    {
        Vector2 hipPos = hip.position;
        Vector2 toTarget = targetWorldPos - hipPos;
        float maxReach = upperLength + lowerLength - 0.001f;
        float c = Mathf.Clamp(toTarget.magnitude, 0.0001f, maxReach);
        Vector2 dir = toTarget / Mathf.Max(toTarget.magnitude, 0.0001f);

        float a = upperLength, b = lowerLength;
        float a2 = Mathf.Clamp((c * c + a * a - b * b) / (2f * c), 0f, a);
        float h = Mathf.Sqrt(Mathf.Max(0f, a * a - a2 * a2));

        Vector2 mid = hipPos + dir * a2;
        Vector2 perp = new Vector2(-dir.y, dir.x);

        Vector2 targetKnee = mid + perp * h * autoElbowSide;

        currentKneePos = Vector2.Lerp(currentKneePos, targetKnee, kneeSmoothSpeed * Time.deltaTime);

        if (lineRenderer != null)
        {
            lineRenderer.SetPosition(0, hipPos);
            lineRenderer.SetPosition(1, currentKneePos);
            lineRenderer.SetPosition(2, targetWorldPos);
        }
    }
}