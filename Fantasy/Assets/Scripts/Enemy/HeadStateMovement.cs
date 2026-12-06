using System;
using UnityEngine;

public class HeadStateMovement : MonoBehaviour
{
    public enum State
    {
        Wander,
        Chase,
        Hide,
        Patrol
    }

    private enum PatrolOrigin
    {
        PlayerLastSeen,
        Sound,
        Signal
    }

    [Header("Current State")]
    [SerializeField] private State currentState = State.Wander;
    public State CurrentState => currentState;

    public event Action<State> OnStateChanged;

    [Header("References")]
    [SerializeField] private Transform player;
    [SerializeField] private BodyChainController bodyChain;

    [Header("Vision / Detection")]
    [SerializeField] private float visionRadius = 6f;
    [SerializeField] private LayerMask obstacleMask;
    [SerializeField] private bool drawVisionGizmo = true;
    private Vector2 lastKnownPlayerPos;
    private bool hasLastKnownPos;

    [Header("Wander")]
    [SerializeField] private float wanderSpeed = 3f;
    [SerializeField] private float changeDirectionSmoothness = 1f;

    [Header("Chase")]
    [SerializeField] private float chaseSpeed = 5f;
    [SerializeField] private float chaseStopDistance = 0.3f;
    [SerializeField] private float chaseGiveUpTime = 5f;
    private float lastSeenPlayerTime;
    private bool lostSightActive;
    private Vector2 lostSightPos;

    [Header("Hide")]
    [SerializeField] private float hideCompressionRadius = 0.5f;
    [SerializeField] private float hideBreatheAmplitude = 0.05f;
    [SerializeField] private float hideBreatheSpeed = 2f;
    private Vector2 hideCenter;

    [Header("Patrol")]
    [SerializeField] private float patrolSpeed = 3.5f;
    [SerializeField] private float patrolSearchRadius = 3f;
    [SerializeField] private int patrolPointCount = 3;
    [SerializeField] private float patrolPointArriveDistance = 0.2f;
    [SerializeField] private float patrolWaitTime = 1f;
    [SerializeField] private float patrolTargetTimeout = 3f;
    private Vector2 patrolCenter;
    private Vector2 patrolTarget;
    private int patrolPointsVisited;
    private bool patrolWaiting;
    private float patrolWaitTimer;
    private float patrolTargetTimer;
    private float effectivePatrolSearchRadius;
    private PatrolOrigin patrolOrigin;

    [Header("Sound / Investigation")]
    [SerializeField] private SoundPerception soundPerception;
    [SerializeField] private float minWanderTimeBetweenInvestigations = 4f;
    [SerializeField] private bool visionPriorityOverSound = true;
    private bool hasPendingInvestigation;
    private Vector2 pendingInvestigationCenter;
    private float pendingInvestigationRadius;
    private int pendingInvestigationSourceId;
    private PatrolOrigin pendingInvestigationOrigin;
    private int activeInvestigationSourceId;
    private float nextInvestigationAllowedTime;

    [Header("Signal")]
    [SerializeField] private bool useAlienSignal = true;
    [SerializeField] private float signalPingInterval = 8f;
    [SerializeField] private float signalMinDistance = 1.5f;
    [SerializeField] private float signalMaxDistance = 4f;
    [SerializeField] private float signalPursueDuration = 15f;
    private float nextSignalPingTime;
    private float signalPursueEndTime;
    private bool pursuingSignal;

    [Header("Limits")]
    [SerializeField] private bool useBounds = false;
    [SerializeField] private Vector2 boundsCenter = Vector2.zero;
    [SerializeField] private Vector2 boundsSize = new Vector2(10f, 10f);
    [SerializeField, Min(0f)] private float boundsEdgeMargin = 1f;

    [Header("Body Bend")]
    [SerializeField] private bool limitBodyBend = true;
    [SerializeField, Range(0f, 180f)] private float maxBendAngle = 45f;
    [SerializeField] private bool drawBendGizmo = true;

    private float noiseOffsetX;
    private float noiseOffsetY;
    private Vector2 currentVelocity;
    private State previousState;

    public Vector2 FacingDirection { get; private set; } = Vector2.right;

