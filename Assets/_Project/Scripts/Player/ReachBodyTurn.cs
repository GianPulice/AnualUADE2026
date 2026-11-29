using UnityEngine;

/// <summary>
/// The body going with the player's reach: the torso turns and bends a little toward what the hand
/// takes, and the head looks at it. Without it the arm came out of a body that stood as animated,
/// eyes front, which is most of what read as stiff. Applied in LateUpdate BEFORE the arm is bent
/// (<see cref="PlayerGrabGesture"/>), so the arm reaches from where the shoulder ends up and the
/// lean down toward a key on the floor brings the hand closer to it.
///
/// Rotations are world space and spread evenly over the spine bones, each about its own joint, with
/// a weight; at 0 the pose is the Animator's. Angles are measured in the body's level frame
/// (<see cref="ArmReachIK.BodyAxes"/>), the same one the arm's limits use.
/// </summary>
public static class ReachBodyTurn
{
    /// <summary>The bones that turn, found by name: the spine (hips up), the neck and the head.</summary>
    public sealed class Bones
    {
        public Transform[] Spine;
        public Transform Neck;
        public Transform Head;
    }

    // How the head's share of the look is split: the neck carries some, the head the rest.
    private const float NeckShare = 0.4f;

    public static Bones Find(Transform root, string prefix, string[] spineNames)
    {
        var spine = new System.Collections.Generic.List<Transform>();
        if (spineNames != null)
        {
            foreach (string spineName in spineNames)
            {
                if (string.IsNullOrEmpty(spineName)) continue;
                Transform bone = FindDeep(root, prefix + spineName);
                if (bone != null) spine.Add(bone);
            }
        }

        return new Bones
        {
            Spine = spine.ToArray(),
            Neck = FindDeep(root, prefix + "Neck"),
            Head = FindDeep(root, prefix + "Head"),
        };
    }

    /// <summary>
    /// Turns the torso and the head toward <paramref name="target"/> by <paramref name="torsoWeight"/>
    /// and <paramref name="headWeight"/> (0 to 1 each). <paramref name="shortBy"/> is how many metres
    /// the stretched arm falls short of the target: the torso leans forward by that much more
    /// (<see cref="SO_GrabGestureConfig.ReachLeanPerMetre"/>).
    /// </summary>
    public static void Apply(Transform body, Bones bones, Vector3 target, float torsoWeight, float headWeight,
                             float shortBy, SO_GrabGestureConfig config)
    {
        if (body == null || bones == null || config == null) return;
        if (torsoWeight <= 0f && headWeight <= 0f) return;

        ArmReachIK.BodyAxes(body, out Vector3 right, out Vector3 up, out Vector3 forward);

        // Measured from the chest (the top of the spine), where the turn reads from.
        Transform chest = bones.Spine != null && bones.Spine.Length > 0 ? bones.Spine[bones.Spine.Length - 1] : bones.Neck;
        if (chest == null) return;

        Angles(chest.position, target, right, up, forward, out float yaw, out float pitch);

        float torsoYaw = Mathf.Clamp(yaw * config.TorsoFollow, -config.TorsoMaxYaw, config.TorsoMaxYaw) * Mathf.Clamp01(torsoWeight);
        float torsoPitch = Mathf.Clamp(pitch * config.TorsoFollow, -config.TorsoMaxPitchDown, config.TorsoMaxPitchUp);

        // Leaning in: a forward bend for what the arm is short of. Forward is a negative pitch.
        float lean = Mathf.Min(Mathf.Max(0f, shortBy) * config.ReachLeanPerMetre, config.ReachLeanMaxDegrees);
        torsoPitch = (torsoPitch - lean) * Mathf.Clamp01(torsoWeight);

        if (bones.Spine != null && bones.Spine.Length > 0 && (Mathf.Abs(torsoYaw) > 0.01f || Mathf.Abs(torsoPitch) > 0.01f))
        {
            float share = 1f / bones.Spine.Length;
            Quaternion step = Turn(torsoYaw * share, torsoPitch * share, right, up);
            foreach (Transform bone in bones.Spine)
            {
                bone.rotation = step * bone.rotation;
            }
        }

        // The head's look counts the torso's turn: what is left of it is shared between neck and head.
        float headYaw = Mathf.Clamp(yaw * config.HeadFollow, -config.HeadMaxYaw, config.HeadMaxYaw) * Mathf.Clamp01(headWeight);
        float headPitch = Mathf.Clamp(pitch * config.HeadFollow, -config.HeadMaxPitch, config.HeadMaxPitch) * Mathf.Clamp01(headWeight);
        float restYaw = headYaw - torsoYaw;
        float restPitch = headPitch - torsoPitch;
        if (Mathf.Abs(restYaw) < 0.01f && Mathf.Abs(restPitch) < 0.01f) return;

        if (bones.Neck != null && bones.Head != null)
        {
            bones.Neck.rotation = Turn(restYaw * NeckShare, restPitch * NeckShare, right, up) * bones.Neck.rotation;
            bones.Head.rotation = Turn(restYaw * (1f - NeckShare), restPitch * (1f - NeckShare), right, up) * bones.Head.rotation;
        }
        else
        {
            Transform only = bones.Head != null ? bones.Head : bones.Neck;
            if (only != null) only.rotation = Turn(restYaw, restPitch, right, up) * only.rotation;
        }
    }

    /// <summary>Round (yaw, + to the right) and up (pitch, + upward) from <paramref name="from"/> to the
    /// target, in degrees, in the body's level frame.</summary>
    private static void Angles(Vector3 from, Vector3 target, Vector3 right, Vector3 up, Vector3 forward,
                               out float yaw, out float pitch)
    {
        Vector3 to = target - from;
        float x = Vector3.Dot(to, right);
        float y = Vector3.Dot(to, up);
        float z = Vector3.Dot(to, forward);
        yaw = Mathf.Atan2(x, z) * Mathf.Rad2Deg;
        pitch = Mathf.Atan2(y, Mathf.Sqrt(x * x + z * z)) * Mathf.Rad2Deg;
    }

    // Yaw about the world's up, + to the right; pitch about the body's right, + up (a positive turn
    // about right tips forward down, so it is negated).
    private static Quaternion Turn(float yaw, float pitch, Vector3 right, Vector3 up) =>
        Quaternion.AngleAxis(yaw, up) * Quaternion.AngleAxis(-pitch, right);

    private static Transform FindDeep(Transform parent, string boneName)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child.name == boneName) return child;

            Transform deeper = FindDeep(child, boneName);
            if (deeper != null) return deeper;
        }
        return null;
    }
}
