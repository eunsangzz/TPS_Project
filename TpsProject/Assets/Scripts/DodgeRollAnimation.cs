using System;
using UnityEngine;

[DisallowMultipleComponent]
[DefaultExecutionOrder(-10)]
public sealed class DodgeRollAnimation : MonoBehaviour
{
    private Animator animator;
    private HumanPoseHandler poseHandler;
    private HumanPose pose;
    private HumanPose animatedPose;
    private bool poseApplied;
    private float startedAt;
    private float duration;
    private bool playing;

    private int spineFrontBack, chestFrontBack, neck, head;
    private int leftReach, rightReach;
    private Transform hips;
    private (Transform bone, float radius)[] contacts;
    private int leftUpperLegFrontBack, rightUpperLegFrontBack;
    private int leftLowerLegStretch, rightLowerLegStretch;
    private int leftArmDownUp, rightArmDownUp;
    private int leftForearmStretch, rightForearmStretch;

    public bool Available => poseHandler != null;
    public bool IsPlaying => playing;

    public void Initialize(Animator target)
    {
        if (animator == target && poseHandler != null) return;
        Cancel();
        poseHandler?.Dispose();
        animator = target;
        poseHandler = null;
        if (animator == null || animator.avatar == null || !animator.avatar.isHuman) return;
        poseHandler = new HumanPoseHandler(animator.avatar, animator.transform);
        pose = new HumanPose();
        animatedPose = new HumanPose();
        // Unity avatar APIs must run here, never in static/field initializers.
        Transform Bone(HumanBodyBones b) => animator.GetBoneTransform(b);
        hips = Bone(HumanBodyBones.Hips);
        // Support passes from the feet to the leading shoulder and back to the feet.
        contacts = new[]
        {
            (hips, 0.19f), (Bone(HumanBodyBones.Spine), 0.21f), (Bone(HumanBodyBones.Chest), 0.25f),
            (Bone(HumanBodyBones.Head), 0.19f), (Bone(HumanBodyBones.LeftUpperArm), 0.19f),
            (Bone(HumanBodyBones.RightUpperArm), 0.19f), (Bone(HumanBodyBones.LeftHand), 0.075f),
            (Bone(HumanBodyBones.RightHand), 0.075f), (Bone(HumanBodyBones.LeftLowerLeg), 0.11f),
            (Bone(HumanBodyBones.RightLowerLeg), 0.11f), (Bone(HumanBodyBones.LeftFoot), 0.14f),
            (Bone(HumanBodyBones.RightFoot), 0.14f), (Bone(HumanBodyBones.LeftToes), 0.055f),
            (Bone(HumanBodyBones.RightToes), 0.055f)
        };
        neck = Muscle("Neck Nod Down-Up");
        head = Muscle("Head Nod Down-Up");
        leftReach = Muscle("Left Arm Front-Back");
        rightReach = Muscle("Right Arm Front-Back");
        spineFrontBack = Muscle("Spine Front-Back");
        chestFrontBack = Muscle("Chest Front-Back");
        leftUpperLegFrontBack = Muscle("Left Upper Leg Front-Back");
        rightUpperLegFrontBack = Muscle("Right Upper Leg Front-Back");
        leftLowerLegStretch = Muscle("Left Lower Leg Stretch");
        rightLowerLegStretch = Muscle("Right Lower Leg Stretch");
        leftArmDownUp = Muscle("Left Arm Down-Up");
        rightArmDownUp = Muscle("Right Arm Down-Up");
        leftForearmStretch = Muscle("Left Forearm Stretch");
        rightForearmStretch = Muscle("Right Forearm Stretch");
    }

    public bool Play(float rollDuration)
    {
        if (poseHandler == null) Initialize(GetComponent<Animator>());
        if (!Available) return false;
        duration = Mathf.Max(0.1f, rollDuration);
        startedAt = Time.time;
        playing = true;
        return true;
    }

