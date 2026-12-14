using UnityEngine;

// Layer procedural combat poses over the existing Humanoid locomotion. Every target
// is relative to the actor, never the authoritative root or its collision capsule.
internal sealed class WardenMotion
{
    private readonly Transform root, armor, hips, spine, chest, head;
    private readonly Limb swordArm, guardArm, rightLeg, leftLeg;
    private readonly Transform[] bones;
    private readonly Quaternion[] rotations;
    private Vector3 hipPosition;
    private bool applied;
    private SpecialMove last;
    private Pose pose, from;
    private float struckAt = -1f, power, side, backward;
    internal Transform Hand => swordArm.End;

    private readonly struct Limb
    {
        private readonly Transform upper, lower;
        internal readonly Transform End;
        internal Limb(Animator animator, HumanBodyBones a, HumanBodyBones b, HumanBodyBones c)
        {
            upper = animator.GetBoneTransform(a);
            lower = animator.GetBoneTransform(b);
            End = animator.GetBoneTransform(c);
        }

        internal void Direct(Vector3 first, Vector3 second, float weight)
        {
            Rotate(upper, lower.position - upper.position, first, weight);
            Rotate(lower, End.position - lower.position, second, weight);
        }

        // Analytic two-link IK keeps each animated ankle in place as the hips drop.
        internal void Plant(Vector3 offset, Vector3 pole)
        {
            Vector3 ankle = End.position + offset;
            Quaternion orientation = End.rotation;
            Vector3 axis = ankle - upper.position;
            float reach = Mathf.Max(axis.magnitude, 0.001f);
            axis /= reach;
            float thigh = (lower.position - upper.position).magnitude;
            float shin = (End.position - lower.position).magnitude;
            float along = (thigh * thigh + reach * reach - shin * shin) / (2 * reach);
            float bend = Mathf.Sqrt(Mathf.Max(0f, thigh * thigh - along * along));
            Vector3 knee = upper.position + axis * along + Vector3.ProjectOnPlane(pole, axis).normalized * bend;
            Direct(knee - upper.position, ankle - knee, 1);
            End.rotation = orientation;
        }

        private static void Rotate(Transform bone, Vector3 current, Vector3 target, float weight)
        {
            if (target.sqrMagnitude < 0.0001f) return;
            Quaternion change = Quaternion.FromToRotation(current, target);
            bone.rotation = Quaternion.Slerp(Quaternion.identity, change, weight) * bone.rotation;
        }
    }

