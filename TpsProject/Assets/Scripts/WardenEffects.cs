using System;
using UnityEngine;
using UnityEngine.Rendering;

// All emitters are reused for the lifetime of one Warden. Nothing in this class
// participates in targeting, random encounter selection or damage calculation.
internal sealed class WardenEffects
{
    private static readonly Color Hot = new(1f, 0.48f, 0.08f);
    private static readonly Color Ice = new(0.12f, 0.88f, 1f);
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private readonly Transform body;
    private readonly AudioSource audio;
    private readonly AudioClip clang, fracture;
    private readonly System.Random random = new(902);
    private readonly ParticleSystem sparks;
    private readonly TrailRenderer trail;
    private readonly LineRenderer shock;
    private readonly SkinnedMeshRenderer[] armor;
    private readonly MaterialPropertyBlock[] original;
    private readonly Color[] baseColors;
    private readonly MaterialPropertyBlock tint = new();
    private readonly WardenMotion motion;
    private readonly Vector3[] arc = new Vector3[41];
    private float hitTime = -1, flashTime = -1, impactTime = -1, lastSound = -1;
    private bool flashing, slam, leap;
    private int waveBand;
    private Vector3 center, forward;
    private Color flash;
    internal float HitAge => Time.time - hitTime;

    internal WardenEffects(Transform body, Transform rig, WardenMotion motion, Material material, AudioSource audio)
    {
        this.body = body;
        this.motion = motion;
        this.audio = audio;
        clang = StrikeSound(false);
        fracture = StrikeSound(true);
        armor = body.GetComponentsInChildren<SkinnedMeshRenderer>();
        original = new MaterialPropertyBlock[armor.Length];
        baseColors = new Color[armor.Length];
        for (int i = 0; i < armor.Length; i++)
        {
            original[i] = new MaterialPropertyBlock();
            armor[i].GetPropertyBlock(original[i]);
            var surface = armor[i].sharedMaterial;
            baseColors[i] = original[i].HasColor(BaseColor) ? original[i].GetColor(BaseColor) :
                surface && surface.HasProperty(BaseColor) ? surface.GetColor(BaseColor) : Color.white;
        }

        var emitter = new GameObject("Warden sparks");
        emitter.transform.SetParent(rig, false);
        sparks = emitter.AddComponent<ParticleSystem>();
        sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = sparks.main;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.maxParticles = 200;
        main.gravityModifier = 1.7f;
        var emission = sparks.emission;
        emission.enabled = false;
        var shape = sparks.shape;
        shape.enabled = false;
        var scale = sparks.sizeOverLifetime;
        scale.enabled = true;
        scale.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 1, 1, 0));
        var renderer = emitter.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.029f;
        renderer.lengthScale = 1.6f;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        sparks.Play();

        trail = new GameObject("Warden slash").AddComponent<TrailRenderer>();
        trail.transform.SetParent(rig, false);
        trail.sharedMaterial = material;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.emitting = false;
        trail.time = 0.14f;
        trail.minVertexDistance = 0.04f;
        trail.startWidth = 0.28f;
        trail.endWidth = 0;
        trail.startColor = new Color(1, 0.95f, 0.65f, 0.94f);
        trail.endColor = new Color(1, 0.19f, 0.04f, 0);
        shock = new GameObject("Warden impact").AddComponent<LineRenderer>();
        shock.transform.SetParent(rig, false);
        shock.sharedMaterial = material;
        shock.shadowCastingMode = ShadowCastingMode.Off;
        shock.useWorldSpace = true;
        shock.positionCount = arc.Length;
        shock.enabled = false;
    }

    internal void Hit(Vector3 point, Vector3 direction, float amount, bool exposed)
    {
        // One response per frame even if multiple pellets land together.
        if (HitAge < 0.025f) return;
        hitTime = Time.time;
        float force = Mathf.Lerp(0.36f, 1f, Mathf.InverseLerp(5, 50, amount));
        motion?.Hit(point, direction, force * (exposed ? 1.25f : 1f));
        Color color = exposed ? Ice : Hot;
        // Rapid hits still spark, but do not pulse the whole silhouette on every shot.
        if (Time.time - flashTime >= 0.36f)
        {
            flashTime = Time.time;
            flash = color;
        }
        Burst(point, -direction.normalized, color, exposed ? 25 : 10 + (int)(7 * force));
        if (Time.time - lastSound >= 0.075f)
        {
            lastSound = Time.time;
            audio.PlayOneShot(exposed ? fracture : clang, 0.42f + 0.4f * force);
        }
    }

    private void Burst(Vector3 origin, Vector3 normal, Color color, int count)
    {
        float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
        for (int i = 0; i < count; i++)
        {
            float a = Range(0, Mathf.PI * 2);
            Vector3 radial = new(Mathf.Cos(a), Range(-0.45f, 1.35f), Mathf.Sin(a));
            Vector3 velocity = (radial + normal * 0.85f).normalized * Range(2.8f, 7.2f);
            var particle = new ParticleSystem.EmitParams
            {
                position = origin + velocity * 0.018f,
                velocity = velocity,
                startSize = Range(0.022f, 0.065f),
                startLifetime = Range(0.12f, 0.38f),
                startColor = Color.Lerp(color, Color.white, i % 3 == 0 ? 0.9f : Range(0f, 0.4f))
            };
            sparks.Emit(particle, 1);
        }
    }

    internal void Update(SpecialEnemyState state, SpecialMove previous, float t)
    {
        float ageOfFlash = Time.time - flashTime;
        if (ageOfFlash < 0.15f)
        {
            float strength = 1 - ageOfFlash / 0.15f;
            for (int i = 0; i < armor.Length; i++)
            {
                if (!armor[i]) continue;
                tint.SetColor(BaseColor, Color.Lerp(baseColors[i], flash * 1.7f + Color.white * 0.45f, strength * 0.86f));
                armor[i].SetPropertyBlock(tint);
            }
            flashing = true;
        }
        else if (flashing) RestoreColors();

        if (motion != null && motion.Hand)
        {
            bool swing = (state.Move == SpecialMove.Sweep && t > 0.64f) || (state.Move == SpecialMove.Slam && t > 0.71f)
                || (state.Move == SpecialMove.Spin && t >= SpecialEnemy.SpinWindup)
                || (state.Move == SpecialMove.Leap && t >= 0.82f);
            trail.transform.position = motion.Hand.position + motion.Hand.right * 1.23f;
            if (swing && !trail.emitting) trail.Clear();
            trail.emitting = swing;
        }
        if (previous != state.Move)
        {
            if (state.Move == SpecialMove.Stagger)
                Burst(body.position + Vector3.up * 1.9f, Vector3.up, Ice, 30);
            if (state.Move == SpecialMove.Summon)
                Burst(body.position + Vector3.up * 2, Vector3.up, new Color(0.8f, 0.18f, 1), 22);
            if ((previous == SpecialMove.Slam || previous == SpecialMove.Sweep || previous == SpecialMove.Leap) &&
                (state.Move == SpecialMove.Recover || state.Move == SpecialMove.Stagger))
            {
                impactTime = Time.time;
                leap = previous == SpecialMove.Leap;
                slam = previous == SpecialMove.Slam || leap;
                center = state.Origin;
                forward = state.Forward;
                if (leap) CombatParticles.Get().Burst(center + Vector3.up * 0.3f, Hot, false);
                else if (slam) Burst(center + forward * 1.25f + Vector3.up * 0.34f, Vector3.up, Hot, 44);
            }
        }
        if (state.Move == SpecialMove.Shockwave)
        {
            if (previous != state.Move) waveBand = 0;
            float front = Mathf.InverseLerp(SpecialEnemy.WaveWindup, 1, t);
            if (front > 0)
            {
                // A bright leading edge and short-lived sparks make the ring visible edge-on.
                float radiusNow = front * SpecialEnemy.WaveRadius;
                Color edge = new(1, 0.87f, 1, 0.9f);
                DrawFront(state, radiusNow, 0.52f, 0, 360, edge);
                int band = Mathf.FloorToInt(radiusNow * 3);
                if (band != waveBand)
                {
                    waveBand = band;
                    for (int i = 0; i < 12; i++)
                    {
                        Vector3 outward = Quaternion.AngleAxis(i * 30 + band * 13, Vector3.up) * state.Forward;
                        sparks.Emit(new ParticleSystem.EmitParams
                        {
                            position = state.Origin + outward * radiusNow + Vector3.up * 0.14f,
                            velocity = outward * 6 + Vector3.up * (2 + i % 3), startLifetime = 0.14f,
                            startColor = edge, startSize = 0.026f
                        }, 1);
                    }
                }
                return;
            }
        }
        if (state.Move == SpecialMove.Spin && t > SpecialEnemy.SpinWindup)
        {
            float spin = Mathf.InverseLerp(SpecialEnemy.SpinWindup, 1, t);
            DrawFront(state, SpecialEnemy.SpinRadius, 1.18f, 90 - 360 * spin,
                Mathf.Min(360 * spin, 74), Hot);
            return;
        }
        float age = (Time.time - impactTime) / (slam ? 0.34f : 0.2f);
        shock.enabled = age < 1;
        if (!shock.enabled) return;
        float radius = (leap ? SpecialEnemy.LeapRadius : slam ? SpecialEnemy.SlamRange : SpecialEnemy.SweepRange) *
            Mathf.Lerp(0.28f, 1f, 1 - (1 - age) * (1 - age));
        Vector3 origin = center + Vector3.up * (slam ? 0.18f : 1.15f);
        float angle = slam ? 360f : SpecialEnemy.SweepAngle;
        for (int i = 0; i < arc.Length; i++)
            arc[i] = origin + Quaternion.AngleAxis(angle * (i / (arc.Length - 1f) - 0.5f), Vector3.up) * forward * radius;
        shock.SetPositions(arc);
        Color rim = Color.Lerp(Color.white, Hot, Mathf.Min(1, age * 3));
        rim.a = 1 - age;
        shock.startColor = shock.endColor = rim;
        shock.widthMultiplier = (1 - age) * 0.18f;
    }

    private void DrawFront(SpecialEnemyState state, float radius, float height, float start, float span, Color color)
    {
        shock.enabled = true;
        Vector3 origin = state.Origin + Vector3.up * height;
        for (int i = 0; i < arc.Length; i++)
            arc[i] = origin + Quaternion.AngleAxis(start + span * i / (arc.Length - 1), Vector3.up) * state.Forward * radius;
        shock.SetPositions(arc);
        shock.widthMultiplier = span == 360 ? 0.09f : 0.19f;
        shock.startColor = color;
        if (span != 360) color.a = 0;
        shock.endColor = color;
    }

    private void RestoreColors()
    {
        for (int i = 0; i < armor.Length; i++)
            if (armor[i]) armor[i].SetPropertyBlock(original[i].isEmpty ? null : original[i]);
        flashing = false;
    }

    private static AudioClip StrikeSound(bool exposed)
    {
        const int rate = 22050;
        var data = new float[exposed ? 5600 : 3000];
        uint noise = 1543;
        for (int i = 0; i < data.Length; i++)
        {
            float seconds = i / (float)rate;
            float phase = seconds * (2f * Mathf.PI) * (exposed ? 630f : 315f);
            noise = unchecked(noise * 1664525u + 1013904223u);
            float transient = ((noise >> 16) / 32768f - 1f) * Mathf.Exp(-110f * seconds);
            float ring = 0.44f * Mathf.Sin(phase) + 0.22f * Mathf.Sin(phase * 2.73f);
            data[i] = (0.56f * transient + ring) * Mathf.Exp(-5f * i / data.Length);
        }
        var clip = AudioClip.Create(exposed ? "Warden fracture" : "Warden armor", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    internal void BreakArmor()
    {
        // The result UI freezes scaled time immediately after a kill.
        sparks.transform.SetParent(null, true);
        var main = sparks.main;
        main.useUnscaledTime = true;
        main.stopAction = ParticleSystemStopAction.Destroy;
        Burst(body.position + Vector3.up * 1.6f, Vector3.up, Hot, 56);
        Burst(body.position + Vector3.up * 2.2f, body.forward, Ice, 28);
        sparks.Stop(false, ParticleSystemStopBehavior.StopEmitting);
    }

    internal void Dispose()
    {
        if (flashing) RestoreColors();
        UnityEngine.Object.Destroy(clang);
        UnityEngine.Object.Destroy(fracture);
    }
}
