using UnityEngine;

public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    [Header("SFX Clips — assign in Inspector")]
    [SerializeField] private AudioClip shotClip;
    [SerializeField] private AudioClip reloadClip;
    [SerializeField] private AudioClip hitClip;
    [SerializeField] private AudioClip footstepClip;
    [SerializeField] private AudioClip zoneWarningClip;
    [SerializeField] private AudioClip pickupClip;
    [SerializeField] private AudioClip deathClip;

    [Header("Volume")]
    [Range(0,1)] [SerializeField] private float sfxVolume  = 0.8f;
    [Range(0,1)] [SerializeField] private float stepVolume = 0.4f;

    private AudioSource _src;
    private AudioSource _loopSrc;

    
    private void Awake()
    {
        if (Instance != null) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        _src     = gameObject.AddComponent<AudioSource>();
        _loopSrc = gameObject.AddComponent<AudioSource>();
        _loopSrc.loop = true;

        // CI builds ship without audio assets — synthesize the essentials.
        if (shotClip == null)        shotClip        = SynthShot();
        if (reloadClip == null)      reloadClip      = SynthReload();
        if (hitClip == null)         hitClip         = SynthHit();
        if (footstepClip == null)    footstepClip    = SynthFootstep();
        if (pickupClip == null)      pickupClip      = SynthPickup();
        if (zoneWarningClip == null) zoneWarningClip = SynthZone();
        if (deathClip == null)       deathClip       = SynthDeath();
    }

    // ---------------- Procedural SFX (mono, 44.1 kHz) ----------------
    private static AudioClip MakeClip(string name, float duration, System.Func<int, float> sample)
    {
        int n = Mathf.Max(1, (int)(duration * 44100));
        var data = new float[n];
        for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(sample(i), -1f, 1f);
        var clip = AudioClip.Create(name, n, 1, 44100, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static float Noise(int i, int seed)
    {
        uint x = (uint)(i * 374761393 + seed * 668265263);
        x = (x ^ (x >> 13)) * 1274126177u;
        return ((x ^ (x >> 16)) & 0xFFFF) / 32768f - 1f;
    }

    private static AudioClip SynthShot() => MakeClip("shot", 0.22f, i =>
    {
        float t = i / 44100f;
        float env = Mathf.Exp(-t * 26f);
        return (Noise(i, 1) * 0.9f + Mathf.Sin(2 * Mathf.PI * 90f * t) * 0.6f) * env * 0.9f;
    });

    private static AudioClip SynthReload() => MakeClip("reload", 0.14f, i =>
    {
        float t = i / 44100f;
        float env = Mathf.Exp(-t * 40f);
        return (Mathf.Sin(2 * Mathf.PI * 620f * t) * 0.7f + Noise(i, 2) * 0.5f) * env;
    });

    private static AudioClip SynthHit() => MakeClip("hit", 0.09f, i =>
        Mathf.Sin(2 * Mathf.PI * 1320f * (i / 44100f)) * Mathf.Exp(-(i / 44100f) * 55f) * 0.8f);

    private static AudioClip SynthFootstep() => MakeClip("step", 0.07f, i =>
        Noise(i, 3) * Mathf.Exp(-(i / 44100f) * 60f) * 0.7f);

    private static AudioClip SynthPickup() => MakeClip("pickup", 0.16f, i =>
    {
        float t = i / 44100f;
        return Mathf.Sin(2 * Mathf.PI * (500f + 700f * (t / 0.16f)) * t) * Mathf.Exp(-t * 18f) * 0.7f;
    });

    private static AudioClip SynthZone() => MakeClip("zone", 0.7f, i =>
    {
        float t = i / 44100f;
        float ph = t % 0.35f;
        float f = ph < 0.175f ? 880f : 660f;
        float env = ph < 0.16f ? Mathf.Exp(-ph * 6f) * 0.85f + 0.15f : 0.02f;
        return Mathf.Sin(2 * Mathf.PI * f * t) * env * 0.5f;
    });

    private static AudioClip SynthDeath() => MakeClip("death", 0.5f, i =>
    {
        float t = i / 44100f;
        float f = Mathf.Lerp(420f, 90f, t / 0.5f);
        return (Mathf.Sin(2 * Mathf.PI * f * t) * 0.8f + Noise(i, 4) * 0.25f) * Mathf.Exp(-t * 6f);
    });

    
    public void PlayShot()         => Play(shotClip,         sfxVolume);
    public void PlayReload()       => Play(reloadClip,       sfxVolume);
    public void PlayHit()          => Play(hitClip,          sfxVolume);
    public void PlayFootstep()     => Play(footstepClip,     stepVolume);
    public void PlayPickup()       => Play(pickupClip,       sfxVolume);
    public void PlayDeath()        => Play(deathClip,        sfxVolume);

    public void StartZoneWarning()
    {
        if (zoneWarningClip == null || (_loopSrc.isPlaying && _loopSrc.clip == zoneWarningClip)) return;
        _loopSrc.clip = zoneWarningClip;
        _loopSrc.volume = sfxVolume;
        _loopSrc.Play();
    }

    public void StopZoneWarning()
    {
        if (_loopSrc.isPlaying) _loopSrc.Stop();
    }

    private void Play(AudioClip clip, float volume)
    {
        if (clip == null || _src == null) return;
        _src.PlayOneShot(clip, volume);
    }
}