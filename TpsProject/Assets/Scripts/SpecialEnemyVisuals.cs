using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Presentation only. No colliders participate in combat and no visual owns a timer.
internal sealed class SpecialEnemyVisuals
{
    private static readonly Color Amber = new(1f, 0.47f, 0.055f);
    private static readonly Color Red = new(1f, 0.15f, 0.07f);
    private static readonly Color Cyan = new(0.08f, 0.72f, 1f);
    private static readonly Color Green = new(0.05f, 1f, 0.56f);
    private static readonly Color Purple = new(0.84f, 0.34f, 1f);
    private static readonly Color Graphite = new(0.045f, 0.075f, 0.12f);

    private readonly WardenMotion motion;
    private readonly WardenEffects effects;
    private readonly Image damageTrail;
    private float trailFraction = 1f;
    private readonly SpecialEnemy owner;
    private readonly EnemyHealth health;
    private readonly Transform body, rig;
    private readonly LineRenderer perimeter, progress;
    private readonly AudioSource audio;
    private readonly AudioSource music;
    private readonly AudioClip theme;
    private readonly Canvas canvas;
    private readonly RectTransform safe;
    private readonly Image fill, cast;
    private readonly TextMeshProUGUI phase, message, hp;
    private readonly GameObject shield;
    private SpecialMove previous;
    private bool released;
    private byte lastPhase = 1;
    private int lastHP = -1;
    private static AudioClip rise, impact, chime;
    private static int active;

    internal SpecialEnemyVisuals(SpecialEnemy special, EnemyHealth target)
    {
        active++;
        owner = special;
        health = target;
        body = special.transform;
        rig = new GameObject("SpecialEffects").transform;
        rig.SetParent(body, false);

        var material = Resources.Load<Material>("BulletTracer");
        perimeter = Line("Boundary", material);
        progress = Line("Timing", material);
        audio = rig.gameObject.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.spatialBlend = 1f;
        audio.dopplerLevel = 0f;
        audio.minDistance = 5f;
        audio.maxDistance = 30f;
        audio.rolloffMode = AudioRolloffMode.Linear;
        audio.volume = 0.55f;

        // Broken silhouettes are readable even in monochrome and at a distance.
        if (special.Role == EncounterRole.Defender)
        {
            shield = new GameObject("Barrier");
            shield.transform.SetParent(rig, false);
            for (int i = -2; i <= 2; i++)
            {
                var plate = new GameObject("Segment").transform;
                plate.SetParent(shield.transform, false);
                plate.localRotation = Quaternion.Euler(0f, i * 22f, 0f);
                float height = 1.15f - 0.1f * Mathf.Abs(i);
                Part(plate, new Vector3(0f, 0.96f, 0.56f), new Vector3(0.2f, height, 0.06f), Graphite);
                Part(plate, new Vector3(0f, 0.96f, 0.6f), new Vector3(0.045f, height - 0.08f, 0.02f), Cyan);
            }
        }
        else if (special.Role == EncounterRole.Support)
        {
            Part(rig, new Vector3(0f, 1.38f, -0.28f), new Vector3(0.54f, 0.61f, 0.24f), Graphite);
            Part(rig, new Vector3(0f, 2.13f, 0f), new Vector3(0.38f, 0.11f, 0.11f), Green);
            Part(rig, new Vector3(0f, 2.13f, 0f), new Vector3(0.11f, 0.38f, 0.11f), Green);
        }
        else
        {
            bool boss = special.Role == EncounterRole.Boss;
            var shoulder = Resources.Load<GameObject>("KenneyShoulder")?.GetComponentInChildren<MeshFilter>()?.sharedMesh;
            for (int side = -1; side <= 1; side += 2)
            {
                Part(rig, new Vector3(side * 0.37f, 1.55f, 0f), Vector3.one * 0.4f, Graphite, side * -20f, shoulder);
                Part(rig, new Vector3(side * 0.35f, 1.495f, 0f), new Vector3(0.39f, 0.035f, 0.53f), boss ? Red : Amber, side * -20f);
                Part(rig, new Vector3(side * 0.38f, 1.75f, -0.19f), new Vector3(0.08f, boss ? 0.68f : 0.4f, 0.16f),
                    boss ? Red : Amber, side * -28f);
                if (boss) Part(rig, new Vector3(side * 0.18f, 1.88f, -0.22f), new Vector3(0.08f, 0.72f, 0.12f), Amber, side * -12f);
            }
        }

        if (owner.Role != EncounterRole.Boss) return;
        var animator = body.GetComponentInChildren<Animator>();
        if (animator != null && animator.isHuman)
            motion = new WardenMotion(animator, rig);
        effects = new WardenEffects(body, rig, motion, material, audio);
        music = rig.gameObject.AddComponent<AudioSource>();
        music.playOnAwake = false;
        music.spatialBlend = 0f;
        music.loop = true;
        music.volume = 0.22f;
        theme = BossTheme();
        music.clip = theme;
        music.Play();
        canvas = CombatHUDStyle.CreateCanvas("BossHUD", out safe);
        var panel = CombatHUDStyle.Image("Boss", safe, new Vector2(0.5f, 1f), new Vector2(0, -169),
            new Vector2(692, 62), CombatHUDStyle.Panel).transform;
        phase = CombatHUDStyle.Text("Phase", panel, new Vector2(-222, 11), new Vector2(210, 28), 20);
        phase.alignment = TextAlignmentOptions.MidlineLeft;
        message = CombatHUDStyle.Text("Attack", panel, new Vector2(16, 11), new Vector2(260, 28), 20);
        hp = CombatHUDStyle.Text("Health", panel, new Vector2(240, 11), new Vector2(174, 28), 20);
        hp.alignment = TextAlignmentOptions.MidlineRight;
        var track = CombatHUDStyle.Image("Track", panel, Vector2.one * 0.5f, new Vector2(0, -11), new Vector2(656, 12), Graphite);
        damageTrail = Bar(track.transform, "Recent damage", 12, 0);
        damageTrail.color = new Color(1, 0.8f, 0.4f);
        fill = Bar(track.transform, "Remaining", 12, 0);
        cast = Bar(track.transform, "Cast", 3, -11);
        for (int i = 1; i <= 2; i++)
            CombatHUDStyle.Image("Threshold", track.transform, new Vector2(i * 0.25f, 0.5f), Vector2.zero, new Vector2(4, 12), Graphite);
    }

