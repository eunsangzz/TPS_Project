using UnityEngine;

// Scene lighting is borrowed only for the lifetime of the isolated final wave.
public sealed class WardenCourtEffects : MonoBehaviour
{
    internal static WardenCourtEffects Current { get; private set; }
    public int Phase { get; private set; } = 1;
    public Vector3 BossPosition { get; private set; } = WardenArena.BossSpawn;

    private Light sun, pulse;
    private Light[] lamps;
    private Color sunlight, lampColor;
    private float brightness, lampPower, exposure, transition;
    private float ambientPower;
    private Material skybox, skyCopy;
    private Color fromSun, fromLamp;
    private float fromBrightness, fromPower, night, fromNight;
    private AudioSource audioSource;
    private AudioClip rumble;
    private bool ending, detonated;

    private void Awake()
    {
        Current = this;
        lamps = GetComponentsInChildren<Light>();
        lampColor = lamps[0].color;
        lampPower = lamps[0].intensity;
        foreach (var light in FindObjectsByType<Light>())
            if (light.type == LightType.Directional && light.enabled) { sun = light; break; }
        if (sun != null) { sunlight = sun.color; brightness = sun.intensity; }
        ambientPower = RenderSettings.ambientIntensity;
        skybox = RenderSettings.skybox;
        if (skybox != null && skybox.HasProperty("_Exposure"))
        {
            skyCopy = new Material(skybox);
            exposure = skybox.GetFloat("_Exposure");
            RenderSettings.skybox = skyCopy;
        }
        pulse = new GameObject("Court pulse").AddComponent<Light>();
        pulse.transform.SetParent(transform, false);
        pulse.type = LightType.Point;
        pulse.range = 9;
        pulse.enabled = false;
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0;
        rumble = MakeRumble();
    }

    internal void Observe(SpecialEnemy boss)
    {
        BossPosition = boss.transform.position;
        if (ending || boss.State.Phase <= Phase) return;
        Phase = boss.State.Phase;
        BeginTransition();
        Color color = Phase == 2 ? new Color(0.17f, 0.81f, 1) : new Color(1, 0.23f, 0.06f);
        Pulse(BossPosition + Vector3.up * 1.6f, color, false);
    }

    private void BeginTransition()
    {
        fromNight = night;
        fromLamp = lamps[0].color;
        fromPower = lamps[0].intensity;
        if (sun != null) { fromSun = sun.color; fromBrightness = sun.intensity; }
        transition = Time.time;
    }

    private void Pulse(Vector3 point, Color color, bool final)
    {
        pulse.transform.position = point;
        pulse.color = color;
        pulse.intensity = final ? 26 : 13;
        pulse.enabled = true;
        CombatParticles.Get().Burst(point, color, final);
        audioSource.pitch = final ? 0.8f : Phase == 2 ? 1.35f : 1.08f;
        audioSource.PlayOneShot(rumble, final ? 0.78f : 0.46f);
    }

    internal void Defeat()
    {
        ending = true;
        BeginTransition();
        Pulse(BossPosition + Vector3.up * 1.65f, new Color(0.3f, 0.81f, 1), false);
    }

    internal void FinishBurst()
    {
        if (detonated) return;
        detonated = true;
        Pulse(BossPosition + Vector3.up * 0.8f, new Color(1, 0.36f, 0.08f), true);
    }

    private void Update()
    {
        if (pulse.enabled)
        {
            pulse.intensity *= Mathf.Exp(-6 * Time.deltaTime);
            if (pulse.intensity < 0.06f) pulse.enabled = false;
        }
        if (Phase == 1 && !ending) return;
        if (Time.time - transition > 1.6f && !ending && night >= 1) return;
        float t = Mathf.SmoothStep(0, 1, (Time.time - transition) / (ending ? 1.6f : 1.05f));
        bool blue = Phase == 2;
        night = Mathf.Lerp(fromNight, ending ? 0 : 1, t);
        if (sun != null)
        {
            Color hue = blue ? new Color(0.44f, 0.59f, 1) : new Color(1, 0.32f, 0.22f);
            sun.color = Color.Lerp(fromSun, ending ? sunlight : hue, t);
            sun.intensity = Mathf.Lerp(fromBrightness, brightness * (ending ? 1 : 0.82f), t);
        }
        Color lantern = blue ? new Color(0.10f, 0.77f, 1) : new Color(1, 0.16f, 0.04f);
        foreach (var lamp in lamps)
        {
            lamp.color = Color.Lerp(fromLamp, ending ? lampColor : lantern, t);
            lamp.intensity = Mathf.Lerp(fromPower, ending ? lampPower : 10, t);
            lamp.range = 6 + 3 * night;
        }
        if (skyCopy != null) skyCopy.SetFloat("_Exposure", exposure * (1 - 0.76f * night));
        RenderSettings.ambientIntensity = ambientPower * (1 - 0.38f * night);
        if (ending && t >= 1) RestoreLighting();
    }

    private static AudioClip MakeRumble()
    {
        const int rate = 24000;
        float[] samples = new float[rate];
        var noise = new System.Random(57);
        float bass = 0, hiss = 0;
        for (int i = 0; i < rate; i++)
        {
            float t = (float)i / rate;
            bass += 2 * Mathf.PI * (48 + 130 * Mathf.Exp(-18 * t)) / rate;
            hiss = 0.84f * hiss + 0.16f * (float)(2 * noise.NextDouble() - 1);
            samples[i] = (0.57f * Mathf.Sin(bass) + 0.75f * hiss) * Mathf.Exp(-4.8f * t) * Mathf.Min(t * 180, 1) * (1 - t);
        }
        var clip = AudioClip.Create("Court resonance", rate, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private void RestoreLighting()
    {
        if (sun != null) { sun.color = sunlight; sun.intensity = brightness; }
        RenderSettings.ambientIntensity = ambientPower;
        if (skyCopy != null && RenderSettings.skybox == skyCopy) RenderSettings.skybox = skybox;
        enabled = false;
    }

    private void OnDestroy()
    {
        if (Current == this)
        {
            Current = null;
            if (enabled && gameObject.scene == UnityEngine.SceneManagement.SceneManager.GetActiveScene()) RestoreLighting();
        }
        if (skyCopy != null) Destroy(skyCopy);
        if (rumble != null) Destroy(rumble);
    }
}
