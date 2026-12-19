using UnityEngine;

/// <summary>
/// Tells LEDGER.EXE the player has reached <see cref="zone"/>: when the player enters this trigger, or
/// as soon as the level starts with <see cref="discoverOnLevelStart"/> (the zone a run begins in).
/// Its one job. The end-of-zone teleport discovers its destination too
/// (<see cref="Zone2EntryTeleport"/>); this one covers every other way in, a player moved by hand
/// while testing included. A zone discovered twice is ignored (<see cref="LedgerModel.Discover"/>).
///
/// SETUP: a trigger collider over the zone's way in (or the whole zone), on any layer that hits the
/// player. With <see cref="discoverOnLevelStart"/> on no collider is needed.
/// </summary>
[DisallowMultipleComponent]
public class ZoneEntryTrigger : MonoBehaviour
{
    [SerializeField] private SO_ZoneDefinition zone;

    [Tooltip("Discover the zone as soon as the level starts (the zone the run begins in).")]
    [SerializeField] private bool discoverOnLevelStart;

    [SerializeField] private string playerTag = "Player";

    private void Start()
    {
        if (discoverOnLevelStart) LedgerModel.Discover(zone);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag(playerTag)) LedgerModel.Discover(zone);
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        // Only placed instances: the prefab asset itself has no zone on purpose.
        if (zone == null && gameObject.scene.IsValid()) Debug.LogWarning($"[{nameof(ZoneEntryTrigger)}] '{name}' has no zone.", this);
    }
#endif
}
