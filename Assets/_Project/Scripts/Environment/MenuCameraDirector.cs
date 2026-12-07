using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>Places of the menu room the camera can go to. Append only: scenes store the number.</summary>
public enum EMenuView
{
    Home,
    NewGame,
    LoadGame,
    Settings,
    Exit,
    /// <summary>Into the Load Game monitor, when a saved run is loaded.</summary>
    IntoSaved
}

/// <summary>
/// Moves the main menu camera between the views of the room, one CinemachineCamera each (frame a
/// view by moving its camera). Every move takes the same time whatever the distance, and one in
/// progress cannot be cut: asking again meanwhile is ignored. A view may be reached through another
/// camera, half the time for each leg: turning the head before getting up and walking.
/// </summary>
[DisallowMultipleComponent]
public class MenuCameraDirector : MonoBehaviour
{
    [Serializable]
    private struct ViewCamera
    {
        public EMenuView view;
        public CinemachineCamera camera;

        [Tooltip("Optional. Camera passed through on the way to this view.")]
        public CinemachineCamera passThrough;
    }

    private const int LivePriority = 20;
    private const int IdlePriority = 0;

    /// <summary>The director of the loaded menu room; null when the menu runs without it.</summary>
    public static MenuCameraDirector Current { get; private set; }

    [Tooltip("Brain of the menu camera. Its default blend is set from Move Seconds.")]
    [SerializeField] private CinemachineBrain brain;

    [SerializeField] private ViewCamera[] views = new ViewCamera[0];

    [Tooltip("Seconds of every move between two views.")]
    [SerializeField, Min(0.1f)] private float moveSeconds = 1.4f;

    public bool IsMoving { get; private set; }
    public EMenuView View { get; private set; } = EMenuView.Home;

    private void OnEnable()
    {
        Current = this;
        View = EMenuView.Home;
        IsMoving = false;

        // Settings pauses the game while it is open.
        if (brain != null) brain.IgnoreTimeScale = true;

        SetBlendSeconds(moveSeconds);
        Raise(Find(View).camera);
    }

    private void OnDisable()
    {
        if (Current == this) Current = null;
    }

    /// <summary>Goes to a view and returns once the camera has arrived. Ignored while moving.</summary>
    public async UniTask MoveToAsync(EMenuView view, CancellationToken token)
    {
        if (IsMoving || view == View) return;

        IsMoving = true;
        try
        {
            View = view;
            ViewCamera target = Find(view);

            if (target.passThrough != null)
            {
                await BlendToAsync(target.passThrough, moveSeconds * 0.5f, token);
                await BlendToAsync(target.camera, moveSeconds * 0.5f, token);
            }
            else
            {
                await BlendToAsync(target.camera, moveSeconds, token);
            }
        }
        finally
        {
            IsMoving = false;
        }
    }

    private async UniTask BlendToAsync(CinemachineCamera live, float seconds, CancellationToken token)
    {
        SetBlendSeconds(seconds);
        Raise(live);
        // The brain starts its blend in its LateUpdate, a frame after the priorities change.
        await UniTask.NextFrame(token);
        await UniTask.Delay(TimeSpan.FromSeconds(seconds), DelayType.UnscaledDeltaTime, cancellationToken: token);
    }

    private void SetBlendSeconds(float seconds)
    {
        if (brain != null)
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, seconds);
    }

    private ViewCamera Find(EMenuView view)
    {
        foreach (ViewCamera entry in views)
            if (entry.view == view) return entry;

        return default;
    }

    private void Raise(CinemachineCamera live)
    {
        foreach (ViewCamera entry in views)
        {
            SetPriority(entry.camera, live);
            SetPriority(entry.passThrough, live);
        }
    }

    private static void SetPriority(CinemachineCamera camera, CinemachineCamera live)
    {
        if (camera != null) camera.Priority = camera == live ? LivePriority : IdlePriority;
    }
}
