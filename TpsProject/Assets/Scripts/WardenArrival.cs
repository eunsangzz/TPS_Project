using UnityEngine;
using UnityEngine.UI;

// Overlay the normal follow camera only after it has resolved collision and lean.
// No time scale change. Clients sample the same timeline even on a late first frame.
[DefaultExecutionOrder(500)]
public sealed class WardenArrival : MonoBehaviour
{
    private static WardenArrival current;
    public static bool Playing => current != null;
    private CoopMatchController match;
    private bool online, overridden, defeat;
    private WardenCourtEffects courtFX;
    private Vector3 deathEye;
    private double deadline;
    private Camera view;
    private Vector3 savedPosition;
    private Quaternion savedRotation;
    private float savedFov;
    private Canvas canvas;
    private CanvasGroup caption;
    private Image fade;
    private RectTransform top, bottom, safe;

    internal static void Play(GameObject court, double endsAt, CoopMatchController session = null, bool victory = false)
    {
        var shot = court.AddComponent<WardenArrival>();
        shot.defeat = victory;
        shot.deadline = endsAt;
        shot.match = session;
        shot.online = session != null;
        current = shot;
        shot.BuildOverlay();
    }

    internal static void PlayDefeat(GameObject court, double endsAt, CoopMatchController session = null)
    {
        var fx = court.GetComponent<WardenCourtEffects>();
        if (fx == null) return;
        Play(court, endsAt, session, true);
        current.courtFX = fx;
        fx.Defeat();
        current.deathEye = FindView(fx.BossPosition);
    }

    private static Vector3 FindView(Vector3 point)
    {
        // Try both shoulders and side angles. A wall or a surviving player can obstruct either side.
        Vector3 center = point + Vector3.up * 1.15f;
        Vector3 facing = Camera.main != null ? Camera.main.transform.position - center : Vector3.back;
        facing.y = 0;
        if (facing.sqrMagnitude < 0.01f) facing = Vector3.back;
        Vector3 best = Vector3.up;
        foreach (float angle in new[] { 28f, -28f, 65f, -65f, 115f, -115f, 180f })
        {
            Vector3 offset = Quaternion.Euler(0, angle, 0) * facing.normalized * 5.6f + Vector3.up * 1.2f;
            if (Physics.SphereCast(center, 0.42f, offset.normalized, out var hit, offset.magnitude,
                ~0, QueryTriggerInteraction.Ignore))
                offset = offset.normalized * Mathf.Max(0.5f, hit.distance - 0.15f);
            if (offset.sqrMagnitude > best.sqrMagnitude) best = offset;
            if (best.sqrMagnitude > 29) break;
        }
        return center + best;
    }

    private void BuildOverlay()
    {
        canvas = CombatHUDStyle.CreateCanvas(defeat ? "Warden defeat" : "Warden arrival", out safe);
        canvas.sortingOrder = 12000;
        top = Matte("Top");
        bottom = Matte("Bottom");
        var panel = CombatHUDStyle.Rect("Title", safe, new Vector2(0.24f, 0.32f), Vector2.zero, new Vector2(540, 145));
        caption = panel.gameObject.AddComponent<CanvasGroup>();
        caption.alpha = 0;
        var gold = new Color(1, 0.78f, 0.45f);
        var ink = new Color(0.06f, 0.035f, 0.02f, 0.8f);
        var shadow = CombatHUDStyle.Text("Shadow", panel, new Vector2(2, -14), panel.sizeDelta, 84);
        var title = CombatHUDStyle.Text("Boss name", panel, new Vector2(0, -11), panel.sizeDelta, 84);
        shadow.text = title.text = defeat ? "DEFEATED" : "WARDEN";
        shadow.characterSpacing = title.characterSpacing = 11;
        shadow.color = ink;
        var place = CombatHUDStyle.Text("Court", panel, new Vector2(0, 53), panel.sizeDelta, 24);
        place.text = defeat ? "WARDEN" : "V    /    CHAPEL COURT";
        place.characterSpacing = 6;
        place.color = gold;
        place.gameObject.AddComponent<Shadow>().effectColor = ink;
        for (int side = -1; side <= 1; side += 2)
            CombatHUDStyle.Image("Rule", panel, Vector2.one * 0.5f, new Vector2(107 * side, -73), new Vector2(176, 2), gold);
        var diamond = CombatHUDStyle.Image("Seal", panel, Vector2.one * 0.5f, new Vector2(0, -73), Vector2.one * 11, gold);
        diamond.transform.localRotation = Quaternion.Euler(0, 0, 45);
        fade = CombatHUDStyle.Image("Fade", canvas.transform, Vector2.zero, Vector2.zero, Vector2.zero, Color.black);
        fade.rectTransform.anchorMax = Vector2.one;
    }

