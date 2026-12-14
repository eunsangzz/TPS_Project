using UnityEngine;
using UnityEngine.Rendering;

// One bounded set of emitters per scene. Cosmetic variation never advances gameplay RNG.
internal sealed class CombatParticles : MonoBehaviour
{
    private static CombatParticles instance;
    private ParticleSystem plume, glow, smoke, fire, sparks;
    private readonly System.Random variation = new(7221);
    private Light flash;
    private float until;

    internal static CombatParticles Get()
    {
        if (instance == null) instance = new GameObject("Combat particles").AddComponent<CombatParticles>();
        return instance;
    }

    private void Awake()
    {
        plume = Create("muzzle_05", 32);
        glow = Create("star_07", 48);
        smoke = Create("smoke_04", 96, true);
        fire = Create("fire_01", 24);
        sparks = Create(null, 220);
        var lines = sparks.GetComponent<ParticleSystemRenderer>();
        lines.renderMode = ParticleSystemRenderMode.Stretch;
        lines.velocityScale = 0.023f;
        lines.lengthScale = 1.7f;
        var physics = sparks.main;
        physics.gravityModifier = 1.15f;
        flash = gameObject.AddComponent<Light>();
        flash.type = LightType.Point;
        flash.range = 3.4f;
        flash.color = new Color(1, 0.55f, 0.18f);
        flash.enabled = false;
    }

    private ParticleSystem Create(string texture, int limit, bool soft = false)
    {
        var system = new GameObject(texture ?? "Embers").AddComponent<ParticleSystem>();
        system.transform.SetParent(transform, false);
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = limit;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        var emission = system.emission;
        emission.enabled = false;
        var shape = system.shape;
        shape.enabled = false;
        var sizes = system.sizeOverLifetime;
        sizes.enabled = true;
        sizes.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, soft ? 0.35f : 1, 1, soft ? 1 : 0.35f));
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0.82f, 0.23f), new GradientAlphaKey(0, 1) });
        var tint = system.colorOverLifetime;
        tint.enabled = true;
        tint.color = gradient;
        var renderer = system.GetComponent<ParticleSystemRenderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.maxParticleSize = 1;
        renderer.sharedMaterial = new Material(Resources.Load<Shader>("CombatParticles/Particle"));
        if (texture != null) renderer.sharedMaterial.mainTexture = Resources.Load<Texture2D>("CombatParticles/" + texture);
        if (soft) renderer.sharedMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        system.Play();
        return system;
    }

    private float Sample(float a, float b) => Mathf.Lerp(a, b, (float)variation.NextDouble());
    private Vector3 Scatter() => new Vector3(Sample(-1, 1), Sample(-1, 1), Sample(-1, 1)).normalized;

    private static void Emit(ParticleSystem system, Vector3 point, Vector3 velocity, float size,
        float lifetime, Color tint, float angle = 0)
    {
        system.Emit(new ParticleSystem.EmitParams { position = point, velocity = velocity, startSize = size,
            startLifetime = lifetime, startColor = tint, rotation = angle }, 1);
    }

    private static readonly Color Gold = new(1, 0.69f, 0.22f);
    private static readonly Color Dust = new(0.54f, 0.51f, 0.48f, 0.42f);

    internal void Shot(Vector3 origin, Vector3 direction)
    {
        direction = direction.normalized;
        Vector3 point = origin + direction * 0.08f;
        float scale = Sample(0.86f, 1.12f);
        var camera = Camera.main;
        Vector3 projected = camera != null ? camera.transform.InverseTransformDirection(direction) : Vector3.up;
        float angle = Mathf.Atan2(projected.x, projected.y) * Mathf.Rad2Deg;
        Emit(plume, point + direction * 0.22f, direction * 1.2f, scale * 1.15f, 0.095f, Gold, angle);
        Emit(glow, point, direction * 0.7f, scale * 0.83f, 0.078f, Color.white, Sample(0, 90));
        Emit(smoke, point, direction * 0.82f + Vector3.up * 0.65f, 0.56f, 0.33f, Dust, Sample(0, 360));
        for (int i = 0; i < 5; i++)
            Emit(sparks, point, direction * Sample(3, 7) + Scatter() * 2, 0.018f, Sample(0.06f, 0.15f), Gold);
        transform.position = point;
        until = Time.time + 0.065f;
        flash.enabled = true;
        flash.intensity = 2.4f;
    }

    internal void Burst(Vector3 center, Color tint, bool final)
    {
        float scale = final ? 1f : 0.55f;
        Emit(glow, center, Vector3.zero, scale * 5, 0.35f, tint, 20);
        for (int i = 0; i < (final ? 84 : 28); i++)
            Emit(sparks, center, Scatter() * Sample(2, 8) + Vector3.up * 3, Sample(0.027f, 0.066f),
                Sample(0.26f, 0.93f), Color.Lerp(tint, Color.white, Sample(0, 0.55f)));
        if (!final) return;
        for (int i = 0; i < 10; i++)
        {
            Vector3 v = Scatter() * 2 + Vector3.up;
            Emit(fire, center + v * 0.18f, v, Sample(1.5f, 3.4f), Sample(0.42f, 0.8f), i < 4 ? Gold : tint, Sample(0, 360));
            Emit(smoke, center, v, Sample(1.8f, 3.2f), 1.28f, Dust, Sample(0, 360));
        }
    }

    private void Update()
    {
        if (!flash.enabled) return;
        flash.intensity = 2.4f * Mathf.Clamp01((until - Time.time) / 0.065f);
        if (Time.time >= until) flash.enabled = false;
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        foreach (var renderer in GetComponentsInChildren<ParticleSystemRenderer>())
            Destroy(renderer.sharedMaterial);
    }
}