    public void Cancel()
    {
        playing = false;
        RestoreAnimatedPose();
    }

    // Remove last frame's procedural pose before Animator evaluates this frame.
    // This also prevents cumulative rotation when an Animator is culled.
    private void Update() => RestoreAnimatedPose();

    private void RestoreAnimatedPose()
    {
        if (!poseApplied || poseHandler == null) return;
        poseHandler.SetHumanPose(ref animatedPose);
        poseApplied = false;
    }

    private void OnDisable() => Cancel();

    private void OnDestroy()
    {
        poseHandler?.Dispose();
        poseHandler = null;
    }

    private void LateUpdate()
    {
        if (!playing || poseHandler == null) return;
        float normalized = Mathf.Clamp01((Time.time - startedAt) / duration);
        if (normalized >= 1f)
        {
            Cancel();
            return;
        }

        GetLocalPose(ref pose);
        GetLocalPose(ref animatedPose);
        float t = normalized;
        float tuck = Ease(0, 0.30f, t) * (1 - Ease(0.61f, 1, t));
        float spin = Ease(0, 0.95f, t);
        float plant = Ease(0, 0.14f, t) * (1 - Ease(0.79f, 1, t));
        // Roll in travel space, independent of the yaw and stride of the running clip.
        Quaternion axis = Quaternion.Euler(0, -13 * tuck, 0);
        pose.bodyRotation = axis * Quaternion.AngleAxis(360 * spin, Vector3.right) *
            Quaternion.Inverse(axis) * Quaternion.Euler(0, 0, -11 * tuck) * pose.bodyRotation;
        Bend(spineFrontBack, 0.76f, tuck);
        Bend(chestFrontBack, 0.65f, tuck);
        Bend(neck, -0.72f, tuck);
        Bend(head, -0.58f, tuck);
        Bend(leftUpperLegFrontBack, 0.69f, tuck);
        Bend(rightUpperLegFrontBack, 0.51f, tuck);
        Bend(leftLowerLegStretch, -0.7f, tuck);
        Bend(rightLowerLegStretch, -0.58f, tuck);
        Bend(leftArmDownUp, -0.51f, tuck);
        Bend(rightArmDownUp, -0.62f, tuck);
        Bend(leftReach, 0.74f, tuck);
        Bend(rightReach, 0.44f, tuck);
        Bend(leftForearmStretch, -0.64f, tuck);
        Bend(rightForearmStretch, -0.75f, tuck);
        poseHandler.SetHumanPose(ref pose);
        poseApplied = true;

        // Move only the skinned rig. The upright controller handles stairs and slopes.
        float scale = Mathf.Abs(animator.transform.lossyScale.y);
        float bottom = float.PositiveInfinity;
        foreach (var (bone, radius) in contacts)
            if (bone != null) bottom = Mathf.Min(bottom, bone.position.y - radius * scale);
        hips.position += Vector3.up * ((animator.transform.position.y - bottom) * plant);
    }

    private static float Ease(float start, float end, float t) =>
        Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, t));

    private void Bend(int index, float value, float weight)
    {
        if (index < 0 || index >= pose.muscles.Length) return;
        pose.muscles[index] = Mathf.Lerp(pose.muscles[index], value, weight);
    }

    private void GetLocalPose(ref HumanPose target)
    {
        poseHandler.GetHumanPose(ref target);
        // GetHumanPose returns world-space COM; SetHumanPose expects root-relative COM.
        // Without this conversion the visual rig drifts away from a moving collider.
        Quaternion inverseRoot = Quaternion.Inverse(animator.transform.rotation);
        target.bodyPosition = inverseRoot * (target.bodyPosition - animator.transform.position / animator.humanScale);
        target.bodyRotation = inverseRoot * target.bodyRotation;
    }

    private static int Muscle(string name) => Array.IndexOf(HumanTrait.MuscleName, name);
}
