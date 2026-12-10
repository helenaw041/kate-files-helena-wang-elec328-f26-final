using System;
using UnityEngine;

// Attach to an empty GameObject. Uses the squirrel's existing sequence clock.
[DefaultExecutionOrder(1000)]
public class ShowcaseAudioController : MonoBehaviour
{
    [Serializable]
    public class Cue
    {
        [HideInInspector] public string label;
        public AudioClip clip;
        [Min(0)] public float start;
        [Min(0)] public float stop;
        [Range(0, 1)] public float volume = 0.5f;
        [HideInInspector] public bool repeat;
        [HideInInspector] public bool fade;
        [NonSerialized] public AudioSource source;
        [NonSerialized] public bool active;
        public Cue(string name, float gain, bool loop = false, bool fadeOut = false)
        { label = name; volume = gain; repeat = loop; fade = fadeOut; }
    }

    public SquirrelMovementController squirrel;
    public Cue winterWind = new Cue("Winter wind", .35f, true);
    public Cue acornTap = new Cue("Acorn tap", .8f);
    public Cue iceCracking = new Cue("Ice cracking", .7f, true);
    public Cue surprise = new Cue("Surprise", .8f);
    public Cue rumbling = new Cue("Rumbling", .55f, true);
    public Cue fallingWhistle = new Cue("Falling whistle", .8f);
    public Cue fireCrackling = new Cue("Fire crackling", .4f, true);
    public Cue landingImpact = new Cue("Landing impact", .8f);
    public Cue magicalChime = new Cue("Magical chime", .8f);
    public Cue swimming = new Cue("Swimming", .4f, true);
    public Cue backgroundMusic = new Cue("Background music", .25f, true, true);
    [Header("Ending sounds (optional)")]
    public Cue endingChoir = new Cue("Ending choir", .45f);
    public Cue victoryFanfare = new Cue("Victory fanfare", .75f);
    public Cue endingChime = new Cue("Ending chime", .45f, false, true);
    Cue[] cues;
    float previousTime = -1;
    bool warned;

    void Awake()
    {
        cues = new[] { winterWind, acornTap, iceCracking, surprise, rumbling,
            fallingWhistle, fireCrackling, landingImpact, magicalChime, swimming, backgroundMusic,
            endingChoir, victoryFanfare, endingChime };
        foreach (Cue cue in cues)
        {
            if (cue == null) continue;
            cue.source = gameObject.AddComponent<AudioSource>();
            cue.source.playOnAwake = false;
            cue.source.spatialBlend = 0;
            cue.source.loop = cue.repeat;
        }
    }

    void LateUpdate()
    {
        if (!squirrel)
        {
            StopAll();
            if (!warned) { Debug.LogWarning("Showcase Audio: assign the squirrel controller in the Inspector.", this); warned = true; }
            return;
        }
        float duration = squirrel.TotalDuration;
        if (duration <= 0) { StopAll(); return; }
        float t = Mathf.Repeat(squirrel.Elapsed, duration);
        bool reset = previousTime < 0 || t < previousTime - .0001f;
        bool paused = !squirrel.IsPlaying;
        foreach (Cue cue in cues)
        {
            if (cue == null || !cue.source) continue;
            AudioSource a = cue.source;
            float end = Mathf.Min(cue.stop, duration);
            float offset = t - cue.start;
            bool inWindow = cue.clip && cue.clip.length > 0 && offset >= 0 && t < end;
            bool shouldPlay = inWindow && (cue.repeat || offset < cue.clip.length);
            if (!shouldPlay || reset || a.clip != cue.clip)
            {
                a.Stop(); cue.active = false;
            }
            if (!shouldPlay) continue;
            a.volume = Mathf.Clamp01(cue.volume) * (cue.fade ? Mathf.Clamp01((end - t) / Mathf.Min(3f, end - cue.start)) : 1f);
            if (paused) { if (cue.active) a.Pause(); continue; }
            if (!cue.active)
            {
                a.clip = cue.clip;
                a.loop = cue.repeat;
                a.time = cue.repeat ? Mathf.Repeat(offset, cue.clip.length) : offset;
                a.Play(); cue.active = true;
            }
            else if (!a.isPlaying) a.UnPause();
        }
        previousTime = t;
    }

    void StopAll()
    {
        if (cues == null) return;
        foreach (Cue cue in cues)
            if (cue != null && cue.source) { cue.source.Stop(); cue.active = false; }
        previousTime = -1;
    }
    void OnDisable() { StopAll(); }

    // Optional: right-click component header to populate suggested windows from current animation.
    [ContextMenu("Set suggested timings from squirrel")]
    void SuggestedTimings()
    {
        if (!squirrel) { Debug.LogWarning("Assign squirrel first.", this); return; }
        float a = squirrel.AcornPlacedTime, f = squirrel.FallStartTime;
        float l = squirrel.LandingTime, s = squirrel.SwimEndTime, d = squirrel.TotalDuration;
        Set(winterWind, 0, f); Set(acornTap, a, a + 1);
        Set(iceCracking, a, f); Set(surprise, a + .5f, a + 2);
        Set(rumbling, Mathf.Max(a, f - 2), f); Set(fallingWhistle, f, l);
        Set(fireCrackling, f, l); Set(landingImpact, l, l + 1);
        Set(magicalChime, l + .5f, l + 3); Set(swimming, l, s);
        Set(backgroundMusic, 0, d);
        // Optional defaults: choir near the end of swimming, then victory and blackout.
        Set(endingChoir, Mathf.Max(l, s - 3f), s);
        Set(victoryFanfare, s, Mathf.Min(d, s + (d - s) * .7f));
        Set(endingChime, s + (d - s) * .7f, d);
    }
    static void Set(Cue cue, float start, float stop) { cue.start = start; cue.stop = stop; }
}
