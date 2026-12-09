using UnityEngine;
using UnityEngine.Events;

// Drives the Custom/IceCrack shader:
//  1. cracks spread from the middle of this object between startTime and endTime
//  2. a hole opens at a fixed offset from that middle (default: 2.3 m left, 1.8 m up),
//     automatically once the crack arrives, and fires onHoleOpen (e.g. drop the squirrel).
[ExecuteAlways]
public class IceCrackController : MonoBehaviour
{
    public enum OffsetSpace { World, ObjectAxes }

    [Header("Crack origin = middle of this object")]
    [Tooltip("Optional nudge from the middle, in metres (world axes)")]
    public Vector3 originNudge = Vector3.zero;

    [Header("Hole position = origin + offset (metres)")]
    [Tooltip("X = right (negative = left), Y = up, Z = forward")]
    public Vector3 holeOffset = new Vector3(-2.3f, 1.8f, 0f);
    [Tooltip("World: left/up are the scene's -X/+Y.  ObjectAxes: left/up follow this object's own rotation.")]
    public OffsetSpace offsetSpace = OffsetSpace.World;

    [Header("Crack timing (seconds after Play or Restart)")]
    public float startTime = 1f;
    public float endTime = 8f;
    public AnimationCurve easing = AnimationCurve.EaseInOut(0, 0, 1, 1);

    [Header("Hole timing")]
    [Tooltip("Open the hole once the crack front reaches it (plus Hole Delay). Off = open at Hole Start Time.")]
    public bool openWhenCrackArrives = true;
    public float holeDelay = 0.5f;
    public float holeStartTime = 6f;
    public float holeOpenDuration = 1.5f;
    public AnimationCurve holeEasing = AnimationCurve.EaseInOut(0, 0, 1, 1);

    [Header("Event (e.g. make the squirrel fall)")]
    [Range(0, 1)] public float eventAtHoleProgress = 0.6f;
    public UnityEvent onHoleOpen;

    [Header("Edit-mode preview (only when not playing)")]
    [Range(0, 1)] public float previewCrack = 0f;
    [Range(0, 1)] public float previewHole = 0f;

    [Header("Read only")]
    public Vector3 usedOrigin;
    public Vector3 usedHole;
    [Range(0, 1)] public float currentCrack;
    [Range(0, 1)] public float currentHole;
    [Range(0, 1)] public float crackProgressWhenItReachesHole;

    Renderer rend;
    MaterialPropertyBlock mpb;
    float timeOrigin;
    float holeOpenAt = -1f;
    bool eventFired;

    static readonly int CrackProgressId = Shader.PropertyToID("_CrackProgress");
    static readonly int HoleProgressId  = Shader.PropertyToID("_HoleProgress");
    static readonly int CrackOriginId   = Shader.PropertyToID("_CrackOrigin");
    static readonly int HoleCenterId    = Shader.PropertyToID("_HoleCenter");
    static readonly int MaxRadiusId     = Shader.PropertyToID("_MaxRadius");

    void OnEnable()
    {
        rend = GetComponent<Renderer>();
        Restart();
    }

    /// Play the whole sequence again from the start.
    public void Restart()
    {
        timeOrigin = Time.time;
        holeOpenAt = -1f;
        eventFired = false;
    }

    void ComputePoints(Renderer r, out Vector3 origin, out Vector3 hole)
    {
        origin = r.bounds.center + originNudge;

        Vector3 offset = offsetSpace == OffsetSpace.World
            ? holeOffset
            : transform.right * holeOffset.x + transform.up * holeOffset.y + transform.forward * holeOffset.z;

        hole = origin + offset;
    }

    void Update()
    {
        if (rend == null) rend = GetComponent<Renderer>();
        if (rend == null) return;
        if (mpb == null) mpb = new MaterialPropertyBlock();

        ComputePoints(rend, out Vector3 A, out Vector3 H);
        usedOrigin = A;
        usedHole = H;

        // How far the crack has to travel: origin to the farthest corner of the object
        Bounds b = rend.bounds;
        float maxRadius = 0.001f;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = b.center + Vector3.Scale(b.extents,
                new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            maxRadius = Mathf.Max(maxRadius, Vector3.Distance(A, corner));
        }

        // Crack progress at which the main cracks are fully formed at the hole
        float edgeNoise = 0.15f;
        Material m = rend.sharedMaterial;
        if (m != null && m.HasProperty("_EdgeNoise")) edgeNoise = m.GetFloat("_EdgeNoise");
        crackProgressWhenItReachesHole =
            Mathf.Clamp01((Vector3.Distance(A, H) / maxRadius + 0.15f) / (1f + edgeNoise + 0.15f));

        float crack, hole;
        if (Application.isPlaying)
        {
            float t = Time.time - timeOrigin;

            float linear = (endTime > startTime) ? Mathf.InverseLerp(startTime, endTime, t)
                                                 : (t >= startTime ? 1f : 0f);
            crack = easing.Evaluate(linear);

            if (openWhenCrackArrives)
            {
                if (holeOpenAt < 0f && crack >= crackProgressWhenItReachesHole)
                    holeOpenAt = t + holeDelay;
            }
            else
            {
                holeOpenAt = holeStartTime;
            }

            hole = holeOpenAt < 0f ? 0f
                 : holeEasing.Evaluate(Mathf.Clamp01((t - holeOpenAt) / Mathf.Max(holeOpenDuration, 0.01f)));

            if (!eventFired && hole > 0f && hole >= eventAtHoleProgress)
            {
                eventFired = true;
                onHoleOpen?.Invoke();
            }
        }
        else
        {
            crack = previewCrack;
            hole = previewHole;
        }

        currentCrack = crack;
        currentHole = hole;

        rend.GetPropertyBlock(mpb);
        mpb.SetFloat(CrackProgressId, crack);
        mpb.SetFloat(HoleProgressId, hole);
        mpb.SetVector(CrackOriginId, A);
        mpb.SetVector(HoleCenterId, H);
        mpb.SetFloat(MaxRadiusId, maxRadius);
        rend.SetPropertyBlock(mpb);
    }

    // Shows the origin (yellow) and hole size (cyan) in the Scene view when selected
    void OnDrawGizmosSelected()
    {
        Renderer r = GetComponent<Renderer>();
        if (r == null) return;

        ComputePoints(r, out Vector3 a, out Vector3 h);

        float holeRadius = 0.5f;
        if (r.sharedMaterial != null && r.sharedMaterial.HasProperty("_HoleRadius"))
            holeRadius = r.sharedMaterial.GetFloat("_HoleRadius");

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(a, 0.15f);
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(h, holeRadius);
        Gizmos.DrawLine(a, h);
    }
}
