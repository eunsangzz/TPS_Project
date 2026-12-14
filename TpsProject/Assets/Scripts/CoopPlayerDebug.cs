#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Unity.Netcode;
using UnityEngine;

public partial class CoopPlayer
{
    private bool positionDebug, reportDebugHits;
    private Vector3 debugPast, debugCurrent;
    private float debugHitUntil, debugAgeMs;
    private GUIStyle debugLabel;

    // Per owner, off by default. Movement uses snapshots already received for prediction.
    public void SetPositionDebug(bool visible)
    {
        if (!IsSpawned || !IsOwner || positionDebug == visible) return;
        positionDebug = visible;
        debugHitUntil = 0;
        if (IsServer) reportDebugHits = visible;
        else SubscribeDebugHitsRpc(visible);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void SubscribeDebugHitsRpc(bool visible) => reportDebugHits = visible;

    // Read the same capsule history before damage can disable the collider.
    // Both markers describe the instant of the server decision, even if the target moves on.
    private void ReportDebugHit(EnemyHealth enemy)
    {
        var target = enemy.GetComponent<CoopEnemy>();
        if (target == null || target.HitCapsule == null) return;
        Vector3 current = target.HitCapsule.bounds.center;
        if (IsOwner)
        {
            debugCurrent = current;
            debugHitUntil = Time.unscaledTime + 2;
        }
        else if (shotQueryTime.HasValue && target.HitHistory.Sample(shotQueryTime.Value, out var pose))
        {
            DebugHitRpc(ControlEpoch.Value, (pose.A + pose.B) * 0.5f, current,
                (float)((NetworkManager.ServerTime.Time - shotQueryTime.Value) * 1000));
        }
    }

    [Rpc(SendTo.Owner, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Server)]
    private void DebugHitRpc(uint epoch, Vector3 past, Vector3 current, float ageMs)
    {
        if (!positionDebug || epoch != ControlEpoch.Value) return;
        debugPast = past;
        debugCurrent = current;
        debugAgeMs = ageMs;
        debugHitUntil = Time.unscaledTime + 2;
    }

    private void OnGUI()
    {
        if (!positionDebug || !IsOwner || !CanAct || View == null || View.MenuOpen ||
            Event.current.type != EventType.Repaint) return;

        debugLabel ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
        if (scale <= 0) return;
        var matrix = GUI.matrix;
        var color = GUI.color;
        try
        {
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            Vector3 bodyCenter = transform.TransformVector(controller.center);
            bool approved = IsServer || TestLastSnapshot.Epoch == ControlEpoch.Value;
            Vector3 server = IsServer ? transform.position : TestLastSnapshot.State.Position;
            int side = Vector3.Dot(server - PredictedPosition, View.transform.right) >= 0 ? 1 : -1;
            if (!IsServer) Marker(PredictedPosition + bodyCenter, "PREDICTED", Color.cyan, -side, 5);
            if (approved) Marker(server + bodyCenter, "APPROVED", new Color(1, 0.74f, 0.2f), side, 9);

            bool hit = Time.unscaledTime < debugHitUntil;
            if (hit)
            {
                side = Vector3.Dot(debugCurrent - debugPast, View.transform.right) >= 0 ? 1 : -1;
                if (!IsServer) Marker(debugPast, "PAST", new Color(1, 0.45f, 0.8f), -side, 5);
                Marker(debugCurrent, "CURRENT", new Color(0.5f, 1, 0.45f), side, 9);
            }
            float x = Screen.width / scale - 160;
            Label(x, 112, IsServer ? "F4   HOST  /  LIVE ONLY" :
                approved ? $"F4   MOVE GAP   {Vector3.Distance(PredictedPosition, server):F2} m    ACK {TestLastSnapshot.Acknowledged}" :
                "F4   WAITING FOR SNAPSHOT", Color.white, 280);
            Label(x, 137, !hit ? "WAITING FOR TARGET HIT" : IsServer ? "LIVE HIT   /   NO REWIND" :
                $"HIT   {debugAgeMs:F0} ms    SHIFT {Vector3.Distance(debugPast, debugCurrent):F2} m", Color.white, 280);

            void Marker(Vector3 world, string name, Color tint, int side, int radius)
            {
                var point = View.Camera.WorldToScreenPoint(world);
                if (point.z <= View.Camera.nearClipPlane) return;
                float px = point.x / scale, py = (Screen.height - point.y) / scale;
                // Separate labels and nested outlines stay legible when the positions coincide.
                GUI.color = tint;
                GUI.DrawTexture(new Rect(px - radius, py - radius, radius * 2, radius * 2),
                    Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, Color.white, 2, radius);
                GUI.DrawTexture(new Rect(px + (side < 0 ? -42 : radius), py - 1, 42 - radius, 2), Texture2D.whiteTexture);
                Label(px + side * 92, py, name, tint, 100);
            }
        }
        finally { GUI.color = color; GUI.matrix = matrix; }
    }

    private void Label(float x, float y, string text, Color tint, float width)
    {
        var rect = new Rect(x - width * 0.5f, y - 12, width, 24);
        GUI.color = new Color(0.02f, 0.04f, 0.07f, 0.9f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = Color.white;
        debugLabel.normal.textColor = tint;
        GUI.Label(rect, text, debugLabel);
    }
}
#endif
