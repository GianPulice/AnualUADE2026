using UnityEngine;

/// <summary>
/// One frame of the player's grab reach: where the arm's hand and elbow go at a given moment of the
/// gesture, and the bending of the arm to them (<see cref="ArmReachIK"/>). Stateless and with no
/// MonoBehaviour in it, so <see cref="PlayerGrabGesture"/> drives it every LateUpdate and an editor
/// check can drive it too, on a prefab that is not running.
///
/// The SHAPE of the motion is the grab clip's own, baked into <see cref="SO_GrabGestureConfig"/>: the
/// hand follows the clip's path (mirrored for the right arm) and is pulled toward the object, so at
/// the peak the hand is on the object and anywhere else it is on the clip's arc. The CLOCK is not the
/// clip's: the caller says where on the path the hand is (<c>pathProgress</c>) and how far it has been
/// pulled onto the object (<c>pull</c>), see <see cref="PlayerGrabGesture"/>.
///
/// THE ARM CAN NEVER GO BEHIND THE BODY: the direction to the object is clamped to
/// <see cref="SO_GrabGestureConfig.MaxAngleFromBody"/> either side of where the body faces, and past
/// that angle the whole reach fades out (the arm goes back to the walking pose).
/// </summary>
public static class ArmReach
{
    /// <summary>Where the profile peaks (0 to 1): the moment the hand is on the object.</summary>
    public static float PeakProgress(AnimationCurve profile)
    {
        if (profile == null || profile.length == 0) return 0.5f;

        const int steps = 64;
        float best = 0f, bestValue = float.MinValue;
        for (int i = 0; i <= steps; i++)
        {
            float u = i / (float)steps;
            float value = profile.Evaluate(u);
            if (value > bestValue) { bestValue = value; best = u; }
        }
        return best;
    }

    /// <summary>
    /// Where the main reach starts (0 to 1): the last low point of the profile before its peak. The
    /// clip lifts the arm a little and drops it again before it really reaches; that wind-up is what
    /// read as hesitation, so the reach is played from here.
    /// </summary>
    public static float MainReachStart(AnimationCurve profile, float peakProgress)
    {
        if (profile == null || profile.length == 0) return 0f;

        const int steps = 64;
        int peakStep = Mathf.Clamp(Mathf.RoundToInt(peakProgress * steps), 0, steps);
        float start = 0f;
        float lowest = profile.Evaluate(0f);

        // Walking back from the peak, the profile only falls until the dip; the first rise met on
        // the way back is the end of the wind-up.
        float previous = profile.Evaluate(peakStep / (float)steps);
        for (int i = peakStep - 1; i >= 0; i--)
        {
            float u = i / (float)steps;
            float value = profile.Evaluate(u);
            if (value > previous + 1e-4f) break;
            previous = value;
            start = u;
            lowest = value;
        }

        // A profile with no wind-up runs back to 0, which is the whole of it: fine.
        return lowest < 0.5f ? start : 0f;
    }

