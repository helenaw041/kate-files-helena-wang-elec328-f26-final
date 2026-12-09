using UnityEngine;
using UnityEngine.Events;

// Drives the Custom/MoltenRock shader through its three states:
//   transparent --(appearStart..appearEnd)--> black rock --(meltStart..meltEnd)--> molten rock
// Times are in seconds after Play (or after calling Restart()).
[ExecuteAlways]
public class MoltenRockController : MonoBehaviour
{
    [Header("Transparent -> Black rock")]
    public float appearStart = 0f;
    public float appearEnd = 2f;
    public AnimationCurve appearEasing = AnimationCurve.EaseInOut(0, 0, 1, 1);

    [Header("Black rock -> Molten")]
    public float meltStart = 5f;
    public float meltEnd = 12f;
    public AnimationCurve meltEasing = AnimationCurve.EaseInOut(0, 0, 1, 1);

    [Header("Events")]
    public UnityEvent onFullyAppeared;
    public UnityEvent onFullyMolten;

    [Header("Edit-mode preview (only when not playing)")]
    [Range(0, 1)] public float previewAppear = 1f;
    [Range(0, 1)] public float previewMelt = 0f;

    [Header("Read only")]
    [Range(0, 1)] public float currentAppear;
    [Range(0, 1)] public float currentMelt;

    Renderer rend;
    MaterialPropertyBlock mpb;
    float timeOrigin;
    bool appearedFired, moltenFired;

    static readonly int AppearId = Shader.PropertyToID("_AppearProgress");
    static readonly int MeltId   = Shader.PropertyToID("_MeltProgress");

    void OnEnable()
    {
        rend = GetComponent<Renderer>();
        Restart();
    }

    /// Play the whole sequence again from the start.
    public void Restart()
    {
        timeOrigin = Time.time;
        appearedFired = false;
        moltenFired = false;
    }

    static float Phase(float t, float start, float end, AnimationCurve curve)
    {
        float linear = (end > start) ? Mathf.InverseLerp(start, end, t) : (t >= start ? 1f : 0f);
        return Mathf.Clamp01(curve.Evaluate(linear));
    }

    void Update()
    {
        if (rend == null) rend = GetComponent<Renderer>();
        if (rend == null) return;
        if (mpb == null) mpb = new MaterialPropertyBlock();

        float appear, melt;
        if (Application.isPlaying)
        {
            float t = Time.time - timeOrigin;
            appear = Phase(t, appearStart, appearEnd, appearEasing);
            melt   = Phase(t, meltStart,   meltEnd,   meltEasing);

            if (!appearedFired && appear >= 1f) { appearedFired = true; onFullyAppeared?.Invoke(); }
            if (!moltenFired   && melt   >= 1f) { moltenFired   = true; onFullyMolten?.Invoke(); }
        }
        else
        {
            appear = previewAppear;
            melt   = previewMelt;
        }

        currentAppear = appear;
        currentMelt = melt;

        rend.GetPropertyBlock(mpb);
        mpb.SetFloat(AppearId, appear);
        mpb.SetFloat(MeltId, melt);
        rend.SetPropertyBlock(mpb);
    }
}
