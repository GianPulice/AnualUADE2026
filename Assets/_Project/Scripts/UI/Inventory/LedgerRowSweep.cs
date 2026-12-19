using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The "state updated" sweep of one ledger line: a red bar fills it left to right and fades out.
/// Played once when the ledger opens and that line changed since it was last opened (a zone
/// discovered, an item retrieved or lost again). Its one job; the list decides which lines play it.
///
/// SETUP: an Image child stretched over the row, Filled / Horizontal / Left, raycast off.
/// </summary>
public class LedgerRowSweep : MonoBehaviour
{
    [SerializeField] private Image bar;
    [SerializeField, Min(0.05f)] private float fillSeconds = 0.35f;
    [SerializeField, Min(0.05f)] private float fadeSeconds = 0.45f;
    [SerializeField, Range(0f, 1f)] private float peakAlpha = 0.55f;

    private void Awake() => Hide();
    private void OnDisable()
    {
        if (bar != null) LeanTween.cancel(bar.gameObject);
        Hide();
    }

    public void Play(float delay)
    {
        if (bar == null) return;

        LeanTween.cancel(bar.gameObject);
        bar.fillAmount = 0f;
        SetAlpha(peakAlpha);
        bar.enabled = true;

        LeanTween.value(bar.gameObject, 0f, 1f, fillSeconds)
            .setDelay(delay)
            .setIgnoreTimeScale(true)
            .setEase(LeanTweenType.easeOutCubic)
            .setOnUpdate(v => bar.fillAmount = v)
            .setOnComplete(() =>
                LeanTween.value(bar.gameObject, peakAlpha, 0f, fadeSeconds)
                    .setIgnoreTimeScale(true)
                    .setOnUpdate(SetAlpha)
                    .setOnComplete(Hide));
    }

    private void Hide()
    {
        if (bar == null) return;
        bar.fillAmount = 0f;
        bar.enabled = false;
    }

    private void SetAlpha(float a)
    {
        Color c = bar.color;
        c.a = a;
        bar.color = c;
    }
}