    private RectTransform Matte(string label) =>
        CombatHUDStyle.Image(label, canvas.transform, Vector2.zero, Vector2.zero, Vector2.zero, Color.black).rectTransform;

    private void Update() => RestoreCamera();

    private void RestoreCamera()
    {
        if (!overridden || view == null) return;
        view.transform.SetLocalPositionAndRotation(savedPosition, savedRotation);
        view.fieldOfView = savedFov;
        overridden = false;
    }

    private void LateUpdate()
    {
        var expectedPhase = defeat ? CoopMatchPhase.GameOver : CoopMatchPhase.BossArrival;
        if (online && (match == null || !match.IsSpawned || match.Phase.Value != expectedPhase))
        {
            StopShot();
            return;
        }
        double now = online ? match.NetworkManager.ServerTime.Time : Time.timeAsDouble;
        float remaining = (float)(deadline - now);
        if (remaining <= 0) { StopShot(); return; }
        float elapsed = (defeat ? WardenArena.DefeatSeconds : WardenArena.IntroSeconds) - remaining;
        if (view == null) view = online ? CoopPlayer.Local?.View?.Camera : Camera.main;
        if (view == null) return;
        CombatHUDStyle.ApplySafeArea(safe);
        float bars = defeat ? 0.1f : Mathf.SmoothStep(0, 0.105f, remaining / 0.48f);
        top.anchorMin = new Vector2(0, 1 - bars);
        top.anchorMax = Vector2.one;
        bottom.anchorMax = new Vector2(1, bars);
        caption.alpha = Mathf.SmoothStep(0, 1, (elapsed - 1.75f) / 0.4f) *
            Mathf.SmoothStep(0, 1, (remaining - 0.65f) / 0.34f);
        float black = Mathf.Max(1 - elapsed / 0.36f, 1 - Mathf.Abs(remaining - 0.48f) / 0.27f);
        fade.color = new Color(0, 0, 0, Mathf.Clamp01(black));
        if (!defeat && remaining <= 0.48f) return;

        savedPosition = view.transform.localPosition;
        savedRotation = view.transform.localRotation;
        savedFov = view.fieldOfView;
        overridden = true;
        if (defeat)
        {
            if (elapsed >= 0.76f) courtFX.FinishBurst();
            float t = Mathf.SmoothStep(0, 1, elapsed / WardenArena.DefeatSeconds);
            float recoil = Mathf.Exp(-8 * Mathf.Abs(elapsed - 0.76f));
            Vector3 focus = courtFX.BossPosition + Vector3.up * Mathf.Lerp(1.36f, 0.55f, t);
            Vector3 position = Vector3.Lerp(deathEye, focus, (1 - t) * 0.19f);
            position.y += Mathf.Sin(elapsed * 57) * recoil * 0.055f;
            view.transform.SetPositionAndRotation(position, Quaternion.LookRotation(focus - position));
            view.fieldOfView = 50 + 3 * recoil;
            caption.alpha = Mathf.SmoothStep(0, 1, (elapsed - 1.05f) / 0.35f);
            fade.color = new Color(0, 0, 0, Mathf.SmoothStep(0, 0.8f, (0.36f - remaining) / 0.36f));
            return;
        }
        Vector3 eye, target;
        if (elapsed < 1.65f)
        {
            float t = Mathf.Clamp01(elapsed / 1.65f);
            eye = Vector3.Lerp(new Vector3(-9, 15, -16), new Vector3(-5, 10, -13), t);
            target = new Vector3(0, 2, 6 + t * 2);
            view.fieldOfView = 57 - 6 * t;
        }
        else
        {
            float t = Mathf.SmoothStep(0, 1, (elapsed - 1.65f) / 2.55f);
            eye = Vector3.Lerp(new Vector3(2.2f, 0.75f, 5.8f), new Vector3(0.7f, 1.42f, 7.1f), t);
            target = new Vector3(-1.46f, 1.44f + 0.63f * t, 11);
            view.fieldOfView = 44;
        }
        view.transform.SetPositionAndRotation(WardenArena.Center + eye, Quaternion.LookRotation(target - eye));
    }

    private void StopShot()
    {
        enabled = false;
        Destroy(this);
    }

    private void OnDisable()
    {
        RestoreCamera();
        if (current == this) current = null;
        CombatHUDStyle.DestroyCanvas(canvas);
    }
}
