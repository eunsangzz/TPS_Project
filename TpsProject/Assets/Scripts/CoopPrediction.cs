using System.Collections.Generic;
using UnityEngine;

// A local collision body and presentation only. The NetworkObject/NetworkTransform stays server-owned.
public sealed class CoopPrediction
{
    public const int HistoryLimit = 64;
    public const double AckTimeout = 0.5;
    private readonly CoopPlayer owner;
    private readonly CharacterController body;
    private readonly List<(Transform transform, Vector3 position, Quaternion rotation)> visuals = new();
    private readonly List<CoopInputState> history = new(HistoryLimit);
    private CoopMotorState state;
    private uint epoch, tick, acknowledged;
    private double lastProgress;
    private bool initialized;
    private Vector3 visualOffset;
    private Quaternion visualRotation = Quaternion.identity;
    public Vector3 Position => state.Position;
    public Vector3 PresentationPosition => state.Position + visualOffset;
    public float MoveSpeed { get; private set; }
    public bool Dodging => state.Dodging;
    public int Pending => history.Count;
    public uint Acknowledged => acknowledged;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public int Corrections { get; private set; }
    public float LastCorrection { get; private set; }
#endif
    public bool Fresh => initialized && Time.realtimeSinceStartupAsDouble - lastProgress <= AckTimeout;

    public CoopPrediction(CoopPlayer player, CharacterController source)
    {
        owner = player;
        // The Animator lives on the network root in the existing prefab. Keep its binding paths;
        // offset the direct visual children after animation, never the authoritative root itself.
        foreach (Transform child in player.transform) visuals.Add((child, child.localPosition, child.localRotation));
        var root = new GameObject("LocalMovementPrediction");
        root.layer = player.gameObject.layer;
        root.transform.SetParent(player.transform, false);
        root.transform.SetPositionAndRotation(player.transform.position, player.transform.rotation);
        body = root.AddComponent<CharacterController>();
        body.enabled = false;
        body.center = source.center; body.height = source.height; body.radius = source.radius;
        body.slopeLimit = source.slopeLimit; body.stepOffset = source.stepOffset;
        body.skinWidth = source.skinWidth; body.minMoveDistance = source.minMoveDistance;
        body.detectCollisions = source.detectCollisions;
        body.enableOverlapRecovery = source.enableOverlapRecovery;
        body.enabled = true;
        foreach (var collider in player.GetComponentsInChildren<Collider>())
            if (collider != body) Physics.IgnoreCollision(body, collider);
        state = CoopMovement.At(player.transform);
        epoch = player.ControlEpoch.Value;
    }

    private void Restore(CoopMotorState value)
    {
        state = value;
        body.enabled = false;
        body.transform.SetPositionAndRotation(value.Position, value.Rotation);
        body.enabled = true;
    }

    public void Reset(uint generation)
    {
        epoch = generation; tick = acknowledged = 0;
        initialized = false; history.Clear();
        visualOffset = Vector3.zero; visualRotation = Quaternion.identity;
        MoveSpeed = 0;
        Restore(CoopMovement.At(owner.transform));
    }

    public void Predict(CoopInputState command)
    {
        if (!initialized) return;
        if (history.Count >= HistoryLimit) { initialized = false; history.Clear(); return; }
        history.Add(command);
        body.transform.SetPositionAndRotation(state.Position, state.Rotation);
        MoveSpeed = CoopMovement.Simulate(body, ref state, command, owner.Health.Value > 0, owner.CanAct && Fresh,
            owner.Skills.MovementScale);
    }

    public void Reconcile(CoopMovementSnapshot snapshot)
    {
        if (snapshot.Epoch != epoch || (tick != 0 && !CoopControl.Newer(snapshot.Tick, tick))) return;
        bool first = !initialized;
        Vector3 predicted = state.Position;
        Vector3 before = PresentationPosition;
        Quaternion beforeRotation = visualRotation * state.Rotation;
        if (first || CoopControl.Newer(snapshot.Acknowledged, acknowledged)) lastProgress = Time.realtimeSinceStartupAsDouble;
        initialized = true; tick = snapshot.Tick; acknowledged = snapshot.Acknowledged;
        history.RemoveAll(command => command.Epoch != epoch || !CoopControl.Newer(command.Sequence, acknowledged));
        if (!Fresh) history.Clear();
        Restore(snapshot.State);
        foreach (var command in history)
            MoveSpeed = CoopMovement.Simulate(body, ref state, command, owner.Health.Value > 0, owner.CanAct,
                owner.Skills.MovementScale);
        Vector3 correction = before - state.Position;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Compare the replay result with the previous simulation, excluding visual smoothing.
        float error = Vector3.Distance(predicted, state.Position);
        if (!first && error >= 0.01f) { Corrections++; LastCorrection = error; }
#endif
        bool snap = first || correction.sqrMagnitude > 4 || !owner.CanAct;
        visualOffset = snap ? Vector3.zero : Vector3.ClampMagnitude(correction, 0.5f);
        visualRotation = snap ? Quaternion.identity : beforeRotation * Quaternion.Inverse(state.Rotation);
    }

    private void RestoreVisuals()
    {
        foreach (var visual in visuals)
            if (visual.transform != null) { visual.transform.localPosition = visual.position; visual.transform.localRotation = visual.rotation; }
    }

    public void BeforeAnimation(float delta)
    {
        RestoreVisuals();
        visualOffset = Vector3.Lerp(visualOffset, Vector3.zero, 1 - Mathf.Exp(-18 * delta));
        visualRotation = Quaternion.Slerp(visualRotation, Quaternion.identity, 1 - Mathf.Exp(-18 * delta));
    }

    public void Present()
    {
        // NetworkTransform moves the parent. Keep the local body/model on the predicted pose.
        body.transform.SetPositionAndRotation(state.Position, state.Rotation);
        for (int i = 0; i < visuals.Count; i++)
        {
            var visual = visuals[i].transform;
            if (visual == null) continue;
            visuals[i] = (visual, visual.localPosition, visual.localRotation);
            Quaternion rotation = visualRotation * state.Rotation;
            visual.SetPositionAndRotation(PresentationPosition + rotation * visuals[i].position, rotation * visuals[i].rotation);
        }
    }

    public void Dispose()
    {
        RestoreVisuals();
        if (body != null) { body.enabled = false; Object.Destroy(body.gameObject); }
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public void TestOffset(Vector3 offset) { state.Position += offset; Restore(state); }
#endif
}