    private Transform backPoint;
    private PlayerHideState playerHideState;

    private bool wasPlayerHidden;
    private bool hideBusted;

    public bool HideBusted => hideBusted;

    private bool playerSeen;

    public bool SeesPlayer => playerSeen;

    public bool HasPlayerSearchArea => lostSightActive;

    public Vector2 SearchCenter => lostSightPos;

    public float SearchRadius => patrolSearchRadius;


    private bool PlayerEffectivelyHidden =>
        playerHideState != null && playerHideState.IsHidden && !hideBusted;

    private void Awake()
    {
        noiseOffsetX = UnityEngine.Random.Range(0f, 1000f);
        noiseOffsetY = UnityEngine.Random.Range(0f, 1000f);

        nextSignalPingTime = Time.time + signalPingInterval;

        previousState = currentState;
        EnterState(currentState);
        OnStateChanged?.Invoke(currentState);
    }

    private void Update()
    {
        if (player == null)
        {
            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj != null)
                player = playerObj.transform;
        }

        if (playerHideState == null && player != null)
            playerHideState = player.GetComponent<PlayerHideState>();

        if (backPoint == null)
        {
            backPoint = bodyChain.lastSegment;
        }

        UpdateHideTracking();

        if (currentState != State.Hide)
            UpdateDetection();

        if (currentState == State.Wander)
        {
            TryTriggerAlienSignal();

            if (Time.time >= nextInvestigationAllowedTime
                && soundPerception != null && soundPerception.HasPendingSound)
            {
                if (soundPerception.TryConsumeBestSound(out Vector2 soundPos, out float soundRadius, out int soundSourceId))
                    InvestigateSoundAt(soundPos, soundRadius, soundSourceId);
            }
        }
        else if (currentState == State.Patrol && previousState == State.Patrol)
        {
            switch (patrolOrigin)
            {
                case PatrolOrigin.Sound:
                    if (activeInvestigationSourceId != 0 && soundPerception != null
                        && soundPerception.TryPeekActiveTrackedPosition(activeInvestigationSourceId, out Vector2 updatedPos, out float updatedRadius))
                    {
                        UpdateInvestigationTarget(updatedPos, updatedRadius);
                    }
                    break;

                case PatrolOrigin.Signal:
                    if (!TryUpdateAlienSignalPatrol())
                    {
                        pursuingSignal = false;
                        SetState(State.Wander);
                    }
                    else if (soundPerception != null && soundPerception.HasPendingSound
                        && soundPerception.TryConsumeBestSound(out Vector2 soundPos, out float soundRadius, out int soundSourceId))
                    {
                        pursuingSignal = false;
                        RedirectInvestigation(soundPos, soundRadius, soundSourceId, PatrolOrigin.Sound);
                    }
                    break;

                case PatrolOrigin.PlayerLastSeen:
                    if (!visionPriorityOverSound && soundPerception != null && soundPerception.HasPendingSound
                        && soundPerception.TryConsumeBestSound(out Vector2 lsSoundPos, out float lsSoundRadius, out int lsSoundSourceId))
                    {
                        RedirectInvestigation(lsSoundPos, lsSoundRadius, lsSoundSourceId, PatrolOrigin.Sound);
                    }
                    break;
            }
        }

        if (currentState != previousState)
        {
            ExitState(previousState);
            EnterState(currentState);
            previousState = currentState;
            OnStateChanged?.Invoke(currentState);
        }

        switch (currentState)
        {
            case State.Wander:
                UpdateWander();
                break;
            case State.Chase:
                UpdateChase();
                break;
            case State.Hide:
                UpdateHide();
                break;
            case State.Patrol:
                UpdatePatrol();
                break;
        }

        if (bodyChain != null)
            bodyChain.SetMoving(currentVelocity.sqrMagnitude > 0.0001f);

        if (currentVelocity.sqrMagnitude > 0.0001f)
            FacingDirection = currentVelocity.normalized;

        if (currentState == State.Wander || currentState == State.Hide)
            lostSightActive = false;

        if (currentState == State.Hide)
            playerSeen = false;