    private static Image Bar(Transform panel, string name, float height, float y)
    {
        Image image = CombatHUDStyle.Image(name, panel, new Vector2(0, 0.5f), new Vector2(0, y), new Vector2(0, height), Red);
        image.rectTransform.pivot = new Vector2(0f, 0.5f);
        return image;
    }

    private static void Part(Transform parent, Vector3 position, Vector3 scale, Color color, float tilt = 0f, Mesh mesh = null)
    {
        var plate = EnemyAI.CreateWeaponPart("Armor", parent, position, scale, color, color == Graphite ? Color.black : color * 1.8f);
        if (mesh != null) plate.GetComponent<MeshFilter>().sharedMesh = mesh;
        plate.transform.localRotation = Quaternion.Euler(0f, 0f, tilt);
    }

    private LineRenderer Line(string name, Material material)
    {
        var line = new GameObject(name).AddComponent<LineRenderer>();
        line.transform.SetParent(rig, false);
        line.sharedMaterial = material;
        line.useWorldSpace = true;
        line.numCornerVertices = 3;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.enabled = false;
        return line;
    }

    internal void Hit(Vector3 point, Vector3 direction, float damage, bool exposed) =>
        effects?.Hit(point, direction, damage, exposed);

    internal void RestorePose() => motion?.Restore();

