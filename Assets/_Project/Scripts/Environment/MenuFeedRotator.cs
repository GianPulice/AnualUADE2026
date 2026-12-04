using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Rotates the places of <see cref="SO_MenuCameraFeeds"/> across the main menu's monitors. The
/// places off screen wait in a queue: a monitor that switches takes the one that has waited longest
/// and sends its own to the back, so two monitors never show the same place and every place gets
/// air time.
///
/// Out of Play it only shows the starting layout, so the room can be dressed and framed with the
/// pictures on the screens.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class MenuFeedRotator : MonoBehaviour
{
    [SerializeField] private SO_MenuCameraFeeds feeds;

    [Tooltip("Top row left to right, then the bottom row: the order the first feeds fill them in.")]
    [SerializeField] private MenuMonitorScreen[] screens = new MenuMonitorScreen[0];

    private readonly Queue<int> waiting = new Queue<int>();
    private int[] onScreen = new int[0];
    private int lastSwitched = -1;
    private CancellationTokenSource running;

    private void OnEnable()
    {
        if (!ShowStartingLayout() || !Application.isPlaying || waiting.Count == 0) return;

        running = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
        RotateAsync(running.Token).Forget();
    }

    private void OnDisable()
    {
        running?.Cancel();
        running?.Dispose();
        running = null;
    }

    private bool ShowStartingLayout()
    {
        waiting.Clear();
        lastSwitched = -1;
        if (feeds == null || feeds.Feeds.Length == 0 || screens.Length == 0) return false;

        onScreen = new int[screens.Length];
        for (int i = 0; i < screens.Length; i++)
        {
            onScreen[i] = i % feeds.Feeds.Length;
            if (screens[i] == null) continue;
            screens[i].Show(feeds.Feeds[onScreen[i]].picture);
            screens[i].SetStatic(0f);
        }

        for (int i = screens.Length; i < feeds.Feeds.Length; i++) waiting.Enqueue(i);
        return true;
    }

    private async UniTaskVoid RotateAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            await UniTask.Delay(TimeSpan.FromSeconds(feeds.NextWaitSeconds()),
                                DelayType.UnscaledDeltaTime, cancellationToken: token);

            int screen = PickScreenToSwitch();
            if (screens[screen] == null) continue;

            await SwitchAsync(screen, token);
        }
    }

    /// <summary>
    /// Which monitor changes next. Any index into <see cref="screens"/>;
    /// <see cref="lastSwitched"/> is the one that changed the previous time (-1 the first time).
    /// </summary>
    // TODO(design): this decides how "alive" the wall feels. Placeholder: any monitor but the last.
    private int PickScreenToSwitch()
    {
        if (screens.Length < 2) return 0;
        if (lastSwitched < 0) return UnityEngine.Random.Range(0, screens.Length);

        int pick = UnityEngine.Random.Range(0, screens.Length - 1);
        return pick >= lastSwitched ? pick + 1 : pick;
    }

    private UniTask SwitchAsync(int screen, CancellationToken token)
    {
        int next = waiting.Dequeue();
        waiting.Enqueue(onScreen[screen]);
        onScreen[screen] = next;
        lastSwitched = screen;
        return screens[screen].ChangeAsync(feeds.Feeds[next].picture, feeds.StaticSeconds, token);
    }
}