        if (useBounds)
        {
            Vector2 pos = transform.position;
            pos.x = Mathf.Clamp(pos.x, boundsCenter.x - boundsSize.x / 2f, boundsCenter.x + boundsSize.x / 2f);
            pos.y = Mathf.Clamp(pos.y, boundsCenter.y - boundsSize.y / 2f, boundsCenter.y + boundsSize.y / 2f);
            transform.position = pos;
        }
    }

    private void UpdateHideTracking()
    {
        if (playerHideState == null || player == null || backPoint == null)
            return;

        bool hidden = playerHideState.IsHidden;

        if (hidden && !wasPlayerHidden)
        {
            hideBusted = currentState != State.Hide && (CanSeePlayer(true) || BackVision(true));
        }
        else if (!hidden)
        {
            hideBusted = false;
        }

        wasPlayerHidden = hidden;
    }

    private Vector2 ClampDirectionToBend(Vector2 desiredDir)
    {
        if (!limitBodyBend || bodyChain == null || desiredDir.sqrMagnitude < 0.0001f)
            return desiredDir;

        Vector2 neckDir = (Vector2)transform.position - bodyChain.FirstSegmentPos;
        if (neckDir.sqrMagnitude < 0.0001f)
            return desiredDir;

        float neckAngle = Mathf.Atan2(neckDir.y, neckDir.x) * Mathf.Rad2Deg;
        float desiredAngle = Mathf.Atan2(desiredDir.y, desiredDir.x) * Mathf.Rad2Deg;

        float delta = Mathf.DeltaAngle(neckAngle, desiredAngle);
        delta = Mathf.Clamp(delta, -maxBendAngle, maxBendAngle);

        float clampedAngle = (neckAngle + delta) * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(clampedAngle), Mathf.Sin(clampedAngle));
    }

    public void SetState(State newState)
    {
        if (currentState == State.Chase && newState != State.Chase)
            hideBusted = false;

        currentState = newState;
    }

    public void SetBounds(Vector2 center, Vector2 size)
    {
        useBounds = true;
        boundsCenter = center;
        boundsSize = size;
    }

    public void ClearBounds()
    {
        useBounds = false;
    }

    public void InvestigateSoundAt(Vector2 position, float searchRadius, int sourceId = 0)
    {
        InvestigateAt(position, searchRadius, sourceId, PatrolOrigin.Sound);
    }

    private void InvestigateAt(Vector2 position, float searchRadius, int sourceId, PatrolOrigin origin)
    {
        hasPendingInvestigation = true;
        pendingInvestigationCenter = position;
        pendingInvestigationRadius = searchRadius;
        pendingInvestigationSourceId = sourceId;
        pendingInvestigationOrigin = origin;
        SetState(State.Patrol);
    }

    private void RedirectInvestigation(Vector2 newCenter, float newSearchRadius, int sourceId, PatrolOrigin origin)
    {
        newCenter = ConstrainToBounds(newCenter);
        patrolCenter = newCenter;
        effectivePatrolSearchRadius = newSearchRadius;
        patrolOrigin = origin;
        activeInvestigationSourceId = sourceId;
        patrolPointsVisited = 0;
        patrolWaiting = false;
        patrolTarget = newCenter;
        patrolTargetTimer = 0f;
    }

    private void UpdateInvestigationTarget(Vector2 newCenter, float newSearchRadius)
    {
        newCenter = ConstrainToBounds(newCenter);
        patrolCenter = newCenter;
        effectivePatrolSearchRadius = newSearchRadius;
        patrolTarget = newCenter;
        patrolWaiting = false;
        patrolTargetTimer = 0f;
    }

    private void TryTriggerAlienSignal()
    {
        if (!useAlienSignal || player == null)
            return;

        if (Time.time < nextSignalPingTime)
            return;

        nextSignalPingTime = Time.time + signalPingInterval;
        pursuingSignal = true;
        signalPursueEndTime = Time.time + signalPursueDuration;

        Vector2 point = PickSignalPoint();
        InvestigateAt(point, signalMaxDistance, 0, PatrolOrigin.Signal);
    }

    private Vector2 PickSignalPoint()
    {
        float minDist = Mathf.Max(0f, Mathf.Min(signalMinDistance, signalMaxDistance));
        float maxDist = Mathf.Max(signalMaxDistance, minDist);

        float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
        float dist = UnityEngine.Random.Range(minDist, maxDist);
        Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * dist;

        Vector2 point = (Vector2)player.position + offset;
        return useBounds ? ClampToBounds(point) : point;
    }

    private Vector2 ClampToBounds(Vector2 point)
    {
        point.x = Mathf.Clamp(point.x, boundsCenter.x - boundsSize.x / 2f, boundsCenter.x + boundsSize.x / 2f);
        point.y = Mathf.Clamp(point.y, boundsCenter.y - boundsSize.y / 2f, boundsCenter.y + boundsSize.y / 2f);
        return point;
    }

    private Vector2 ConstrainToBounds(Vector2 point)
    {
        return useBounds ? ClampToBounds(point) : point;
    }

    private Vector2 SteerAwayFromBounds(Vector2 dir)
    {
        if (!useBounds || boundsEdgeMargin <= 0f)
            return dir;

        Vector2 pos = transform.position;
        Vector2 half = boundsSize * 0.5f;
        Vector2 rel = pos - boundsCenter;

        float pushX = Mathf.Clamp01((Mathf.Abs(rel.x) - (half.x - boundsEdgeMargin)) / boundsEdgeMargin);
        float pushY = Mathf.Clamp01((Mathf.Abs(rel.y) - (half.y - boundsEdgeMargin)) / boundsEdgeMargin);

        if (pushX > 0f && dir.x * rel.x > 0f) dir.x *= 1f - pushX;
        if (pushY > 0f && dir.y * rel.y > 0f) dir.y *= 1f - pushY;

        if (dir.sqrMagnitude < 0.01f)
            return ((Vector2)boundsCenter - pos).normalized;

        return dir.normalized;
    }

    private bool TryUpdateAlienSignalPatrol()
    {
        if (!pursuingSignal || player == null)
            return false;

        if (Time.time >= signalPursueEndTime)
            return false;

        if (Time.time >= nextSignalPingTime)
        {
            nextSignalPingTime = Time.time + signalPingInterval;
            Vector2 point = PickSignalPoint();
            RedirectInvestigation(point, signalMaxDistance, 0, PatrolOrigin.Signal);
        }

        return true;
    }

    private void EnterState(State state)
    {
        if (state == State.Hide)
        {
            hideCenter = transform.position;

            if (bodyChain != null)
                bodyChain.SetCompression(true, hideCenter, hideCompressionRadius);
        }
        else if (state == State.Patrol)
        {
            if (hasPendingInvestigation)
            {
                patrolCenter = pendingInvestigationCenter;
                effectivePatrolSearchRadius = pendingInvestigationRadius;
                activeInvestigationSourceId = pendingInvestigationSourceId;
                patrolOrigin = pendingInvestigationOrigin;
                hasPendingInvestigation = false;
            }
            else
            {
                patrolCenter = hasLastKnownPos ? lastKnownPlayerPos : (Vector2)transform.position;
                effectivePatrolSearchRadius = patrolSearchRadius;
                activeInvestigationSourceId = 0;
                patrolOrigin = PatrolOrigin.PlayerLastSeen;
            }

            patrolCenter = ConstrainToBounds(patrolCenter);

            patrolPointsVisited = 0;
            patrolWaiting = false;
            patrolTarget = patrolOrigin == PatrolOrigin.Signal ? patrolCenter : PickNewPatrolPoint();
            patrolTargetTimer = 0f;
        }
    }

    private void ExitState(State state)
    {
        if (state == State.Hide)
        {
            if (bodyChain != null)
                bodyChain.SetCompression(false, Vector2.zero, 0f);
        }
    }

    private void UpdateDetection()
    {
        playerSeen = player != null && (CanSeePlayer() || BackVision());

        if (playerSeen)
        {
            lastKnownPlayerPos = player.position;
            hasLastKnownPos = true;
            lastSeenPlayerTime = Time.time;

            if (currentState != State.Chase)
                SetState(State.Chase);
        }
    }

    private bool CanSeePlayer(bool ignoreHide = false)
    {
        if (player == null)
            return false;

        if (!ignoreHide && PlayerEffectivelyHidden)
            return false;

        Vector2 origin = transform.position;
        Vector2 toPlayer = (Vector2)player.position - origin;
        float dist = toPlayer.magnitude;

        if (dist > visionRadius)
            return false;

        if (dist < 0.0001f)
            return true;

        RaycastHit2D hit = Physics2D.Raycast(origin, toPlayer / dist, dist, obstacleMask);
        return hit.collider == null;
    }

    private bool BackVision(bool ignoreHide = false)
    {
        if (!ignoreHide && PlayerEffectivelyHidden)
            return false;

        Vector2 backOrigin = backPoint.position;
        Vector2 toPlayer = (Vector2)player.position - backOrigin;
        float dist = toPlayer.magnitude;

        if (dist > visionRadius)
            return false;

        if (dist < 0.0001f)
            return true;

        RaycastHit2D hit = Physics2D.Raycast(backOrigin, toPlayer / dist, dist, obstacleMask);
        return hit.collider == null;
    }

    private void UpdateWander()
    {
        float t = Time.time * changeDirectionSmoothness;

        float angle = Mathf.PerlinNoise(t, noiseOffsetX) * 360f * Mathf.Deg2Rad;

        Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        direction = SteerAwayFromBounds(direction);
        direction = ClampDirectionToBend(direction);

        currentVelocity = direction * wanderSpeed;
        transform.position = (Vector2)transform.position + currentVelocity * Time.deltaTime;
    }

    private void UpdateChase()
    {
        bool playerIsHidden = PlayerEffectivelyHidden;
        bool visible = !playerIsHidden && (CanSeePlayer() || BackVision());

        if (!hasLastKnownPos)
        {
            currentVelocity = Vector2.zero;
            return;
        }

        if (visible)
        {
            lostSightActive = false;
        }
        else
        {
            if (!visionPriorityOverSound && !playerIsHidden && soundPerception != null &&
                soundPerception.TryConsumeBestSound(out Vector2 soundPos, out float soundRadius, out int soundSourceId))
            {
                currentVelocity = Vector2.zero;
                InvestigateSoundAt(soundPos, soundRadius, soundSourceId);
                return;
            }

            if (playerIsHidden || Time.time - lastSeenPlayerTime >= chaseGiveUpTime)
            {
                currentVelocity = Vector2.zero;
                hasLastKnownPos = false;
                activeInvestigationSourceId = 0;
                SetState(State.Wander);
                return;
            }

            lostSightActive = true;
            lostSightPos = ConstrainToBounds(lastKnownPlayerPos);
        }

        Vector2 toTarget = ConstrainToBounds(lastKnownPlayerPos) - (Vector2)transform.position;
        float dist = toTarget.magnitude;

        if (dist > chaseStopDistance)
        {
            Vector2 dir = toTarget / dist;
            dir = ClampDirectionToBend(dir);

            currentVelocity = dir * chaseSpeed;
            transform.position = (Vector2)transform.position + currentVelocity * Time.deltaTime;
        }
        else
        {
            currentVelocity = Vector2.zero;

            if (!visible)
            {
                if (playerIsHidden)
                    hasLastKnownPos = false;

                SetState(playerIsHidden ? State.Wander : State.Patrol);
            }
        }
    }

    private void UpdatePatrol()
    {
        currentVelocity = Vector2.zero;

        if (patrolWaiting)
        {
            patrolWaitTimer -= Time.deltaTime;
            if (patrolWaitTimer <= 0f)
            {
                if (patrolOrigin == PatrolOrigin.Signal)
                {
                    patrolWaitTimer = patrolWaitTime;
                    return;
                }

                patrolWaiting = false;
                patrolPointsVisited++;

                if (patrolPointsVisited >= patrolPointCount)
                {
                    switch (patrolOrigin)
                    {
                        case PatrolOrigin.Sound:
                            nextInvestigationAllowedTime = Time.time + minWanderTimeBetweenInvestigations;
                            break;
                        case PatrolOrigin.PlayerLastSeen:
                            hasLastKnownPos = false;
                            break;
                    }

                    activeInvestigationSourceId = 0;
                    SetState(State.Wander);
                    return;
                }

                patrolTarget = PickNewPatrolPoint();
                patrolTargetTimer = 0f;
            }
            return;
        }

        Vector2 toTarget = patrolTarget - (Vector2)transform.position;
        float dist = toTarget.magnitude;

        patrolTargetTimer += Time.deltaTime;
        bool timedOut = patrolOrigin != PatrolOrigin.Signal && patrolTargetTimer >= patrolTargetTimeout;

        if (dist > patrolPointArriveDistance && !timedOut)
        {
            Vector2 dir = toTarget / dist;
            dir = ClampDirectionToBend(dir);

            currentVelocity = dir * patrolSpeed;
            transform.position = (Vector2)transform.position + currentVelocity * Time.deltaTime;
        }
        else
        {
            patrolWaiting = true;
            patrolWaitTimer = patrolWaitTime;
        }
    }

    private Vector2 PickNewPatrolPoint()
    {
        Vector2 offset = UnityEngine.Random.insideUnitCircle * effectivePatrolSearchRadius;
        return ConstrainToBounds(patrolCenter + offset);
    }

    private void UpdateHide()
    {
        float breathe = Mathf.Sin(Time.time * hideBreatheSpeed) * hideBreatheAmplitude;
        Vector2 pos = hideCenter + Vector2.up * breathe;

        currentVelocity = (pos - (Vector2)transform.position) / Mathf.Max(Time.deltaTime, 0.0001f);
        transform.position = pos;

        if (bodyChain != null)
            bodyChain.UpdateCompressionCenter(pos);
    }

    private void OnDrawGizmos()
    {
        if (useBounds)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(boundsCenter, boundsSize);
        }

        if (currentState == State.Hide && Application.isPlaying)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(hideCenter, hideCompressionRadius);
        }

        if (drawVisionGizmo)
        {
            Gizmos.color = new Color(1f, 0.5f, 0f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, visionRadius);

            if (backPoint != null)
                Gizmos.DrawWireSphere(backPoint.position, visionRadius);
        }

        if (Application.isPlaying && currentState == State.Patrol)
        {
            Color patrolColor;
            switch (patrolOrigin)
            {
                case PatrolOrigin.Sound:
                    patrolColor = new Color(1f, 0.2f, 0.9f, 0.4f);
                    break;
                case PatrolOrigin.Signal:
                    patrolColor = new Color(0.2f, 0.6f, 1f, 0.4f);
                    break;
                default:
                    patrolColor = new Color(1f, 1f, 0f, 0.4f);
                    break;
            }

            Gizmos.color = patrolColor;
            Gizmos.DrawWireSphere(patrolCenter, effectivePatrolSearchRadius);
            Gizmos.DrawLine(transform.position, patrolCenter);
        }

        bool patrolIsPlayerRelated = currentState == State.Patrol && patrolOrigin == PatrolOrigin.PlayerLastSeen;
        if (Application.isPlaying && hasLastKnownPos && (currentState == State.Chase || patrolIsPlayerRelated))
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(lastKnownPlayerPos, 0.2f);
        }

        if (drawBendGizmo && limitBodyBend && Application.isPlaying && bodyChain != null)
        {
            Vector2 neckDir = (Vector2)transform.position - bodyChain.FirstSegmentPos;
            if (neckDir.sqrMagnitude > 0.0001f)
            {
                float neckAngle = Mathf.Atan2(neckDir.y, neckDir.x) * Mathf.Rad2Deg;
                float len = visionRadius * 0.5f;

                Gizmos.color = Color.green;
                Vector2 pos = transform.position;
                Vector2 dirA = DirFromAngle(neckAngle + maxBendAngle);
                Vector2 dirB = DirFromAngle(neckAngle - maxBendAngle);
                Gizmos.DrawLine(pos, pos + dirA * len);
                Gizmos.DrawLine(pos, pos + dirB * len);
            }
        }
    }

    private static Vector2 DirFromAngle(float degrees)
    {
        float rad = degrees * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
    }
}