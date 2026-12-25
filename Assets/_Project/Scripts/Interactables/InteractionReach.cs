using UnityEngine;

/// <summary>
/// What reaches out for an interactable before it is used: the player's arm
/// (<see cref="PlayerGrabGesture"/>). <see cref="InteractionManager"/> asks it on the press and, when
/// it takes the reach, waits the seconds it answers before running <c>Interact()</c>, so a pickup
/// leaves the world and a door starts to swing when the hand gets there, not half a second before.
/// </summary>
public interface IInteractionReach
{
    /// <summary>
    /// Starts reaching for <paramref name="target"/>. False = no reach (not something the hand takes,
    /// or no arm to do it with): the manager then uses the target at once, as it always did.
    /// </summary>
    /// <param name="point">Where the crosshair's probe hit the target, or null when it was not picked
    /// by the crosshair (a forced or zone target).</param>
    /// <param name="normal">The surface normal at <paramref name="point"/>, or null with it.</param>
    /// <param name="secondsToContact">Seconds until the hand is on the target. 0 = use it now (the
    /// arm still reaches, but the interaction does not wait for it).</param>
    bool TryBeginReach(IInteractable target, Vector3? point, Vector3? normal, out float secondsToContact);

    /// <summary>The use the reach was for will not happen (a capture, a cinematic, the target gone):
    /// the arm goes back instead of finishing a grab on nothing.</summary>
    void CancelReach();
}

/// <summary>
/// The one slot <see cref="InteractionManager"/> looks in for an <see cref="IInteractionReach"/>. The
/// player lives in the level scene and the manager in a persistent one, so the two cannot reference
/// each other in the inspector: the player registers itself here in Awake and leaves in OnDestroy.
/// </summary>
public static class InteractionReach
{
    public static IInteractionReach Current { get; private set; }

    /// <summary>Domain reload may be disabled: drops a player left over from the previous run.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Current = null;

    public static void Register(IInteractionReach reach) => Current = reach;

    /// <summary>Clears the slot only if it still holds <paramref name="reach"/>: a player destroyed
    /// after the next one registered must not take that one out.</summary>
    public static void Unregister(IInteractionReach reach)
    {
        if (ReferenceEquals(Current, reach)) Current = null;
    }
}
