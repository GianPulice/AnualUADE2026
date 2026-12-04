using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// One-click setup for the player's fall (see PlayerStateManager.UpdateFalling): the free fall
/// into the bag pit at the start of Zona 2, or any other drop deeper than the ground probe reaches.
///
/// Falling.fbx is Mixamo's "Falling Flat Impact": the body drops face down, hits the floor around
/// 0.37 s and lies there. It was exported with the same other rig upload as the stand-ups, so its
/// bones are named "mixamorig8:*" while the player's are "mixamorig:*" and a Generic Animator would
/// bind none of its curves. This builds two clips with the paths renamed, next to the FBX:
///   - "Falling (Player Rig)": the part in the air, up to <see cref="ImpactLead"/> above the floor.
///     It plays once and holds its last frame however long the fall lasts; the Hips stay at Idle's
///     height, so the body hangs on the capsule and not at its feet.
///   - "Falling Impact (Player Rig)": from there to the end, the body hitting the floor and lying
///     still. Its Hips end exactly on "Init Stand Up (Player Rig)"'s first frame, which is the same
///     face-down pose, so the stand-up picks up from the floor without a pop.
/// Both keep every bone's rotation and only the Hips' position; scales and root curves are dropped.
///
/// In PlayerController it adds the "isFalling" and "isKnockedDown" bools and:
///   Idle / Walking / Running → Falling            on isFalling (checked before their own transitions)
///   Falling → Falling Impact                       when isFalling clears with isKnockedDown set
///   Falling → Idle                                 when isFalling clears without it (a short drop)
///   Falling Impact → Idle                          only if isKnockedDown clears with the body still
///                                                  there (a capture, a skip): normally the script
///                                                  cross-fades it into Fall Stand Up first.
///   Fall Stand Up → Idle                           exit time: Init Stand Up's clip at the speed of
///                                                  the "fallStandUpSpeed" float, so getting up
///                                                  after a fall is quicker than the wake-up.
///
/// Idempotent: the clips are rewritten in place (same GUID), the states and parameters are reused
/// and only the transitions into and out of the two states are rebuilt. Nothing else is touched.
/// Runs by itself after a compile whenever PlayerController is missing a state; the menu item
/// re-runs it by hand.
/// </summary>
[InitializeOnLoad]
public static class PlayerFallingSetup
{
    static PlayerFallingSetup()
    {
        // delayCall: the AssetDatabase is not ready to load or write assets inside InitializeOnLoad.
        EditorApplication.delayCall += RunIfMissing;
    }

    private const string AnimFolder = "Assets/_Project/Art/Animations/Animations_Mixamo/Player Animations/";
    private const string ControllerPath = AnimFolder + "PlayerController.controller";
    private const string FbxPath = AnimFolder + "Falling.fbx";
    private const string IdleFbxPath = AnimFolder + "Idle.fbx";
    private const string InitStandUpClipPath = AnimFolder + "Init Stand Up (Player Rig).anim";
    private const string AirClipName = "Falling (Player Rig)";
    private const string ImpactClipName = "Falling Impact (Player Rig)";

    // Must match PlayerStateManager.FALLING_PARAM / KNOCKED_DOWN_PARAM / FALL_STAND_UP_SPEED_PARAM.
    private const string FallingParam = "isFalling";
    private const string KnockedDownParam = "isKnockedDown";
    private const string FallStandUpSpeedParam = "fallStandUpSpeed";

    private const string FallingStateName = "Falling";
    private const string ImpactStateName = "Falling Impact";
    // Must match PlayerStateManager.fallStandUpState. Init Stand Up's clip in a state of its own,
    // so it can play faster after a fall without touching the level-start wake-up.
    private const string FallStandUpStateName = "Fall Stand Up";
    private static readonly Vector3 FallStandUpStatePosition = new Vector3(760f, 620f, 0f);
    private const float StandUpBlendOut = 0.2f;
    private const string IdleStateName = "Idle";
    private static readonly string[] EntryStateNames = { "Idle", "Walking", "Running" };
    private static readonly Vector3 FallingStatePosition = new Vector3(500f, 520f, 0f);
    private static readonly Vector3 ImpactStatePosition = new Vector3(500f, 620f, 0f);

    /// <summary>The impact clip starts when the Hips are this far above where they come to rest.</summary>
    private const float ImpactLead = 0.3f;

    // Blends, in seconds: into the fall, into the impact on touchdown, and back to Idle.
    private const float BlendIn = 0.2f;
    private const float BlendImpact = 0.1f;
    private const float BlendOut = 0.12f;
    private const float BlendAbort = 0.3f;

    private const string HipsName = "mixamorig:Hips";
    private static readonly Regex RigPrefix = new Regex(@"mixamorig\d+:");
    private static readonly string[] PositionProps = { "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z" };

