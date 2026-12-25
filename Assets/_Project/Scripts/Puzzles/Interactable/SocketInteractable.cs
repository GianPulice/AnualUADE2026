using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

public class SocketInteractable : BaseRangeInteractable, IPromptPresentation, IPuzzleInteractable
{
    [SerializeField] private SO_SocketData socketData;

    [Header("Inserted Visual")]
    [Tooltip("Optional GameObject shown once the item is inserted (leave empty on variants " +
             "that do not have a 3D model yet). Should start inactive in the prefab.")]
    [SerializeField] private GameObject insertedVisual;

    [Header("Audio")]
    [Tooltip("Id of the SO_SoundData to play when the item is inserted (must be registered in " +
             "AudioManager.sounds). Leave empty to skip audio on this socket.")]
    [SoundId]
    [SerializeField] private string insertSoundId = string.Empty;

    /// <summary>The player just put the item in (animate). Not raised by a load or a rollback.</summary>
    public event Action Inserted;

    /// <summary>
    /// The saved state was re-read — a few seconds after load (see SyncInsertedVisualLater), and
    /// again after every restore of the puzzle progress (<see cref="PuzzleStateManager.OnProgressRestored"/>:
    /// a capture's rollback, a loaded save): true when the socket is filled. Snap to the matching
    /// look, no animation.
    /// </summary>
    public event Action<bool> InsertedStateSynced;

    public bool IsInserted =>
        socketData != null && PuzzleStateManager.Exists &&
        PuzzleStateManager.Instance.IsSocketInserted(socketData.SocketId);

    public string SocketId => socketData != null ? socketData.SocketId : string.Empty;
    public string LinkedPuzzleId => socketData != null ? socketData.LinkedPuzzleId : string.Empty;

    // -- IPromptPresentation -------------------
    // Inserting is an item interaction too, so the prompt shows the item the socket is asking
    // for. That icon is the answer to "which one of the three do I need here".
    public InteractionPromptKind Kind => InteractionPromptKind.Item;
    public Sprite PromptIcon =>
        socketData != null && socketData.RequiredItem != null ? socketData.RequiredItem.ItemIcon : null;

    public override string GetPromptText()
    {
        if (socketData == null || socketData.RequiredItem == null) return string.Empty;
        if (IsInserted) return $"{socketData.RequiredItem.ItemName} inserted";
        return socketData.GetPromptText();
    }

    public override string GetInfoText()
    {
        if (socketData == null || socketData.RequiredItem == null) return string.Empty;
        if (IsInserted) return string.Empty;
        if (!InventoryManager.Exists) return string.Empty;
        if (!InventoryManager.Instance.HasItem(socketData.RequiredItem))
            return $"You need {socketData.RequiredItem.ItemName}";
        return string.Empty;
    }

    /// <summary>A filled socket has nothing more to take.</summary>
    public override bool IsFinished() => IsInserted;

    protected override bool CanInteractInCloseRange()
    {
        if (socketData == null) return false;
        if (IsInserted) return false;
        if (socketData.RequiredItem == null) return false;

        return InventoryManager.Exists && InventoryManager.Instance.HasItem(socketData.RequiredItem);
    }

    protected override void OnInteract()
    {
        if (!PuzzleStateManager.Exists)
        {
            // Recording the insert is the point of the interaction — without it the item would be
            // consumed for nothing and the linked puzzle would still read the socket as empty.
            Debug.LogWarning($"[{nameof(SocketInteractable)}] No PuzzleStateManager — inserting " +
                             $"into socket '{socketData.SocketId}' had no effect.", this);
            return;
        }

        if (socketData.ConsumeItem && InventoryManager.Exists)
            InventoryManager.Instance.ConsumeItem(socketData.RequiredItem);

        PuzzleStateManager.Instance.SetSocketInserted(socketData.SocketId);

        if (insertedVisual != null)
            insertedVisual.SetActive(true);

        if (!string.IsNullOrEmpty(insertSoundId) && AudioManager.Exists)
            AudioManager.Instance.PlaySFX(insertSoundId, transform.position);

        Inserted?.Invoke();

        NotifyLinkedPuzzle();

        Debug.Log($"Socket inserted: {socketData.SocketId}");
    }