    internal void Refresh(SpecialEnemyState state, float remaining, EnemyHealth ally)
    {
        float elapsed = state.Duration <= 0f ? 0f : Mathf.Clamp01(1f - remaining / state.Duration);
        motion?.Animate(state, elapsed);
        effects?.Update(state, previous, elapsed);
        bool changed = previous != state.Move;
        Color color = state.Move switch
        {
            SpecialMove.Stagger => Cyan,
            SpecialMove.Heal => Green,
            SpecialMove.Summon => Purple,
            SpecialMove.Leap => Amber,
            SpecialMove.Shockwave => Purple,
            SpecialMove.Warning => Amber,
            _ => Red
        };
        if (changed) released = false;
        if (changed || state.Phase != lastPhase) PlayCue(state);
        if (!released && ((state.Move == SpecialMove.Shockwave && elapsed >= SpecialEnemy.WaveWindup) ||
                         (state.Move == SpecialMove.Spin && elapsed >= SpecialEnemy.SpinWindup)))
        {
            released = true;
            if (impact == null) impact = Tone("Impact", 165, 36, 0.42f);
            audio.PlayOneShot(impact);
            if (state.Move == SpecialMove.Shockwave)
                CombatParticles.Get().Burst(state.Origin + Vector3.up * 0.34f, Purple, false);
        }
        if (canvas != null)
        {
            canvas.enabled = state.Move != SpecialMove.Arrival;
            RefreshBoss(state, color, elapsed);
        }
        if (shield != null && shield.activeSelf != (state.Shield > 0f)) shield.SetActive(state.Shield > 0f);
        previous = state.Move;
        lastPhase = state.Phase;
        Vector3 center = body.position + Vector3.up * 0.12f;
        Vector3 origin = state.Origin + Vector3.up * 0.12f;
        float width = 0.085f + 0.055f * elapsed;
        switch (state.Move)
        {
            case SpecialMove.Warning:
            case SpecialMove.Dash:
                Vector3 right = Vector3.Cross(Vector3.up, state.Forward) * owner.DashRadius;
                Vector3 end = origin + state.Forward * SpecialEnemy.DashRange;
                Style(perimeter, color, width, 4, true);
                perimeter.SetPosition(0, origin - right);
                perimeter.SetPosition(1, origin + right);
                perimeter.SetPosition(2, end + right);
                perimeter.SetPosition(3, end - right);
                Vector3 arrow = Vector3.Lerp(origin, end, elapsed);
                Style(progress, Color.white, 0.14f, 3, false);
                progress.SetPosition(0, arrow - right);
                progress.SetPosition(1, arrow + state.Forward * 0.55f);
                progress.SetPosition(2, arrow + right);
                break;
            case SpecialMove.Leap:
                Arc(perimeter, origin, state.Forward, SpecialEnemy.LeapRadius, 360, Red, width);
                Arc(progress, origin, state.Forward, SpecialEnemy.LeapRadius * (1 - elapsed), 360, Amber, 0.16f);
                break;
            case SpecialMove.Spin:
                Arc(perimeter, origin, state.Forward, SpecialEnemy.SpinRadius, 360, Red, width);
                if (elapsed < SpecialEnemy.SpinWindup)
                    Arc(progress, origin, state.Forward, SpecialEnemy.SpinRadius * elapsed / SpecialEnemy.SpinWindup,
                        360, Amber, 0.1f);
                else
                {
                    float spin = Mathf.InverseLerp(SpecialEnemy.SpinWindup, 1, elapsed);
                    Vector3 blade = Quaternion.AngleAxis(90 - 360 * spin, Vector3.up) * state.Forward;
                    Style(progress, Amber, 0.21f, 2, false);
                    progress.SetPosition(0, origin);
                    progress.SetPosition(1, origin + blade * SpecialEnemy.SpinRadius);
                }
                break;
            case SpecialMove.Shockwave:
                Arc(perimeter, origin, state.Forward, SpecialEnemy.WaveRadius, 360, Purple, 0.085f);
                if (elapsed < SpecialEnemy.WaveWindup)
                    Arc(progress, origin, state.Forward, Mathf.Lerp(2.8f, 0.38f, elapsed / SpecialEnemy.WaveWindup),
                        360, Purple, 0.18f);
                else
                    Arc(progress, origin + Vector3.up * 0.13f, state.Forward,
                        SpecialEnemy.WaveRadius * Mathf.InverseLerp(SpecialEnemy.WaveWindup, 1, elapsed),
                        360, new Color(1, 0.55f, 1), 2 * SpecialEnemy.WaveHalfWidth);
                break;
            case SpecialMove.Sweep:
            case SpecialMove.Slam:
                bool sweep = state.Move == SpecialMove.Sweep;
                float radius = sweep ? SpecialEnemy.SweepRange : SpecialEnemy.SlamRange;
                float angle = sweep ? SpecialEnemy.SweepAngle : 360f;
                Arc(perimeter, origin, state.Forward, radius, angle, color, width);
                Arc(progress, origin, state.Forward, radius * elapsed, angle, Amber, 0.08f);
                break;
            case SpecialMove.Summon:
            case SpecialMove.Stagger:
                Arc(perimeter, center, body.forward, 1.15f, 360f, color, width);
                Arc(progress, center + Vector3.up * (state.Move == SpecialMove.Summon ? elapsed * 2.6f : 2.1f * body.lossyScale.y),
                    body.forward, 0.52f, 360f * (1f - elapsed), color, 0.065f);
                break;
            case SpecialMove.Heal when ally != null && !ally.IsDead:
                Vector3 target = ally.transform.position;
                Style(perimeter, Green, width, 2, false);
                perimeter.SetPosition(0, center + Vector3.up * 1.15f);
                perimeter.SetPosition(1, target + Vector3.up);
                Arc(progress, target + Vector3.up * 0.12f, body.forward, 0.9f, elapsed * 360f, Green, 0.09f);
                break;
            default:
                perimeter.enabled = false;
                progress.enabled = false;
                break;
        }
    }

