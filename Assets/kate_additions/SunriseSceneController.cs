using UnityEngine;
using UnityEngine.Events;

// Drives Custom/SunriseScene. All times are seconds after Play (or Restart()).
//   1. Sunrise        black -> morning, backlit mountains appear
//   2. Pan Down       view pans down to the blue ground
//   3. To Transparent quad fades out, the live scene (cracks, acorns...) shows through
//   4. Back To Blue   quad fades back in over the live scene, showing the blue ground
//   5. Pan Up         view pans back up to the mountains
//   6. Sunset         morning -> night, sun sinks behind the mountains
//   7. To Black       everything fades to black
// In Edit mode, drag "Preview Time" to scrub the whole sequence.
[ExecuteAlways]
public class SunriseSceneController : MonoBehaviour
{
    [System.Serializable]
    public class Phase
    {
        public float start;
        public float end;
        public AnimationCurve easing = AnimationCurve.EaseInOut(0, 0, 1, 1);
        public UnityEvent onFinished;
        [HideInInspector] public bool fired;

        public Phase(float s, float e) { start = s; end = e; }

        public float Evaluate(float t)
        {
            float linear = (end > start) ? Mathf.InverseLerp(start, end, t) : (t >= start ? 1f : 0f);
            return Mathf.Clamp01(easing.Evaluate(linear));
        }
    }

    [Header("Timing (seconds)")]
    public Phase sunrise       = new Phase(0f, 10f);
    public Phase panDown       = new Phase(12f, 18f);
    public Phase toTransparent = new Phase(20f, 23f);
    public Phase backToBlue    = new Phase(57f, 60f);
    public Phase panUp         = new Phase(61f, 67f);
    public Phase sunset        = new Phase(68f, 78f);
    public Phase toBlack       = new Phase(80f, 83f);

    [Header("Fit quad to the User camera's view (optional)")]
    [Tooltip("Keeps the quad exactly filling the User camera's view")]
    public bool fitToCamera = false;
    public Camera userCamera;
    [Tooltip("Distance in front of the camera. Must be beyond the camera's Near clip plane and in front of everything else.")]
    public float fitDistance = 0.5f;

    [Header("Playback")]
    public bool playOnStart = true;

    [Header("Edit-mode preview")]
    [Tooltip("Scrub through the sequence (seconds) without pressing Play")]
    [Min(0)] public float previewTime = 0f;

    [Header("Read only")]
    public float currentTime;
    [Range(0, 1)] public float sunValue, panValue, fadeValue, blackValue;

    Renderer rend;
    MaterialPropertyBlock mpb;
    float timeOrigin;
    bool playing;

    static readonly int SunriseId = Shader.PropertyToID("_Sunrise");
    static readonly int PanId     = Shader.PropertyToID("_Pan");
    static readonly int FadeId    = Shader.PropertyToID("_Fade");
    static readonly int BlackId   = Shader.PropertyToID("_Black");
    static readonly int AspectId  = Shader.PropertyToID("_Aspect");

    Phase[] All => new[] { sunrise, panDown, toTransparent, backToBlue, panUp, sunset, toBlack };

    void OnEnable()
    {
        rend = GetComponent<Renderer>();
        if (Application.isPlaying && playOnStart) Restart();
    }

    /// Start (or restart) the sequence from time 0.
    public void Restart()
    {
        timeOrigin = Time.time;
        playing = true;
        foreach (var p in All) p.fired = false;
    }

    void LateUpdate()
    {
        if (rend == null) rend = GetComponent<Renderer>();
        if (rend == null) return;
        if (mpb == null) mpb = new MaterialPropertyBlock();

        if (fitToCamera && userCamera != null) FitToCamera();

        float t;
        if (Application.isPlaying) t = playing ? Time.time - timeOrigin : 0f;
        else t = previewTime;
        currentTime = t;

        sunValue   = sunrise.Evaluate(t)       * (1f - sunset.Evaluate(t));
        panValue   = panDown.Evaluate(t)       * (1f - panUp.Evaluate(t));
        fadeValue  = toTransparent.Evaluate(t) * (1f - backToBlue.Evaluate(t));
        blackValue = toBlack.Evaluate(t);

        if (Application.isPlaying && playing)
            foreach (var p in All)
                if (!p.fired && t >= p.end) { p.fired = true; p.onFinished?.Invoke(); }

        Vector3 sc = transform.lossyScale;
        float aspect = Mathf.Abs(sc.y) > 1e-5f ? Mathf.Abs(sc.x / sc.y) : 1f;

        rend.GetPropertyBlock(mpb);
        mpb.SetFloat(SunriseId, sunValue);
        mpb.SetFloat(PanId, panValue);
        mpb.SetFloat(FadeId, fadeValue);
        mpb.SetFloat(BlackId, blackValue);
        mpb.SetFloat(AspectId, aspect);
        rend.SetPropertyBlock(mpb);
    }

    // Places and scales the quad so it exactly fills the User camera's view
    void FitToCamera()
    {
        Transform cam = userCamera.transform;
        float d = Mathf.Max(fitDistance, userCamera.nearClipPlane + 0.01f);
        float h = 2f * d * Mathf.Tan(userCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float w = h * userCamera.aspect;

        transform.SetPositionAndRotation(cam.position + cam.forward * d, cam.rotation);

        Vector3 parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
        transform.localScale = new Vector3(w / parentScale.x, h / parentScale.y, 1f / parentScale.z);
    }
}