    private void NotifyLinkedPuzzle()
    {
        if (socketData == null) return;
        if (string.IsNullOrWhiteSpace(socketData.LinkedPuzzleId)) return;

        HubPuzzleController hub = FindLinkedHub();
        if (hub != null)
        {
            hub.CheckHubCompletion();
            return;
        }

        PuzzleController[] puzzleControllers =
            FindObjectsByType<PuzzleController>(FindObjectsInactive.Exclude);

        foreach (PuzzleController controller in puzzleControllers)
        {
            if (controller.PuzzleId == socketData.LinkedPuzzleId)
            {
                controller.StartPuzzle();
                return;
            }
        }
    }

    /// <summary>The active hub this socket feeds, or null (no link, or the link is a plain puzzle).</summary>
    private HubPuzzleController FindLinkedHub()
    {
        if (socketData == null || string.IsNullOrWhiteSpace(socketData.LinkedPuzzleId)) return null;

        foreach (HubPuzzleController hub in FindObjectsByType<HubPuzzleController>(FindObjectsInactive.Exclude))
        {
            if (hub.PuzzleId == socketData.LinkedPuzzleId) return hub;
        }

        return null;
    }

    public override bool IsRepeatable()
    {
        return false;
    }

    // Seconds after load before the saved state is re-read (see SyncInsertedVisualLater).
    private const float LoadSyncDelaySeconds = 3f;

    protected override void Awake()
    {
        base.Awake();
        SyncInsertedVisualLater(this.GetCancellationTokenOnDestroy()).Forget();
    }

    private void OnEnable() => PuzzleStateManager.OnProgressRestored += HandleProgressRestored;

    private void OnDisable() => PuzzleStateManager.OnProgressRestored -= HandleProgressRestored;

    /// <summary>
    /// The load catch-up: a few seconds in, once a loaded save has had time to reach the manager,
    /// the socket shows the state it finds. Kept as it was (3 s) for the load; a restore that happens
    /// while the socket is already in the scene is caught by <see cref="HandleProgressRestored"/>.
    /// </summary>
    private async UniTaskVoid SyncInsertedVisualLater(CancellationToken token)
    {
        bool cancelled = await UniTask.Delay(TimeSpan.FromSeconds(LoadSyncDelaySeconds), cancellationToken: token)
                                       .SuppressCancellationThrow();
        if (cancelled) return;

        SyncInsertedState();
    }

    /// <summary>Snaps the inserted look to the saved state, no animation, and tells the listeners
    /// (<see cref="InsertedStateSynced"/>) to do the same.</summary>
    private void SyncInsertedState()
    {
        bool inserted = IsInserted;
        if (insertedVisual != null)
            insertedVisual.SetActive(inserted);
        InsertedStateSynced?.Invoke(inserted);
    }

    /// <summary>
    /// The puzzle progress was overwritten (a capture's rollback, a loaded save): show what it says
    /// now. A capture never empties a socket (<see cref="PuzzleStateManager.RestoreCheckpointSnapshot"/>),
    /// so after one this only confirms the look; the hub is asked again too, so a hub whose sockets
    /// are all in but that never completed (inactive at the last insert) completes here rather than
    /// never. A hub that is already completed returns at once, so nothing fires twice. Only the hub
    /// is re-asked, never a plain linked puzzle: <see cref="PuzzleController.StartPuzzle"/> would
    /// restart it.
    /// </summary>
    private void HandleProgressRestored()
    {
        SyncInsertedState();

        if (!IsInserted) return;
        HubPuzzleController hub = FindLinkedHub();
        if (hub != null) hub.CheckHubCompletion();
    }
}
