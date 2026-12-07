using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The head of whoever sits at the menu desk, on top of the starting view: it follows the pointer a
/// little, breathes, and turns towards the door while the pointer rests on the right edge (back
/// with the left one). Only the live orientation changes; the camera object stays where it was
/// framed.
/// </summary>
[DisallowMultipleComponent]
public class MenuHeadLook : CinemachineExtension
{
    [Header("Following the pointer")]
    [Tooltip("Degrees sideways and up/down with the pointer at the edge of the screen.")]
    [SerializeField] private Vector2 followDegrees = new Vector2(2.5f, 1.5f);

    [SerializeField, Min(0.1f)] private float followSharpness = 6f;

    [Header("Turning to the door")]
    [Tooltip("Degrees to the right with the head fully turned.")]
    [SerializeField] private float turnDegrees = 107f;

    [Tooltip("Pitch added when fully turned, to lift the eyes from the desk to the door.")]
    [SerializeField] private float turnedPitch = -13f;

    [Tooltip("Part of the screen width, at each side, that turns the head.")]
    [SerializeField, Range(0.01f, 0.3f)] private float edgeWidth = 0.06f;

    [SerializeField, Min(1f)] private float turnDegreesPerSecond = 90f;

    [Header("Breathing")]
    [SerializeField, Min(0f)] private float breathDegrees = 0.2f;
    [SerializeField, Min(0.5f)] private float breathSeconds = 4.5f;

    private Vector2 follow;
    private float turn;

    private void Update()
    {
        if (!Application.isPlaying) return;

        MenuCameraDirector director = MenuCameraDirector.Current;
        bool atHome = director == null || director.View == EMenuView.Home;
        bool moving = director != null && director.IsMoving;

        // Forget the pose once the camera is somewhere else, so coming back looks straight ahead.
        // Not before: the blend out of this view still starts from it.
        if (!atHome && !moving)
        {
            follow = Vector2.zero;
            turn = 0f;
            return;
        }

        // Unscaled: Settings pauses the game.
        float delta = Time.unscaledDeltaTime;
        bool hasPointer = TryReadPointer(out Vector2 pointer);

        if (atHome && !moving)
        {
            float input = hasPointer ? TurnInput(pointer.x) : 0f;
            if (Gamepad.current != null) input += Gamepad.current.rightStick.ReadValue().x;
            turn = Mathf.Clamp(turn + Mathf.Clamp(input, -1f, 1f) * turnDegreesPerSecond * delta, 0f, turnDegrees);
        }

        Vector2 wanted = hasPointer
            ? Vector2.Scale(pointer * 2f - Vector2.one, followDegrees)
            : Vector2.zero;
        follow = Vector2.Lerp(follow, wanted, 1f - Mathf.Exp(-followSharpness * delta));
    }

    /// <summary>
    /// How hard the head turns with the pointer at <paramref name="x"/> (0 = left edge of the
    /// screen, 1 = right edge): -1 full speed to the left, 1 full speed to the right.
    /// </summary>
    // TODO(design): this is the feel of looking around. Now: faster the closer to the edge.
    private float TurnInput(float x)
    {
        if (x > 1f - edgeWidth) return Mathf.InverseLerp(1f - edgeWidth, 1f, x);
        if (x < edgeWidth) return -Mathf.InverseLerp(edgeWidth, 0f, x);
        return 0f;
    }

    /// <summary>The pointer in screen fractions; false with no mouse or with it outside the game.</summary>
    private static bool TryReadPointer(out Vector2 pointer)
    {
        pointer = default;
        if (Mouse.current == null || !Application.isFocused) return false;

        Vector2 position = Mouse.current.position.ReadValue();
        pointer = new Vector2(position.x / Screen.width, position.y / Screen.height);
        return pointer.x >= 0f && pointer.x <= 1f && pointer.y >= 0f && pointer.y <= 1f;
    }

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (!Application.isPlaying || stage != CinemachineCore.Stage.Finalize) return;

        float turned = turnDegrees > 0f ? turn / turnDegrees : 0f;
        float breath = Mathf.Sin(Time.unscaledTime * 2f * Mathf.PI / breathSeconds) * breathDegrees;

        Vector3 euler = state.RawOrientation.eulerAngles;
        float pitch = Mathf.DeltaAngle(0f, euler.x) - follow.y + turnedPitch * turned + breath;
        state.RawOrientation = Quaternion.Euler(pitch, euler.y + follow.x + turn, 0f);
    }
}