    private static void Style(LineRenderer line, Color color, float width, int count, bool loop)
    {
        line.enabled = true;
        line.startColor = line.endColor = color;
        line.widthMultiplier = width;
        line.positionCount = count;
        line.loop = loop;
    }

    private static void Arc(LineRenderer line, Vector3 origin, Vector3 forward, float radius, float angle, Color color, float width)
    {
        const int segments = 36;
        bool sector = angle == SpecialEnemy.SweepAngle;
        Style(line, color, width, segments + (sector ? 2 : 1), sector);
        for (int i = 0; i <= segments; i++)
            line.SetPosition(i, origin + Quaternion.AngleAxis(angle * ((float)i / segments - 0.5f), Vector3.up) * forward * radius);
        if (sector) line.SetPosition(segments + 1, origin);
    }

    private void RefreshBoss(SpecialEnemyState state, Color color, float elapsed)
    {
        if (state.Phase != lastPhase) music.pitch = state.Phase == 3 ? 1.12246f : 1.05946f;
        CombatHUDStyle.ApplySafeArea(safe);
        bool stagger = state.Move == SpecialMove.Stagger;
        int current = Mathf.CeilToInt(health.currentHealth);
        if (current != lastHP || state.Phase != lastPhase || previous != state.Move)
        {
            lastHP = current;
            hp.text = $"{current} / {Mathf.CeilToInt(health.maxHealth)}";
            phase.text = $"WARDEN    /    PHASE {state.Phase}";
            phase.color = state.Phase == 3 ? CombatHUDStyle.Danger : Color.white;
            fill.color = stagger ? Cyan : CombatHUDStyle.Danger;
            message.color = cast.color = color;
            message.text = state.Move switch
            {
                SpecialMove.Leap => "LEAP",
                SpecialMove.Spin => "SPIN",
                SpecialMove.Shockwave => "SHOCKWAVE",
                SpecialMove.Sweep => "SWEEP",
                SpecialMove.Slam => "GROUND SLAM",
                SpecialMove.Warning => "CHARGE",
                SpecialMove.Dash => "DASH",
                SpecialMove.Stagger => "STAGGER   x1.5",
                SpecialMove.Summon => "REINFORCEMENTS",
                _ => ""
            };
        }
        float fraction = Mathf.Clamp01(health.currentHealth / health.maxHealth);
        if (effects.HitAge > 0.18f) trailFraction = Mathf.MoveTowards(trailFraction, fraction, Time.deltaTime * 0.46f);
        damageTrail.rectTransform.anchorMax = new Vector2(Mathf.Max(fraction, trailFraction), 0.5f);
        fill.rectTransform.anchorMax = new Vector2(fraction, 0.5f);
        float castTime = state.Move switch
        {
            SpecialMove.Spin => SpecialEnemy.SpinWindup,
            SpecialMove.Shockwave => SpecialEnemy.WaveWindup,
            _ => 1f
        };
        float filled = message.text.Length == 0 ? 0 : Mathf.Clamp01(elapsed / castTime);
        cast.rectTransform.anchorMax = new Vector2(stagger ? 1f - elapsed : filled, 0.5f);
    }

