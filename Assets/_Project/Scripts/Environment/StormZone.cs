using UnityEngine;

/// <summary>
/// Trigger volume over an area where the storm outside is felt: rain heard and lightning flashing
/// while the player is inside. Cover Zona 1 and Zona 3 with these; leave Zona 2 (underground) out.
///
/// Structurally the same shape as <see cref="LightZone"/> and <see cref="AmbienceZone"/>. Zones
/// may overlap: the <see cref="StormController"/> counts them, so the storm only stops once the
/// player has left the last one.
/// </summary>
[RequireComponent(typeof(Collider))]
public class StormZone : MonoBehaviour
{
    [Tooltip("Tag of the GameObject that fires the trigger. Default: Player.")]
    [SerializeField] private string playerTag = "Player";

    private StormController controller;
    private bool isPlayerInside;

    private void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    private void OnDisable()
    {
        // A zone switched off with the player inside must not leave the storm counted on.
        if (isPlayerInside && controller != null) controller.ExitZone();
        isPlayerInside = false;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag(playerTag)) return;
        if (isPlayerInside) return; // several player colliders fire several enters

        if (controller == null) controller = FindAnyObjectByType<StormController>();
        if (controller == null)
        {
            Debug.LogWarning($"[{nameof(StormZone)}] No {nameof(StormController)} in the scene: " +
                             $"zone '{name}' does nothing.", this);
            return;
        }

        controller.EnterZone();
        isPlayerInside = true;
    }

    private void OnTriggerExit(Collider other)
    {
        if (!other.CompareTag(playerTag)) return;
        if (!isPlayerInside) return;

        if (controller != null) controller.ExitZone();
        isPlayerInside = false;
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (!(GetComponent<Collider>() is BoxCollider box)) return;

        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.55f, 0.7f, 1f, 0.1f);
        Gizmos.DrawCube(box.center, box.size);
        Gizmos.color = new Color(0.55f, 0.7f, 1f, 0.6f);
        Gizmos.DrawWireCube(box.center, box.size);
    }
#endif
}
