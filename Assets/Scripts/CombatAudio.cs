using UnityEngine;

public class CombatAudio : MonoBehaviour
{
    private static CombatAudio instance;
    private AudioClip pistolClip, reloadClip, whizClip, impactClip;
    private AudioSource uiSource;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoInit()
    {
        if (instance != null) return;
        var go = new GameObject("CombatAudioSystem");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<CombatAudio>();
    }

    void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;

        uiSource = gameObject.AddComponent<AudioSource>();
        uiSource.spatialBlend = 0f;

        pistolClip = GenerateGunshotClip(0.24f, 185f, 55f, 18f, 0.85f);
        reloadClip = GenerateReloadClip(0.22f);
        whizClip = GenerateNearMissClip(0.26f);
        impactClip = GenerateImpactClip(0.12f);
    }

    public static void PlayPistolShot(Vector3 position, float volume = 0.85f)
    {
        if (!instance) AutoInit();
        PlaySpatialClip(instance.pistolClip, position, volume, Random.Range(0.94f, 1.06f), 45f);
    }

    public static void PlayReload()
    {
        if (!instance) AutoInit();
        instance.uiSource.pitch = Random.Range(0.96f, 1.04f);
        instance.uiSource.PlayOneShot(instance.reloadClip, 0.65f);
    }

    public static void PlayNearMiss(Vector3 passPosition, float closeness01)
    {
        if (!instance) AutoInit();
        float vol = Mathf.Lerp(0.4f, 1.0f, closeness01);
        float pitch = Mathf.Lerp(0.88f, 1.22f, closeness01);
        PlaySpatialClip(instance.whizClip, passPosition, vol, pitch, 18f);
    }

    public static void PlayImpact(Vector3 position, bool flesh)
    {
        if (!instance) AutoInit();
        PlaySpatialClip(instance.impactClip, position, flesh ? 0.55f : 0.4f, flesh ? Random.Range(0.75f, 0.9f) : Random.Range(1.1f, 1.35f), 25f);
    }

    private static void PlaySpatialClip(AudioClip clip, Vector3 pos, float volume, float pitch, float maxDist)
    {
        if (!clip) return;
        var go = new GameObject("TempAudio");
        go.transform.position = pos;
        var src = go.AddComponent<AudioSource>();
        src.clip = clip;
        src.volume = volume;
        src.pitch = pitch;
        src.spatialBlend = 1f;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 2f;
        src.maxDistance = maxDist;
        src.Play();
        Destroy(go, clip.length / Mathf.Max(pitch, 0.1f) + 0.05f);
    }

    private AudioClip GenerateGunshotClip(float duration, float startFreq, float endFreq, float decay, float punch)
    {
        int sampleRate = 44100;
        int samples = Mathf.CeilToInt(sampleRate * duration);
        float[] data = new float[samples];
        var rng = new System.Random(18500);

        float phase = 0f;
        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / sampleRate;
            float env = Mathf.Exp(-decay * t);
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            float crack = Mathf.Exp(-65f * t) * noise * 1.4f;
            float freq = Mathf.Lerp(endFreq, startFreq, Mathf.Exp(-28f * t));
            phase += 2f * Mathf.PI * freq / sampleRate;
            float thump = Mathf.Sin(phase) * Mathf.Exp(-18f * t) * punch;
            float raw = (noise * 0.72f + thump + crack) * env;
            data[i] = Mathf.Clamp((float)System.Math.Tanh(raw * 1.6f), -1f, 1f);
        }

        var clip = AudioClip.Create("PistolShot", samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private AudioClip GenerateNearMissClip(float duration)
    {
        int sampleRate = 44100;
        int samples = Mathf.CeilToInt(sampleRate * duration);
        float[] data = new float[samples];
        var rng = new System.Random(777);

        float phase = 0f;
        float lp = 0f;
        for (int i = 0; i < samples; i++)
        {
            float norm = (float)i / samples;
            float dopplerEnv = Mathf.Sin(norm * Mathf.PI);
            float crack = Mathf.Exp(-140f * Mathf.Abs(norm - 0.42f)) * 1.35f;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp = Mathf.Lerp(lp, noise, 0.25f);
            float whizFreq = Mathf.Lerp(1650f, 520f, norm);
            phase += 2f * Mathf.PI * whizFreq / sampleRate;
            float whistle = Mathf.Sin(phase) * 0.35f * dopplerEnv;
            float sample = (lp * 0.65f * dopplerEnv + whistle + noise * crack);
            data[i] = Mathf.Clamp((float)System.Math.Tanh(sample * 1.5f), -1f, 1f);
        }

        var clip = AudioClip.Create("BulletNearMiss", samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private AudioClip GenerateReloadClip(float duration)
    {
        int sampleRate = 44100;
        int samples = Mathf.CeilToInt(sampleRate * duration);
        float[] data = new float[samples];
        var rng = new System.Random(313);

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / sampleRate;
            float click1 = Mathf.Exp(-95f * Mathf.Abs(t - 0.03f));
            float click2 = Mathf.Exp(-85f * Mathf.Abs(t - 0.14f));
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            float tone = Mathf.Sin(2f * Mathf.PI * 1200f * t) * 0.4f;
            data[i] = Mathf.Clamp((noise * 0.7f + tone) * (click1 + click2), -1f, 1f);
        }

        var clip = AudioClip.Create("ReloadClick", samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private AudioClip GenerateImpactClip(float duration)
    {
        int sampleRate = 44100;
        int samples = Mathf.CeilToInt(sampleRate * duration);
        float[] data = new float[samples];
        var rng = new System.Random(909);

        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / sampleRate;
            float env = Mathf.Exp(-42f * t);
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            float thud = Mathf.Sin(2f * Mathf.PI * 110f * t) * 0.6f;
            data[i] = Mathf.Clamp((noise * 0.65f + thud) * env, -1f, 1f);
        }

        var clip = AudioClip.Create("BulletImpact", samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
