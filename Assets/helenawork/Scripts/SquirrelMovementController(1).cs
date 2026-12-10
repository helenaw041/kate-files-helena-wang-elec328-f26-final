using UnityEngine;

// Attach to the character (or a movement root with the character as a child).
// Waypoints supply positions only; their rotations are not copied.
public class SquirrelMovementController : MonoBehaviour
{
    [Header("Waypoints (drag from Hierarchy)")]
    [Tooltip("Optional earlier starting waypoint. If unassigned, the original sequence is unchanged.")]
    public Transform initialWaypoint;
    public Transform startPoint;
    public Transform acornPlacement;
    public Transform crackOpening;
    public Transform fallStart;
    public Transform fallMiddle;
    public Transform fallEnd;
    public Transform[] swimPoints;

    [Header("Optional intermediate waypoints (in travel order)")]
    public Transform[] approachPoints;
    public Transform[] walkPoints;
    public Transform[] enterCrackPoints;

    [Header("Optional acorn")]
    public GameObject acorn;
    public Transform acornRestPoint; // Optional exact resting position on ice.
    public Vector3 heldAcornLocalOffset = new Vector3(0.05f, 0.02f, 0f);
    public Transform acornGrip;

    [Header("Durations (seconds) - short prototype defaults")]
    [Tooltip("Seconds to stay at the Initial Waypoint (or Start Point if unassigned) before moving each loop.")]
    [Min(0f)] public float initialHoldDuration = 0f;
    [Tooltip("Travel time from Initial Waypoint to Start Point. Ignored if Initial Waypoint is unassigned.")]
    [Min(0.01f)] public float initialMoveDuration = 1f;
    [Min(0.01f)] public float approachDuration = 1f;
    [Min(0.01f)] public float placeDuration = 1f;
    [Min(0.01f)] public float walkDuration = 3f;
    [Min(0.01f)] public float enterCrackDuration = 0.5f;
    [Min(0.01f)] public float fallDuration = 1.5f;
    [Min(0.01f)] public float swimDuration = 6f;
    [Min(0.01f)] public float endHoldDuration = 2f;
    [Header("Character Orientation")]
    public Vector3 fallingEulerOffset = new Vector3(0, 0, 90);
    public Vector3 swimmingEulerOffset = new Vector3(0, 0, 0);
    public float swimRotationDuration = 0.5f;
    [Header("Swimming Scale")]
    [Range(0.1f, 1f)]
    public float swimScale = 0.5f;
    public float swimScaleDuration = 0.5f;

