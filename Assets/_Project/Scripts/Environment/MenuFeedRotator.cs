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

    [Tooltip("Optional. While it is on, the monitors it takes are left out.")]
    [SerializeField] private MenuConsoleScreen console;

    [Tooltip("How far these monitors are pushed back (darker, grainier), so the ones that are menu " +
             "options stand out. 0 = like the options.")]
    [SerializeField, Range(0f, 1f)] private float pushedBack = 0.6f;

    // The screens that show places: the list above without the console's.
    private readonly List<MenuMonitorScreen> rotating = new List<MenuMonitorScreen>();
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

        // Not isActiveAndEnabled: the console may not have run its OnEnable yet.
        bool consoleOn = console != null && console.enabled && console.gameObject.activeInHierarchy;
        rotating.Clear();
        foreach (MenuMonitorScreen screen in screens)
            if (screen != null && !(consoleOn && console.Takes(screen))) rotating.Add(screen);

        if (feeds == null || feeds.Feeds.Length == 0 || rotating.Count == 0) return false;

        onScreen = new int[rotating.Count];
        for (int i = 0; i < rotating.Count; i++)
        {
            onScreen[i] = i % feeds.Feeds.Length;
            rotating[i].Show(feeds.Feeds[onScreen[i]].picture);
            rotating[i].SetStatic(0f);
            rotating[i].SetPushedBack(pushedBack);
        }

        for (int i = rotating.Count; i < feeds.Feeds.Length; i++) waiting.Enqueue(i);
        return true;
    }

    private async UniTaskVoid RotateAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            await UniTask.Delay(TimeSpan.FromSeconds(feeds.NextWaitSeconds()),
                                DelayType.UnscaledDeltaTime, cancellationToken: token);

            int screen = PickScreenToSwitch();
            if (rotating[screen] == null) continue;

            await SwitchAsync(screen, token);
        }
    }

    /// <summary>
    /// Which monitor changes next. Any index into <see cref="rotating"/>;
    /// <see cref="lastSwitched"/> is the one that changed the previous time (-1 the first time).
    /// </summary>
    // TODO(design): this decides how "alive" the wall feels. Placeholder: any monitor but the last.
    private int PickScreenToSwitch()
    {
        if (rotating.Count < 2) return 0;
        if (lastSwitched < 0) return UnityEngine.Random.Range(0, rotating.Count);

        int pick = UnityEngine.Random.Range(0, rotating.Count - 1);
        return pick >= lastSwitched ? pick + 1 : pick;
    }

    private UniTask SwitchAsync(int screen, CancellationToken token)
    {
        int next = waiting.Dequeue();
        waiting.Enqueue(onScreen[screen]);
        onScreen[screen] = next;
        lastSwitched = screen;
        return rotating[screen].ChangeAsync(feeds.Feeds[next].picture, feeds.StaticSeconds, token);
    }
}
