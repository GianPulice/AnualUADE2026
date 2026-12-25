using UnityEngine;
using Cysharp.Threading.Tasks;
using System.Threading;

[RequireComponent(typeof(CanvasGroup))]
public abstract class BaseScreenView : MonoBehaviour
{
    [SerializeField] protected CanvasGroup canvasGroup;
    [SerializeField] protected float fadeDuration = 0.3f;

    private CancellationTokenSource fadeCts;

    // One show/hide at a time: starting either cancels the one in flight, so the last request
    // wins. Without it a hide that started before a show finished after it and switched off a
    // screen its controller believed open.
    private CancellationTokenSource transitionCts;
    private bool transitionRunning;

    /// <summary>
    /// Cancels the show/hide in flight and returns the token of the new one, linked to the
    /// destruction of this view. A superseded transition just stops where it is (no exception):
    /// the one that replaced it owns the CanvasGroup from then on.
    /// </summary>
    private CancellationToken BeginTransition()
    {
        transitionCts?.Cancel();
        transitionCts?.Dispose();
        transitionCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
        return transitionCts.Token;
    }

    public virtual async UniTask ShowAsync()
    {
        if (this == null) return;   // Destroyed (a scene unloading under a pending open/close).

        // Taking over from a hide halfway through: fade in from where it got to instead of
        // snapping to 0 (a visible flicker on a quick close-open).
        bool interrupted = transitionRunning;
        CancellationToken token = BeginTransition();
        transitionRunning = true;

        gameObject.SetActive(true);

        float from = interrupted ? canvasGroup.alpha : 0f;
        canvasGroup.alpha = from;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;

        float time = 0;
        while (time < fadeDuration)
        {
            time += Time.unscaledDeltaTime;
            canvasGroup.alpha = Mathf.Lerp(from, 1f, time / fadeDuration);
            await UniTask.Yield();
            if (token.IsCancellationRequested || canvasGroup == null) return;
        }

        canvasGroup.alpha = 1f;
        canvasGroup.interactable = true;
        canvasGroup.blocksRaycasts = true;
        transitionRunning = false;
    }

    public virtual async UniTask HideAsync()
    {
        if (this == null) return;   // Destroyed (a scene unloading under a pending open/close).

        CancellationToken token = BeginTransition();
        transitionRunning = true;

        if (UnityEngine.EventSystems.EventSystem.current != null)
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);

        // Immediately block inputs so the player can't double-click during the fade
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;

        // From the current alpha, not 1: a hide that interrupts a show starts from wherever it was.
        float from = canvasGroup.alpha;
        float time = 0;
        while (time < fadeDuration)
        {
            time += Time.unscaledDeltaTime;
            canvasGroup.alpha = Mathf.Lerp(from, 0f, time / fadeDuration);
            await UniTask.Yield();
            if (token.IsCancellationRequested || canvasGroup == null) return;
        }

        canvasGroup.alpha = 0f;
        gameObject.SetActive(false);
        transitionRunning = false;
    }

    public async UniTask Fade(float targetAlpha, float duration)
    {
        fadeCts?.Cancel();
        fadeCts?.Dispose();
        fadeCts = new CancellationTokenSource();

        float startAlpha = canvasGroup.alpha;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            // unscaled so UI fades keep running when a modal sets Time.timeScale to 0
            // (previously the InteractionPrompt fade froze mid-transition during Pause).
            elapsed += Time.unscaledDeltaTime;
            float percent = elapsed / duration;

            // Linear interpolation between the current alpha and the target
            canvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, percent);

            // Wait for the next frame (respecting cancellation)
            await UniTask.Yield(PlayerLoopTiming.Update, fadeCts.Token);
        }

        canvasGroup.alpha = targetAlpha;
    }
}
