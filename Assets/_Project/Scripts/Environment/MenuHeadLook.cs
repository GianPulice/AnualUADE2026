using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The head of whoever sits at the menu desk, on top of the starting view: it follows the pointer
/// and breathes. Only the live orientation changes; the camera object stays where it was framed.
/// </summary>
[DisallowMultipleComponent]
public class MenuHeadLook : CinemachineExtension
{
    [Header("Following the pointer")]
    [Tooltip("Degrees sideways and up/down with the pointer at the edge of the screen.")]
    [SerializeField] private Vector2 followDegrees = new Vector2(14f, 8f);

    [SerializeField, Min(0.1f)] private float followSharpness = 6f;

    [Header("Breathing")]
    [SerializeField, Min(0f)] private float breathDegrees = 0.2f;
    [SerializeField, Min(0.5f)] private float breathSeconds = 4.5f;

    private Vector2 follow;
    private Quaternion framedPose;
    private bool hasFramedPose;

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
            return;
        }

        // Unscaled: Settings pauses the game.
        Vector2 wanted = TryReadPointer(out Vector2 pointer)
            ? Vector2.Scale(pointer * 2f - Vector2.one, followDegrees)
            : Vector2.zero;
        follow = Vector2.Lerp(follow, wanted, 1f - Mathf.Exp(-followSharpness * Time.unscaledDeltaTime));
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

        float breath = Mathf.Sin(Time.unscaledTime * 2f * Mathf.PI / breathSeconds) * breathDegrees;

        // From the framed pose, not from the state: a camera with no aim keeps last frame's
        // orientation in its state, so adding to it would pile the offset up frame after frame.
        if (!hasFramedPose)
        {
            framedPose = vcam.transform.rotation;
            hasFramedPose = true;
        }
        Vector3 euler = framedPose.eulerAngles;
        float pitch = Mathf.DeltaAngle(0f, euler.x) - follow.y + breath;
        state.RawOrientation = Quaternion.Euler(pitch, euler.y + follow.x, 0f);
    }
}