    private void PlayCue(SpecialEnemyState state)
    {
        if (state.Phase != lastPhase || state.Move == SpecialMove.Stagger || state.Move == SpecialMove.Dash ||
            previous == SpecialMove.Sweep || previous == SpecialMove.Slam || previous == SpecialMove.Leap)
        {
            if (impact == null) impact = Tone("Impact", 165, 36, 0.42f);
            audio.PlayOneShot(impact);
        }
        if (state.Move == SpecialMove.Warning || state.Move == SpecialMove.Sweep || state.Move == SpecialMove.Slam ||
            state.Move == SpecialMove.Leap || state.Move == SpecialMove.Spin || state.Move == SpecialMove.Shockwave)
        {
            if (rise == null) rise = Tone("Charge", 185, 690, 0.68f);
            audio.PlayOneShot(rise);
        }
        else if (state.Move == SpecialMove.Heal || state.Move == SpecialMove.Summon)
        {
            if (chime == null) chime = Tone("Pulse", 480, 720, 0.42f);
            audio.PlayOneShot(chime);
        }
    }

    // Four bars of original music at 120 BPM. Each eighth-note envelope reaches
    // zero at the seam, so looping needs neither a crossfade nor another source.
    private static AudioClip BossTheme()
    {
        const int rate = 16000;
        const int step = rate / 4;
        float[] bass = { 73.416f, 58.27f, 65.406f, 55f };
        float[] pattern = { 1f, 2f, 3f, 2f, 1f, 3f, 4f, 3f };
        var data = new float[step * 32];
        uint noise = 193;
        for (int note = 0; note < 32; note++)
        {
            int beat = note % 8;
            float root = bass[note / 8] * 2f * Mathf.PI / rate;
            float upper = root * pattern[beat];
            bool kick = beat == 0 || beat == 3 || beat == 6;
            for (int i = 0; i < step; i++)
            {
                float t = (float)i / step;
                float decay = 1f - t;
                float envelope = Mathf.Min(1f, t * 55f) * decay;
                float pulse = 0.33f * Mathf.Sin(root * i) + 0.16f * Mathf.Sin(upper * i);
                if (kick) pulse += 0.4f * Mathf.Sin(t * (87f + 36f * decay)) * decay;
                noise = unchecked(noise * 1664525u + 1013904223u);
                float hat = ((noise >> 16) / 32768f - 1f) * (beat == 4 ? 0.18f : 0.06f);
                data[note * step + i] = envelope * (pulse + hat * Mathf.Max(0f, 1f - 6f * t));
            }
        }
        var clip = AudioClip.Create("Warden", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // Original, generated once per group of enemies. No external sound bank needed.
    private static AudioClip Tone(string name, float start, float end, float duration)
    {
        const int rate = 22050;
        var data = new float[(int)(duration * rate)];
        float radians = 0;
        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / data.Length;
            radians += 2f * Mathf.PI * Mathf.Lerp(start, end, t) / rate;
            float envelope = Mathf.Min(1f, t * 30f) * (1f - t);
            data[i] = envelope * (0.68f * Mathf.Sin(radians) + 0.2f * Mathf.Sin(2f * radians));
        }
        var clip = AudioClip.Create(name, data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    internal void Dispose()
    {
        RestorePose();
        if (effects != null && health && health.IsDead && body && body.gameObject.activeInHierarchy)
        {
            var animator = body.GetComponentInChildren<Animator>();
            if (animator) animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            effects.BreakArmor();
        }
        effects?.Dispose();
        if (music != null) music.Stop();
        if (theme != null) Object.Destroy(theme);
        if (rig != null) Object.Destroy(rig.gameObject);
        CombatHUDStyle.DestroyCanvas(canvas);
        if (--active != 0) return;
        Object.Destroy(impact);
        Object.Destroy(rise);
        Object.Destroy(chime);
        impact = rise = chime = null;
    }
}