    private Vector3 initialScale;
    [Header("Motion")]
    public float swimBobAmplitude = 0.01f;
    public float swimBobFrequency = 2f;
    public float fallTurns = 1f;
    public Vector3 tumbleLocalAxis = Vector3.forward;
    [Header("Playback")]
    public bool playOnStart = true;
    public bool loop = true;
    [Tooltip("Set false when driving Evaluate from an external Timeline/controller.")]
    public bool automaticPlayback = true;
    [SerializeField] private float elapsed;
    [SerializeField] private string currentPhase;
    public float Elapsed => elapsed;
    public string CurrentPhase => currentPhase;
    public float InitialMoveStartTime => Mathf.Max(0f, initialHoldDuration);
    public float ApproachStartTime => InitialMoveStartTime + (initialWaypoint ? D(initialMoveDuration) : 0f);
    public float AcornPlacedTime => ApproachStartTime + D(approachDuration) + D(placeDuration);
    public float FallStartTime => AcornPlacedTime + D(walkDuration) + D(enterCrackDuration);
    public float LandingTime => FallStartTime + D(fallDuration);
    public float SwimEndTime => LandingTime + D(swimDuration);
    public float TotalDuration => SwimEndTime + D(endHoldDuration);
    public bool IsPlaying { get; private set; }
    private Quaternion initialRotation;
    private Quaternion acornRotation;
    private bool initialized;
    private static float D(float value) => Mathf.Max(0.01f, value);
    private static float Smooth(float t) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));

    // Travel along the polyline at distance-based speed, with easing only
    // at the beginning and end of the entire phase (not at each waypoint).
    // Empty arrays and unassigned optional elements are ignored.
    private static Vector3 SamplePath(Transform start, Transform[] points, Transform end, float progress)
    {
        Vector3 previous = start.position;
        float length = 0f;
        if (points != null)
            foreach (Transform point in points)
            {
                if (!point) continue;
                length += Vector3.Distance(previous, point.position);
                previous = point.position;
            }
        length += Vector3.Distance(previous, end.position);
        if (length <= 0.000001f) return end.position;
        float remaining = Mathf.Clamp01(progress) * length;
        previous = start.position;
        if (points != null)
            foreach (Transform point in points)
            {
                if (!point) continue;
                float segment = Vector3.Distance(previous, point.position);
                if (segment > 0.000001f && remaining <= segment)
                    return Vector3.Lerp(previous, point.position, remaining / segment);
                remaining -= segment;
                previous = point.position;
            }
        float last = Vector3.Distance(previous, end.position);
        return last > 0.000001f ? Vector3.Lerp(previous, end.position, remaining / last) : end.position;
    }

    private void Start()
    {
        if (!Initialize()) { enabled = false; return; }
        Evaluate(0f);
        IsPlaying = playOnStart;
    }

    private bool Initialize()
    {
        if (initialized) return true;
        if (!startPoint || !acornPlacement || !crackOpening || !fallStart || !fallEnd ||
            swimPoints == null || swimPoints.Length == 0)
        {
            Debug.LogError("Squirrel controller: assign all required waypoints and at least one swim point.", this);
            return false;
        }
        foreach (Transform point in swimPoints)
            if (!point) { Debug.LogError("Squirrel controller: a swim point is missing.", this); return false; }
        if (acorn && (acorn.transform == transform || acorn.transform.IsChildOf(transform)))
        {
            Debug.LogError("Squirrel controller: acorn must be a separate object, not a child of the moving character.", this);
            return false;
        }
        initialRotation = transform.rotation;
        initialScale = transform.localScale;
        if (acorn) acornRotation = acorn.transform.rotation;
        initialized = true;
        return true;
    }

    private void Update()
    {
        if (!automaticPlayback || !IsPlaying) return;
        float t = elapsed + Time.deltaTime;
        if (t >= TotalDuration)
        {
            if (loop) t = Mathf.Repeat(t, TotalDuration);
            else { t = TotalDuration; IsPlaying = false; }
        }
        Evaluate(t);
    }

    public void RestartSequence()
    {
        Evaluate(0f);
        IsPlaying = initialized;
    }
    public void PauseSequence() { IsPlaying = false; }
    public void ResumeSequence() { if (initialized) IsPlaying = true; }

    // Deterministic sampling: can also be called by a future master controller.
    public void Evaluate(float seconds)
    {
        if (!Initialize()) return;
        elapsed = Mathf.Clamp(seconds, 0f, TotalDuration);
        float t = elapsed;
        Vector3 p;
        Quaternion rotation = initialRotation;
        float approachEnd = ApproachStartTime + D(approachDuration);
        float walkEnd = AcornPlacedTime + D(walkDuration);
        if (t < InitialMoveStartTime)
        {
            currentPhase = "Initial hold";
            p = initialWaypoint ? initialWaypoint.position : startPoint.position;
        }
        else if (initialWaypoint && t < ApproachStartTime)
        {
            currentPhase = "Move to start point";
            p = Vector3.Lerp(initialWaypoint.position, startPoint.position,
                Smooth((t - InitialMoveStartTime) / D(initialMoveDuration)));
        }
        else if (t < approachEnd)
        {
            currentPhase = "Approach acorn";
            p = SamplePath(startPoint, approachPoints, acornPlacement,
                Smooth((t - ApproachStartTime) / D(approachDuration)));
        }
        else if (t < AcornPlacedTime)
        {
            currentPhase = "Place acorn";
            p = acornPlacement.position;
        }
        else if (t < walkEnd)
        {
            currentPhase = "Walk uphill";
            p = SamplePath(acornPlacement, walkPoints, crackOpening, Smooth((t - AcornPlacedTime) / D(walkDuration)));
        }
        else if (t < FallStartTime)
        {
            currentPhase = "Enter crack";

            float u = Smooth((t - walkEnd) / D(enterCrackDuration));

            p = SamplePath(crackOpening, enterCrackPoints, fallStart, u);

            rotation = Quaternion.Slerp(
                initialRotation,
                initialRotation * Quaternion.Euler(fallingEulerOffset),
                u
            );
        }
        else if (t < LandingTime)
        {
            currentPhase = "Fall";
            float u = Mathf.Clamp01((t - FallStartTime) / D(fallDuration));
            float progress = u * u;
            if (fallMiddle)
            {
                float a = Vector3.Distance(fallStart.position, fallMiddle.position);
                float b = Vector3.Distance(fallMiddle.position, fallEnd.position);
                float split = a / Mathf.Max(a + b, 0.00001f);
                if (split <= 0.00001f || split >= 0.99999f)
                    p = Vector3.Lerp(fallStart.position, fallEnd.position, progress);
                else if (progress < split)
                    p = Vector3.Lerp(fallStart.position, fallMiddle.position, progress / split);
                else p = Vector3.Lerp(fallMiddle.position, fallEnd.position, (progress - split) / (1f - split));
            }
            else p = Vector3.Lerp(fallStart.position, fallEnd.position, progress);
            rotation = initialRotation * Quaternion.Euler(fallingEulerOffset);
        }
        else if (t < SwimEndTime)
        {
            currentPhase = "Swim";
            float rotProgress = Smooth(
                (t - LandingTime) / D(swimRotationDuration)
            );

            rotation = Quaternion.Slerp(
                initialRotation * Quaternion.Euler(fallingEulerOffset),
                initialRotation * Quaternion.Euler(swimmingEulerOffset),
                rotProgress
            );
            float u = Mathf.Clamp01((t - LandingTime) / D(swimDuration));
            float segment = u * swimPoints.Length;
            int i = Mathf.Min(Mathf.FloorToInt(segment), swimPoints.Length - 1);
            Vector3 from = i == 0 ? fallEnd.position : swimPoints[i - 1].position;
            p = Vector3.Lerp(from, swimPoints[i].position, Smooth(segment - i));
            float envelope = Mathf.Sin(Mathf.PI * u);
            p += Vector3.up * (swimBobAmplitude * envelope * Mathf.Sin(2f * Mathf.PI * swimBobFrequency * (t - LandingTime)));
        }
        else
        {
            currentPhase = "End hold / reset";
            p = swimPoints[swimPoints.Length - 1].position;
        }
        transform.SetPositionAndRotation(p, rotation);
        float shrinkStart = LandingTime - swimScaleDuration;

        float scaleProgress = Mathf.Clamp01(
            (t - shrinkStart) / D(swimScaleDuration)
        );

        transform.localScale = Vector3.Lerp(
            initialScale,
            initialScale * swimScale,
            Smooth(scaleProgress)
        );
        if (acorn)
        {
            Vector3 rest = acornRestPoint
                ? acornRestPoint.position
                : acornPlacement.position;

            Vector3 grip = acornGrip
                ? acornGrip.position
                : transform.TransformPoint(heldAcornLocalOffset);

            acorn.SetActive(true);

            if (t < approachEnd)
            {
                acorn.transform.position = grip;
            }
            else if (t < AcornPlacedTime)
            {
                float u = Smooth(
                    (t - approachEnd) / D(placeDuration)
                );

                acorn.transform.position =
                    Vector3.Lerp(grip, rest, u);
            }
            else
            {
                acorn.transform.position = rest;
            }

            acorn.transform.rotation = acornRotation;
        }
    }
}