    private static void RunIfMissing()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;

        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null || controller.layers.Length == 0) return;
        if (AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath) == null) return;

        AnimatorStateMachine machine = controller.layers[0].stateMachine;

        // Without what Setup builds from it cannot finish, and the states would stay missing: it
        // would run again, rewrite the clips and save, on every compile. Left to the menu item,
        // whose errors say what to run first.
        if (FindState(machine, IdleStateName) == null ||
            AssetDatabase.LoadAssetAtPath<AnimationClip>(InitStandUpClipPath) == null) return;

        if (FindState(machine, FallingStateName) == null || FindState(machine, ImpactStateName) == null ||
            FindState(machine, FallStandUpStateName) == null)
        {
            Debug.Log("[PlayerFallingSetup] Fall states missing from PlayerController, setting them up.");
            Setup();
        }
    }

    [MenuItem("Tools/Player/Setup Falling Animation")]
    public static void Setup()
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
        {
            Debug.LogError($"[PlayerFallingSetup] No AnimatorController at {ControllerPath}.");
            return;
        }

        AnimationClip source = LoadFbxClip(FbxPath);
        if (source == null)
        {
            Debug.LogError($"[PlayerFallingSetup] No animation clip in {FbxPath}.");
            return;
        }

        if (!BuildClips(source, out AnimationClip air, out AnimationClip impact)) return;

        EnsureParameter(controller, FallingParam, AnimatorControllerParameterType.Bool);
        EnsureParameter(controller, KnockedDownParam, AnimatorControllerParameterType.Bool);
        EnsureParameter(controller, FallStandUpSpeedParam, AnimatorControllerParameterType.Float);
        BuildStates(controller, air, impact);
        BuildFallStandUp(controller);

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Debug.Log("[PlayerFallingSetup] Done.");
    }

    // ── Clips ────────────────────────────────────────────────────────────────────────────

    private static bool BuildClips(AnimationClip source, out AnimationClip air, out AnimationClip impact)
    {
        air = impact = null;

        var rotations = new List<(EditorCurveBinding binding, AnimationCurve curve)>();
        var hips = new Dictionary<string, AnimationCurve>();
        string hipsPath = HipsName;

        foreach (EditorCurveBinding sourceBinding in AnimationUtility.GetCurveBindings(source))
        {
            EditorCurveBinding binding = sourceBinding;
            binding.path = RigPrefix.Replace(binding.path, "mixamorig:");
            if (binding.type != typeof(Transform)) continue;

            // The root node would move the whole model, not a bone.
            if (string.IsNullOrEmpty(binding.path)) continue;
            if (binding.propertyName.StartsWith("m_LocalScale")) continue;

            AnimationCurve curve = AnimationUtility.GetEditorCurve(source, sourceBinding);
            if (binding.propertyName.StartsWith("m_LocalPosition"))
            {
                if (binding.path != HipsName && !binding.path.EndsWith("/" + HipsName)) continue;
                hipsPath = binding.path;
                hips[binding.propertyName] = curve;
                continue;
            }

            rotations.Add((binding, curve));
        }

        if (!hips.TryGetValue("m_LocalPosition.y", out AnimationCurve hipsY))
        {
            Debug.LogError("[PlayerFallingSetup] Falling.fbx has no Hips height curve; cannot find the impact.");
            return false;
        }

        float length = source.length;
        float impactAt = FindImpactStart(hipsY, length);
        Debug.Log($"[PlayerFallingSetup] Impact clip starts at {impactAt:F2}s of {length:F2}s.");

        // Where the Hips must end: on Init Stand Up's first frame, so it takes over from the floor.
        Vector3 rest = ReadHipsPosition(AssetDatabase.LoadAssetAtPath<AnimationClip>(InitStandUpClipPath), 0f);
        Vector3 idle = ReadHipsPosition(LoadFbxClip(IdleFbxPath), 0f);
        if (float.IsNaN(rest.y))
        {
            Debug.LogWarning("[PlayerFallingSetup] No 'Init Stand Up (Player Rig)' clip: the impact is lined up " +
                             "with nothing and the stand-up may pop. Run Tools > Player > Setup Stand-Up Animations first.");
        }

        var offset = new Vector3[2];
        for (int axis = 0; axis < 3; axis++)
        {
            float end = hips.TryGetValue(PositionProps[axis], out AnimationCurve c) ? c.Evaluate(length) : 0f;
            float delta = float.IsNaN(rest[axis]) ? 0f : rest[axis] - end;
            offset[0][axis] = delta;
            offset[1][axis] = delta;
        }

        air = new AnimationClip { name = AirClipName, frameRate = source.frameRate };
        impact = new AnimationClip { name = ImpactClipName, frameRate = source.frameRate };

        foreach ((EditorCurveBinding binding, AnimationCurve curve) in rotations)
        {
            AnimationUtility.SetEditorCurve(air, binding, Segment(curve, 0f, impactAt, 0f));
            AnimationUtility.SetEditorCurve(impact, binding, Segment(curve, impactAt, length, 0f));
        }

        for (int axis = 0; axis < 3; axis++)
        {
            if (!hips.TryGetValue(PositionProps[axis], out AnimationCurve curve)) continue;
            EditorCurveBinding binding = EditorCurveBinding.FloatCurve(hipsPath, typeof(Transform), PositionProps[axis]);

            // In the air the body hangs at standing height, centred on the capsule: the clip's own
            // drop is the fall the physics already does.
            AnimationCurve airCurve = axis == 1 && !float.IsNaN(idle.y)
                ? AnimationCurve.Constant(0f, impactAt, idle.y)
                : Segment(curve, 0f, impactAt, offset[0][axis]);
            AnimationUtility.SetEditorCurve(air, binding, airCurve);
            AnimationUtility.SetEditorCurve(impact, binding, Segment(curve, impactAt, length, offset[1][axis]));
        }

        SetSettings(air, impactAt);
        SetSettings(impact, length - impactAt);

        air = SaveClip(air, AnimFolder + AirClipName + ".anim");
        impact = SaveClip(impact, AnimFolder + ImpactClipName + ".anim");
        return true;
    }

    /// <summary>First time the Hips are within <see cref="ImpactLead"/> of their final height.</summary>
    private static float FindImpactStart(AnimationCurve hipsY, float length)
    {
        float rest = hipsY.Evaluate(length);
        const float step = 1f / 60f;
        for (float t = 0f; t < length; t += step)
        {
            if (hipsY.Evaluate(t) - rest <= ImpactLead) return Mathf.Max(t, step);
        }
        return length * 0.25f;
    }

    /// <summary>The part of <paramref name="curve"/> between <paramref name="start"/> and
    /// <paramref name="end"/>, moved to start at 0 and shifted by <paramref name="offset"/>.</summary>
    private static AnimationCurve Segment(AnimationCurve curve, float start, float end, float offset)
    {
        var keys = new List<Keyframe> { new Keyframe(0f, curve.Evaluate(start) + offset) };
        foreach (Keyframe key in curve.keys)
        {
            if (key.time <= start + 0.0001f || key.time >= end - 0.0001f) continue;
            Keyframe k = key;
            k.time -= start;
            k.value += offset;
            keys.Add(k);
        }
        keys.Add(new Keyframe(end - start, curve.Evaluate(end) + offset));
        return new AnimationCurve(keys.ToArray());
    }

    private static void SetSettings(AnimationClip clip, float length)
    {
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        settings.startTime = 0f;
        settings.stopTime = length;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
    }

    /// <summary>Hips position at <paramref name="time"/>. NaN components where there is no curve.</summary>
    private static Vector3 ReadHipsPosition(AnimationClip clip, float time)
    {
        var result = new Vector3(float.NaN, float.NaN, float.NaN);
        if (clip == null) return result;

        foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
        {
            string path = RigPrefix.Replace(binding.path, "mixamorig:");
            if (binding.type != typeof(Transform) || !(path == HipsName || path.EndsWith("/" + HipsName))) continue;

            float value = AnimationUtility.GetEditorCurve(clip, binding).Evaluate(time);
            switch (binding.propertyName)
            {
                case "m_LocalPosition.x": result.x = value; break;
                case "m_LocalPosition.y": result.y = value; break;
                case "m_LocalPosition.z": result.z = value; break;
            }
        }
        return result;
    }

    private static AnimationClip LoadFbxClip(string fbxPath)
    {
        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
        {
            if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__")) return clip;
        }
        return null;
    }

    /// <summary>Overwrites an existing asset in place, so its GUID — and the state using it — survive.</summary>
    private static AnimationClip SaveClip(AnimationClip clip, string path)
    {
        AnimationClip existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(clip, path);
            return clip;
        }

        EditorUtility.CopySerialized(clip, existing);
        EditorUtility.SetDirty(existing);
        return existing;
    }

    // ── Controller ───────────────────────────────────────────────────────────────────────

    private static void EnsureParameter(AnimatorController controller, string name, AnimatorControllerParameterType type)
    {
        foreach (AnimatorControllerParameter p in controller.parameters)
        {
            if (p.name == name) return;
        }

        // Floats default to 1: a speed multiplier left unset plays the clip as authored.
        var parameter = new AnimatorControllerParameter { name = name, type = type, defaultFloat = 1f };
        controller.AddParameter(parameter);
    }

    /// <summary>
    /// "Fall Stand Up": Init Stand Up's clip, its speed scaled by fallStandUpSpeed (which
    /// PlayerStateManager sets from the seconds it should last), out only by exit time into Idle.
    /// </summary>
    private static void BuildFallStandUp(AnimatorController controller)
    {
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState idle = FindState(machine, IdleStateName);
        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(InitStandUpClipPath);
        if (idle == null || clip == null)
        {
            Debug.LogError("[PlayerFallingSetup] Needs PlayerController's Idle state and 'Init Stand Up (Player Rig)'. " +
                           "Run Tools > Player > Setup Stand-Up Animations first.");
            return;
        }

        AnimatorState state = GetOrAddState(machine, FallStandUpStateName, FallStandUpStatePosition, clip, idle);
        state.speedParameterActive = true;
        state.speedParameter = FallStandUpSpeedParam;

        ClearTransitions(state);
        AnimatorStateTransition toIdle = state.AddTransition(idle);
        toIdle.hasExitTime = true;
        toIdle.exitTime = 1f;
        toIdle.hasFixedDuration = true;
        toIdle.duration = StandUpBlendOut;
        EditorUtility.SetDirty(state);
    }

    private static void BuildStates(AnimatorController controller, AnimationClip air, AnimationClip impact)
    {
        AnimatorStateMachine machine = controller.layers[0].stateMachine;

        AnimatorState idle = FindState(machine, IdleStateName);
        if (idle == null)
        {
            Debug.LogError($"[PlayerFallingSetup] PlayerController has no '{IdleStateName}' state to land into.");
            return;
        }

        AnimatorState falling = GetOrAddState(machine, FallingStateName, FallingStatePosition, air, idle);
        AnimatorState landed = GetOrAddState(machine, ImpactStateName, ImpactStatePosition, impact, idle);

        // Falling: the impact first, so a knockdown never takes the plain landing.
        ClearTransitions(falling);
        AnimatorStateTransition toImpact = AddTransition(falling, landed, BlendImpact);
        toImpact.AddCondition(AnimatorConditionMode.IfNot, 0f, FallingParam);
        toImpact.AddCondition(AnimatorConditionMode.If, 0f, KnockedDownParam);
        AnimatorStateTransition land = AddTransition(falling, idle, BlendOut);
        land.AddCondition(AnimatorConditionMode.IfNot, 0f, FallingParam);
        land.AddCondition(AnimatorConditionMode.IfNot, 0f, KnockedDownParam);

        // Falling Impact: holds on the floor. PlayerStateManager cross-fades it into Init Stand Up;
        // this is only the way out when the knockdown is dropped with the body still lying there.
        ClearTransitions(landed);
        AnimatorStateTransition abort = AddTransition(landed, idle, BlendAbort);
        abort.AddCondition(AnimatorConditionMode.IfNot, 0f, KnockedDownParam);

        foreach (string name in EntryStateNames)
        {
            AnimatorState state = FindState(machine, name);
            if (state == null)
            {
                Debug.LogWarning($"[PlayerFallingSetup] No '{name}' state in PlayerController; it will not go into the fall.");
                continue;
            }

            foreach (AnimatorStateTransition old in state.transitions)
            {
                if (old.destinationState == falling) state.RemoveTransition(old);
            }

            AnimatorStateTransition fall = AddTransition(state, falling, BlendIn);
            fall.AddCondition(AnimatorConditionMode.If, 0f, FallingParam);

            var ordered = new List<AnimatorStateTransition> { fall };
            foreach (AnimatorStateTransition t in state.transitions)
            {
                if (t != fall) ordered.Add(t);
            }
            state.transitions = ordered.ToArray();
            EditorUtility.SetDirty(state);
        }

        EditorUtility.SetDirty(falling);
        EditorUtility.SetDirty(landed);
    }

    private static AnimatorState GetOrAddState(AnimatorStateMachine machine, string name, Vector3 position,
                                               AnimationClip clip, AnimatorState like)
    {
        AnimatorState state = FindState(machine, name) ?? machine.AddState(name, position);
        state.motion = clip;
        state.speed = 1f;
        state.writeDefaultValues = like.writeDefaultValues;
        return state;
    }

    private static void ClearTransitions(AnimatorState state)
    {
        foreach (AnimatorStateTransition old in state.transitions) state.RemoveTransition(old);
    }

    private static AnimatorStateTransition AddTransition(AnimatorState from, AnimatorState to, float blend)
    {
        AnimatorStateTransition t = from.AddTransition(to);
        t.hasExitTime = false;
        t.hasFixedDuration = true;
        t.duration = blend;
        t.interruptionSource = TransitionInterruptionSource.None;
        return t;
    }

    private static AnimatorState FindState(AnimatorStateMachine machine, string stateName)
    {
        foreach (ChildAnimatorState child in machine.states)
        {
            if (child.state.name == stateName) return child.state;
        }
        return null;
    }
}