    /// <summary>
    /// How much of the reach survives the angle to the object, 0 to 1: 1 in front of the body, fading
    /// to 0 past <see cref="SO_GrabGestureConfig.MaxAngleFromBody"/> over
    /// <see cref="SO_GrabGestureConfig.LetGoDegrees"/>. Shared with the torso turn, so the body lets go
    /// with the arm.
    /// </summary>
    public static float HeldByAngle(Transform body, Vector3 from, Vector3 target, SO_GrabGestureConfig config)
    {
        if (body == null || config == null) return 0f;

        ArmReachIK.BodyAxes(body, out Vector3 right, out _, out Vector3 forward);
        Vector3 toTarget = target - from;
        float yaw = Mathf.Atan2(Vector3.Dot(toTarget, right), Vector3.Dot(toTarget, forward)) * Mathf.Rad2Deg;

        float limit = config.MaxAngleFromBody;
        return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(limit, limit + config.LetGoDegrees, Mathf.Abs(yaw)));
    }

    /// <summary>
    /// Bends one arm for this frame. <paramref name="pathProgress"/> is where on the clip's path the
    /// hand is (0 to 1, the peak at <paramref name="peakProgress"/>), <paramref name="pull"/> how far
    /// it has been taken from that path onto the object (1 = on it), <paramref name="weight"/> the
    /// blend from the animated arm (0 = untouched). Returns the weight that was used, the angle limit
    /// included, for the hand and the body to follow.
    /// </summary>
    public static float Apply(Transform body, Transform upper, Transform fore, Transform hand, bool isLeft,
                              Vector3 target, float pathProgress, float peakProgress, float pull, float weight,
                              SO_GrabGestureConfig config)
    {
        if (body == null || upper == null || fore == null || hand == null || config == null) return 0f;

        ArmReachIK.BodyAxes(body, out Vector3 right, out Vector3 up, out Vector3 forward);

        Vector3 shoulder = upper.position;
        float armLength = (fore.position - shoulder).magnitude + (hand.position - fore.position).magnitude;
        if (armLength < 1e-4f) return 0f;

        // Where the object is, in the body's frame: round (yaw, from straight ahead) and up (pitch).
        Vector3 toTarget = target - shoulder;
        float distance = toTarget.magnitude;
        if (distance < 1e-4f) return 0f;

        float x = Vector3.Dot(toTarget, right);
        float y = Vector3.Dot(toTarget, up);
        float z = Vector3.Dot(toTarget, forward);
        float yaw = Mathf.Atan2(x, z) * Mathf.Rad2Deg;
        float pitch = Mathf.Atan2(y, Mathf.Sqrt(x * x + z * z)) * Mathf.Rad2Deg;

        // Past the limit the reach lets go: the arm goes back to the walking pose instead of being
        // dragged round to something beside or behind the body.
        weight *= HeldByAngle(body, shoulder, target, config);
        if (weight <= 0f) return 0f;

        // And while it does reach, it can only point in front: the direction is clamped to the limit,
        // so the hand has no way to go behind the shoulder, whatever the target does.
        float limit = config.MaxAngleFromBody;
        float yawClamped = Mathf.Clamp(yaw, -limit, limit) * Mathf.Deg2Rad;
        float pitchClamped = Mathf.Clamp(pitch, -85f, 70f) * Mathf.Deg2Rad;
        Vector3 direction = right * (Mathf.Sin(yawClamped) * Mathf.Cos(pitchClamped))
                          + up * Mathf.Sin(pitchClamped)
                          + forward * (Mathf.Cos(yawClamped) * Mathf.Cos(pitchClamped));

        // The wrist stops short of the spot by the hand: the fingers touch it. Out of reach, the arm
        // straightens the rest of the way toward it.
        float wristAt = Mathf.Max(0f, distance - config.WristStandoff);
        float relaxed = armLength * config.MaxReachFraction;
        float stretch = Mathf.Lerp(config.MaxReachFraction, Mathf.Max(config.MaxReachFraction, config.FullStretchFraction),
                                   Mathf.Clamp01((wristAt - relaxed) / config.FullStretchOver));
        float maxFraction = stretch;
        Vector3 reachPoint = shoulder + direction * Mathf.Min(wristAt, armLength * maxFraction);

        Vector3 outward = isLeft ? -right : right;
        Vector3 defaultHint = Vector3.down * config.ElbowDown + outward * config.ElbowOut;

        Vector3 handTarget;
        Vector3 elbowHint;
        pull = Mathf.Clamp01(pull);

        Vector3[] handPath = config.ReachHandPath;
        Vector3[] bendPath = config.ReachElbowBend;
        bool hasPath = handPath != null && bendPath != null && handPath.Length >= 2 && bendPath.Length == handPath.Length;

        if (hasPath)
        {
            // The clip's hand and elbow at this moment, in the body's frame (the clip is the left arm;
            // the right one is its mirror image), scaled to this arm.
            Vector3 handAt = ToWorld(Mirror(ArmReachIK.SamplePath(handPath, pathProgress), isLeft), right, up, forward) * armLength;
            Vector3 bendAt = ToWorld(Mirror(ArmReachIK.SamplePath(bendPath, pathProgress), isLeft), right, up, forward) * armLength;
            Vector3 handAtPeak = ToWorld(Mirror(ArmReachIK.SamplePath(handPath, peakProgress), isLeft), right, up, forward) * armLength;

            // From the clip's path toward the object, by how far it has been pulled.
            handTarget = shoulder + handAt + (reachPoint - (shoulder + handAtPeak)) * pull;

            // The clip's own bend, with a trace of the default so a straight arm still has a side.
            elbowHint = bendAt + defaultHint.normalized * (0.02f * armLength);
        }
        else
        {
            // No baked path: straight to the object.
            handTarget = reachPoint;
            elbowHint = defaultHint;
            weight *= pull;
        }

        ArmReachIK.Apply(upper, fore, hand, handTarget, elbowHint, maxFraction, weight);
        return weight;
    }

    // The clip is the left arm: for the right one the sideways part flips.
    private static Vector3 Mirror(Vector3 v, bool isLeft) => isLeft ? v : new Vector3(-v.x, v.y, v.z);

    private static Vector3 ToWorld(Vector3 v, Vector3 right, Vector3 up, Vector3 forward) =>
        right * v.x + up * v.y + forward * v.z;
}
