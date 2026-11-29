using UnityEngine;

/// <summary>
/// The hand at the end of the player's reach: the palm turned to face what it takes, and the fingers
/// closing on it. Applied after <see cref="ArmReachIK"/> has bent the arm, over whatever the clip gave
/// the wrist and the fingers, with a weight, so at 0 the hand is exactly as animated.
///
/// THE RIG'S AXES ARE NOT ASSUMED. Which local axis of a bone points out of the palm depends on how
/// the model was exported (and is mirrored between the hands), so the palm is measured off the bones
/// every frame instead: the fingers' direction is wrist to middle-finger knuckle, across the palm is
/// pinky knuckle to index knuckle, and the palm's normal follows from the two, with the side's sign.
/// Every turn is then done in world space around those measured directions.
/// </summary>
public static class HandPose
{
    /// <summary>The bones of one hand, found by name. Fingers are index, middle, ring and pinky,
    /// three joints each, knuckle first; the thumb is left as animated.</summary>
    public sealed class Bones
    {
        public bool IsLeft;
        public Transform Hand;
        public Transform[][] Fingers;

        public bool IsComplete
        {
            get
            {
                if (Hand == null || Fingers == null || Fingers.Length < 4) return false;
                foreach (Transform[] finger in Fingers)
                {
                    if (finger == null || finger.Length == 0 || finger[0] == null) return false;
                }
                return true;
            }
        }
    }

    private static readonly string[] FingerNames = { "Index", "Middle", "Ring", "Pinky" };

    // How much of the curl each joint takes, knuckle to tip: the middle joint closes most.
    private static readonly float[] CurlShare = { 0.8f, 1f, 0.7f };

    /// <summary>
    /// Finds the hand's bones under <paramref name="root"/> as <c>prefix + side + "Hand"</c> and
    /// <c>prefix + side + "Hand" + finger + 1..3</c> (Mixamo's naming). Missing tip joints are fine;
    /// a missing knuckle leaves the hand incomplete, and then nothing here touches it.
    /// </summary>
    public static Bones Find(Transform root, string prefix, bool isLeft)
    {
        string side = isLeft ? "Left" : "Right";
        var bones = new Bones
        {
            IsLeft = isLeft,
            Hand = FindDeep(root, prefix + side + "Hand"),
            Fingers = new Transform[FingerNames.Length][],
        };

        for (int f = 0; f < FingerNames.Length; f++)
        {
            var joints = new System.Collections.Generic.List<Transform>(3);
            for (int j = 1; j <= 3; j++)
            {
                Transform joint = bones.Hand != null ? FindDeep(bones.Hand, prefix + side + "Hand" + FingerNames[f] + j) : null;
                if (joint == null) break;
                joints.Add(joint);
            }
            bones.Fingers[f] = joints.ToArray();
        }

        return bones;
    }

    /// <summary>
    /// The palm's frame, measured: <paramref name="fingers"/> from the wrist toward the middle
    /// knuckle, <paramref name="palm"/> out of the palm (the way it would press on a table).
    /// </summary>
    public static bool TryPalmFrame(Bones bones, out Vector3 fingers, out Vector3 palm)
    {
        fingers = palm = Vector3.zero;
        if (bones == null || !bones.IsComplete) return false;

        Vector3 wrist = bones.Hand.position;
        fingers = bones.Fingers[1][0].position - wrist;
        Vector3 across = bones.Fingers[0][0].position - bones.Fingers[3][0].position;   // pinky to index
        if (fingers.sqrMagnitude < 1e-8f || across.sqrMagnitude < 1e-8f) return false;

        // Left hand, palm down, fingers ahead: the index is on the right, so across x fingers points
        // down, out of the palm. The right hand is its mirror image, and the order flips.
        palm = bones.IsLeft ? Vector3.Cross(across, fingers) : Vector3.Cross(fingers, across);
        if (palm.sqrMagnitude < 1e-8f) return false;

        fingers.Normalize();
        palm.Normalize();
        return true;
    }

    /// <summary>
    /// Turns the wrist so the palm faces <paramref name="palmFacing"/> (a direction, world space),
    /// by <paramref name="weight"/> and never by more than <paramref name="maxDegrees"/>.
    /// </summary>
    public static void AlignPalm(Bones bones, Vector3 palmFacing, float weight, float maxDegrees)
    {
        if (weight <= 0f || maxDegrees <= 0f || palmFacing.sqrMagnitude < 1e-8f) return;
        if (!TryPalmFrame(bones, out _, out Vector3 palm)) return;

        Quaternion turn = Quaternion.FromToRotation(palm, palmFacing.normalized);
        turn.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > 180f) angle -= 360f;
        if (Mathf.Abs(angle) < 0.01f || axis.sqrMagnitude < 1e-8f) return;

        float applied = Mathf.Clamp(angle, -maxDegrees, maxDegrees) * Mathf.Clamp01(weight);
        bones.Hand.rotation = Quaternion.AngleAxis(applied, axis) * bones.Hand.rotation;
    }

    /// <summary>
    /// Closes every finger toward the palm by <paramref name="degrees"/> per joint (shared out by
    /// <see cref="CurlShare"/>), scaled by <paramref name="weight"/>. Each joint turns about the axis
    /// across the palm, knuckle first, so the joints after it are carried along.
    /// </summary>
    public static void Curl(Bones bones, float degrees, float weight)
    {
        if (weight <= 0f || degrees <= 0f) return;
        if (!TryPalmFrame(bones, out Vector3 fingers, out Vector3 palm)) return;

        // Turning the fingers' direction about fingers x palm by a positive angle takes it toward
        // the palm side: that is a fist closing.
        Vector3 axis = Vector3.Cross(fingers, palm).normalized;
        float amount = degrees * Mathf.Clamp01(weight);

        foreach (Transform[] finger in bones.Fingers)
        {
            for (int j = 0; j < finger.Length; j++)
            {
                float share = CurlShare[Mathf.Min(j, CurlShare.Length - 1)];
                finger[j].rotation = Quaternion.AngleAxis(amount * share, axis) * finger[j].rotation;
            }
        }
    }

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