    internal WardenMotion(Animator animator, Transform armor)
    {
        this.armor = armor;
        root = animator.transform;
        Transform Bone(HumanBodyBones key) => animator.GetBoneTransform(key);
        hips = Bone(HumanBodyBones.Hips);
        spine = Bone(HumanBodyBones.Spine);
        chest = Bone(HumanBodyBones.Chest) ?? spine;
        head = Bone(HumanBodyBones.Head);
        swordArm = new Limb(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
        guardArm = new Limb(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
        rightLeg = new Limb(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
        leftLeg = new Limb(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
        bones = new[] { spine, chest, head, Bone(HumanBodyBones.RightUpperArm), Bone(HumanBodyBones.RightLowerArm), swordArm.End,
            Bone(HumanBodyBones.LeftUpperArm), Bone(HumanBodyBones.LeftLowerArm), Bone(HumanBodyBones.RightUpperLeg),
            Bone(HumanBodyBones.RightLowerLeg), rightLeg.End, Bone(HumanBodyBones.LeftUpperLeg),
            Bone(HumanBodyBones.LeftLowerLeg), leftLeg.End };
        rotations = new Quaternion[bones.Length];
    }

    private struct Pose
    {
        internal float weight, drop;
        internal Vector3 turn, upper, forearm, guard, wrist;

        internal static Pose Blend(Pose a, Pose b, float t)
        {
            if (a.weight == 0) { a = b; a.weight = 0; a.turn = Vector3.zero; a.drop = 0; }
            if (b.weight == 0) { b = a; b.weight = 0; b.turn = Vector3.zero; b.drop = 0; }
            return new Pose
            {
                weight = Mathf.Lerp(a.weight, b.weight, t),
                drop = Mathf.Lerp(a.drop, b.drop, t),
                turn = Vector3.Lerp(a.turn, b.turn, t),
                upper = Vector3.Slerp(a.upper, b.upper, t),
                forearm = Vector3.Slerp(a.forearm, b.forearm, t),
                guard = Vector3.Slerp(a.guard, b.guard, t),
                wrist = Vector3.Slerp(a.wrist, b.wrist, t)
            };
        }
    }

    private static float Ease(float start, float end, float t) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, t));

    private static Pose Sample(SpecialMove move, float t)
    {
        var p = new Pose { weight = 1, guard = new(-0.55f, -0.55f, 0.55f), wrist = new(0.5f, 0.7f, 0.65f) };
        switch (move)
        {
            case SpecialMove.Arrival:
                // Rise from a bowed stance and raise the blade beside the visor.
                float rise = Ease(0.32f, 0.65f, t);
                float salute = Ease(0.52f, 0.72f, t) * (1 - Ease(0.76f, 0.97f, t));
                p.drop = 0.26f * (1 - rise);
                p.turn = new(36 - 42 * rise, -16 + 22 * rise, -6 * salute);
                p.upper = new(0.6f, -1 + 0.4f * salute, 0.3f + 0.4f * salute);
                p.forearm = new(-0.14f + 0.23f * salute, -0.65f + 1.58f * salute, 0.6f);
                p.guard = new(-0.56f, -0.86f, 0.4f);
                p.wrist = new(0.3f, -0.72f + rise * 0.95f, 0.63f);
                return Pose.Blend(p, default, Ease(0.90f, 1, t));
            case SpecialMove.Warning:
            case SpecialMove.Dash:
                bool run = move == SpecialMove.Dash;
                p.drop = run ? 0f : 0.15f + 0.11f * t;
                p.turn = new(run ? 34 : 20 + 12 * t, 24, -9);
                p.upper = new(0.5f, -0.6f, -0.9f);
                p.forearm = new(0.18f, -0.8f, 0.45f);
                p.guard = new(-0.4f, -0.35f, 0.95f);
                p.wrist = new(0.7f, 0.58f, 0.1f);
                break;
            case SpecialMove.Leap:
                float flight = Mathf.InverseLerp(SpecialEnemy.LeapWindup, 1, t);
                float crouch = Ease(0.03f, 0.42f, t) * (1 - Ease(0.43f, 0.58f, t));
                float overhead = Ease(0.38f, 0.71f, t);
                float land = Ease(0.82f, 1, t);
                p.drop = 0.32f * crouch + 0.29f * land;
                p.turn = new(32 * crouch - 13 * overhead + 51 * land, -18 * (1 - flight), 4);
                float reach = 60 - 139 * overhead + 134 * land;
                p.upper = Quaternion.Euler(reach, 0, 0) * new Vector3(0.35f, 0, 1);
                p.forearm = Quaternion.Euler(reach - 23, 0, 0) * new Vector3(-0.31f, 0, 1);
                p.guard = new(-0.65f, -0.7f + 1.1f * flight, 0.7f);
                p.wrist = new(0.23f, 0.24f - 0.8f * flight, 0.83f);
                break;
            case SpecialMove.Spin:
                float extend = Ease(0.31f, SpecialEnemy.SpinWindup, t);
                float windup = Ease(0, 0.31f, t) * (1 - extend);
                p.drop = 0.12f + 0.13f * windup;
                p.turn = new(12, 46 * windup, -9 * extend);
                p.upper = new(0.96f, -0.5f + 0.37f * extend, -0.63f * windup);
                p.forearm = new(1, 0.35f - 0.38f * extend, -0.92f * windup);
                p.guard = new(-0.75f, -0.42f, -0.54f);
                p.wrist = new(0.38f, 0.19f, 0.49f);
                break;
            case SpecialMove.Shockwave:
                float gather = Ease(0, 0.32f, t);
                float release = Ease(0.32f, SpecialEnemy.WaveWindup, t);
                float recover = Ease(0.54f, 0.98f, t);
                float cast = gather - release;
                p.drop = 0.32f * release * (1 - recover);
                p.turn = new(-22 * cast + 41 * release * (1 - recover), 0, 0);
                p.upper = new(0.48f + recover * 0.5f, -0.8f + cast * 1.66f, 0.68f);
                p.forearm = new(-0.27f, -0.87f + 1.87f * cast, 0.4f + 0.44f * recover);
                p.guard = Vector3.Reflect(p.upper, Vector3.right);
                p.wrist = Vector3.Reflect(p.forearm, Vector3.right);
                break;
            case SpecialMove.Sweep:
                float wind = Ease(0f, 0.63f, t);
                float cut = Ease(0.66f, 1f, t);
                p.turn = new(9 + cut * 7, 15 + wind * 34 - cut * 102, 4 - cut * 14);
                p.drop = 0.08f + wind * 0.08f - cut * 0.06f;
                p.upper = Quaternion.Euler(0, 76 + wind * 30 - cut * 155, 0) * new Vector3(0, -0.24f, 1);
                p.forearm = Quaternion.Euler(0, 50 + wind * 45 - cut * 177, 0) * new Vector3(0, 0.23f - cut * 0.36f, 1);
                p.guard = new(-0.6f, -0.65f, 0.45f - cut);
                break;
            case SpecialMove.Slam:
                float lift = Ease(0, 0.58f, t);
                float smash = Ease(0.72f, 1, t);
                float angle = 34 - lift * 110 + smash * 126;
                p.drop = 0.16f * (1 - lift) + smash * 0.32f;
                p.turn = new(16 - lift * 35 + smash * 65, 0, 0);
                p.upper = Quaternion.Euler(angle, 0, 0) * new Vector3(0.25f, 0, 1);
                p.forearm = Quaternion.Euler(angle - 33 + 53 * smash, 0, 0) * new Vector3(-0.51f, 0, 1);
                p.guard = Vector3.Reflect(p.upper, Vector3.right);
                p.wrist = Vector3.Reflect(p.forearm, Vector3.right);
                break;
            case SpecialMove.Summon:
                p.turn = new(-10, -16, -5);
                p.upper = new(0.75f, -0.6f, -0.14f);
                p.forearm = new(0.42f, -0.5f, 0.82f);
                p.guard = new(-0.7f, 0.74f, 0.25f);
                p.wrist = new(0.1f, 1f, 0.2f);
                break;
            case SpecialMove.Stagger:
                p.drop = 0.31f;
                p.turn = new(39 + 3 * Mathf.Sin(t * 17), 11, -12);
                p.upper = new(0.3f, -1, -0.25f);
                p.forearm = new(0.14f, -0.66f, 0.82f);
                p.guard = new(-0.48f, -0.8f, 0.42f);
                p.wrist = new(0.2f, -0.9f, 0.4f);
                return Pose.Blend(p, default, Ease(0.81f, 1, t));
            default:
                return default;
        }
        return p;
    }

    internal void Hit(Vector3 point, Vector3 direction, float strength)
    {
        struckAt = Time.time;
        power = strength;
        side = Mathf.Clamp(root.InverseTransformPoint(point).x * 3f, -1, 1);
        backward = Mathf.Clamp(Vector3.Dot(root.forward, direction.normalized), -1, 1);
    }

    internal void Restore()
    {
        if (!applied) return;
        applied = false;
        if (!hips) return;
        hips.localPosition = hipPosition;
        for (int i = 0; i < bones.Length; i++)
            if (bones[i]) bones[i].localRotation = rotations[i];
        if (armor) armor.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
    }

    internal void Animate(SpecialEnemyState state, float t)
    {
        Restore();
        if (last != state.Move)
        {
            from = pose;
            last = state.Move;
        }
        float blendTime = state.Move == SpecialMove.Dash ? 0.09f : state.Move == SpecialMove.Recover ? 0.42f : 0.23f;
        float seconds = state.Duration * t;
        float blend = state.Duration <= 0 ? 1 : Ease(0, blendTime, seconds);
        pose = Pose.Blend(from, Sample(state.Move, t), blend);
        float age = Time.time - struckAt;
        float kick = power * Ease(0, 0.045f, age) * (1 - Ease(0.045f, 0.23f, age));
        if (pose.weight <= 0 && kick <= 0) return;
        applied = true;
        hipPosition = hips.localPosition;
        for (int i = 0; i < bones.Length; i++) rotations[i] = bones[i].localRotation;
        Vector3 pivot = chest.position;
        Quaternion rest = chest.rotation;
        if (pose.drop > 0)
        {
            Vector3 offset = root.up * (root.lossyScale.y * pose.drop);
            hips.position -= offset;
            rightLeg.Plant(offset, root.forward + root.right * 0.35f);
            leftLeg.Plant(offset, root.forward - root.right * 0.35f);
        }
        if (state.Move == SpecialMove.Leap)
        {
            float tuck = Ease(SpecialEnemy.LeapWindup, 0.67f, t) * (1 - Ease(0.79f, 0.97f, t));
            rightLeg.Direct(root.rotation * new Vector3(0.2f, -0.33f, 0.87f),
                root.rotation * new Vector3(0.1f, -0.58f, -0.65f), tuck);
            leftLeg.Direct(root.rotation * new Vector3(-0.22f, -0.78f, 0.18f),
                root.rotation * new Vector3(0, -0.4f, -0.82f), tuck);
        }
        Vector3 turn = pose.turn + kick * new Vector3(10 * backward, 12 * side, -5 * side);
        Quaternion basis = root.rotation;
        Quaternion rotation = basis * Quaternion.Euler(turn) * Quaternion.Inverse(basis);
        spine.rotation = rotation * spine.rotation;
        head.rotation = basis * Quaternion.Euler(-0.35f * turn.x + 7 * backward * kick,
            -0.6f * turn.y, 0) * Quaternion.Inverse(basis) * head.rotation;
        if (pose.weight > 0)
        {
            swordArm.Direct(basis * pose.upper, basis * pose.forearm, pose.weight);
            guardArm.Direct(basis * pose.guard, basis * pose.wrist, pose.weight);
            // The existing blade socket points along the right hand's local X axis.
            Vector3 blade = basis * pose.forearm.normalized;
            // Keep the tip just above the ground during the low stagger and slam poses.
            float minY = Mathf.Clamp((root.position.y + 0.14f - Hand.position.y) / (root.lossyScale.y * 1.15f), -1, 0);
            if (blade.y < minY)
                blade = Vector3.ProjectOnPlane(blade, Vector3.up).normalized * Mathf.Sqrt(1 - minY * minY) + Vector3.up * minY;
            var align = Quaternion.FromToRotation(Hand.right, blade);
            Hand.rotation = Quaternion.Slerp(Quaternion.identity, align, pose.weight) * Hand.rotation;
        }
        // Move the accessory harness around the same chest pivot as the skinned armor.
        Quaternion delta = chest.rotation * Quaternion.Inverse(rest);
        armor.SetPositionAndRotation(chest.position + delta * (root.position - pivot), delta * basis);
    }
}
