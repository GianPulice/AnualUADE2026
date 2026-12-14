using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// One monitor of the main menu: puts a picture on the screen's material slot through a
/// MaterialPropertyBlock, so every monitor shares one material. It decides nothing about what to
/// show or when — that is <see cref="MenuFeedRotator"/> and <see cref="MenuPlayerFeed"/>.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Renderer))]
public class MenuMonitorScreen : MonoBehaviour
{
    private static readonly int FeedTexId = Shader.PropertyToID("_FeedTex");
    private static readonly int StaticId = Shader.PropertyToID("_FeedStatic");
    private static readonly int PhaseId = Shader.PropertyToID("_FeedPhase");
    private static readonly int FocusId = Shader.PropertyToID("_FeedFocus");
    private static readonly int BackId = Shader.PropertyToID("_FeedBack");

    [Tooltip("Material slot of the screen. On TV_CCTV_01: 1.")]
    [SerializeField, Min(0)] private int screenMaterialIndex = 1;

    private Renderer screenRenderer;
    private MaterialPropertyBlock block;

    public void Show(Texture picture)
    {
        Prepare();
        screenRenderer.GetPropertyBlock(block, screenMaterialIndex);
        if (picture != null) block.SetTexture(FeedTexId, picture);
        // Desynchronises flicker and grain between neighbouring monitors.
        block.SetFloat(PhaseId, Mathf.Repeat(transform.position.x * 7.31f + transform.position.y * 3.17f, 1f));
        screenRenderer.SetPropertyBlock(block, screenMaterialIndex);
    }

    /// <summary>Swaps the picture under a burst of static.</summary>
    public async UniTask ChangeAsync(Texture picture, float seconds, CancellationToken token)
    {
        float half = seconds * 0.5f;
        try
        {
            await RampStaticAsync(0f, 1f, half, token);
            Show(picture);
            await RampStaticAsync(1f, 0f, half, token);
        }
        finally
        {
            // Cancelled: whoever cancelled decides the static (it runs a frame later, after them).
            if (this != null && !token.IsCancellationRequested) SetStatic(0f);
        }
    }

    private async UniTask RampStaticAsync(float from, float to, float seconds, CancellationToken token)
    {
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            SetStatic(Mathf.Lerp(from, to, t / seconds));
            await UniTask.Yield(PlayerLoopTiming.Update, token);
        }
        SetStatic(to);
    }

    /// <param name="amount">0 = clean picture, 1 = nothing but static.</param>
    public void SetStatic(float amount) => SetFloat(StaticId, amount);

    /// <param name="amount">0 = at rest, 1 = pointed at: no grain, brighter, zoomed in.</param>
    public void SetFocus(float amount) => SetFloat(FocusId, amount);

    /// <param name="amount">0 = as it is, 1 = pushed back: darker and grainier. For the monitors that
    /// are not options, so the ones that are stand out.</param>
    public void SetPushedBack(float amount) => SetFloat(BackId, amount);

    private void SetFloat(int id, float value)
    {
        Prepare();
        screenRenderer.GetPropertyBlock(block, screenMaterialIndex);
        block.SetFloat(id, value);
        screenRenderer.SetPropertyBlock(block, screenMaterialIndex);
    }

    private void Prepare()
    {
        if (screenRenderer == null) screenRenderer = GetComponent<Renderer>();
        if (block == null) block = new MaterialPropertyBlock();
    }
}
