using UnityEngine;

[CreateAssetMenu(fileName = "SO_InteractionManager", menuName = "Scriptable Objects/SO_InteractionManager")]
public class SO_InteractionManager : ScriptableObject
{
    [Header("Interaction raycast")]
    [Tooltip("Reach in metres, measured FROM THE PLAYER — not from the camera. The camera is a " +
             "third person rig sitting ~3.4 m behind and above the character, so a distance " +
             "measured from it spends most of its budget on empty air before it even reaches the " +
             "player's hands. 2 to 3 is arm's reach.")]
    [SerializeField, Min(0f)] private float interactionDistance = 2.5f;

    [Tooltip("Layers the raycast treats as interactable. Triggers on these layers ARE detected, " +
             "so an interaction volume can be a trigger and stop walling off the doorway it " +
             "belongs to.")]
    [SerializeField] private LayerMask interactableLayers = ~0;

    [Tooltip("Layers that block line of sight (walls, solid props). If one of these sits between " +
             "the PLAYER and the interactable, the interactable is not detected. Triggers on " +
             "these layers are ignored — only solid geometry occludes — and so is the interactable's " +
             "support: what it rests on, or a collider it lies wholly inside (a key sitting in " +
             "the convex collider of a toilet). Keep it equal to the shared occlusion mask " +
             "(Default, Ground, Wall, Props): NemesisSetupValidator checks it.")]
    [SerializeField] private LayerMask blockingLayers = ~0;

    [Tooltip("Layers whose solids are the SUPPORT of any interactable they touch, so they never " +
             "hide it: the barrel a fuse stands on, the crate a key lies on. The same solid with " +
             "a gap between it and the item does hide it, which is what makes a crate block a key " +
             "on the far side of it. Props. NOT walls: a panel mounted in a wall must still be " +
             "hidden by that wall from the next room. A prop that holds a pickup has to be on one " +
             "of these layers (set it on the prefab instance in the scene).")]
    [SerializeField] private LayerMask supportLayers = 0;

    [Header("Hand reach")]
    [Tooltip("What the player takes or opens with the hand (pickups, doors, reward boxes, lockers) " +
             "is only targeted within this many metres of the player's axis, measured level " +
             "(height does not count: a key on the floor is reached by bending). For a door, to the " +
             "nearest point of its leaf, not of its interaction volume. Everything else (panels, " +
             "levers, valves, sockets) keeps Interaction Distance. 0 = no hand limit. Iñaki, " +
             "29/11: beyond the hand the door opened with no hand on it. Measured on the rig with " +
             "the lean: at 0.6 m the fingertips land 6-8 cm from a handle, at 0.7 m 14 cm, at 0.8 m " +
             "23 cm; a table top is about twice that and the floor is never reached standing. Off " +
             "(0) since 29/11, at Iñaki's call: the short range was tried and the 3 m one is back.")]
    [SerializeField, Min(0f)] private float handReachDistance = 0f;

    [Header("Aiming")]
    [Tooltip("Where the crosshair sits, in viewport coordinates (0,0 = bottom-left, 1,1 = " +
             "top-right). The cast is fired through this exact point, so it always agrees with " +
             "what the player sees. Keep it in step with the Crosshair RectTransform in LevelUI: " +
             "an anchor of 0.5/0.5 with anchoredPosition 0,0 is (0.5, 0.5) here.")]
    [SerializeField] private Vector2 crosshairViewportPoint = new Vector2(0.5f, 0.5f);

    [Tooltip("Radius of the SphereCast. A 'thick' ray makes aiming at small items (pickups on the " +
             "floor, valves) forgiving without losing directionality. 0 makes it a plain ray. " +
             "Only FINDING the target uses it: whether something hides the target is judged with " +
             "a thin ray, so a wider radius never makes the surface under an item hide it.")]
    [SerializeField, Min(0f)] private float castRadius = 0.1f;

    [Tooltip("Metres BEFORE the player (along the crosshair line) searched when nothing is found " +
             "ahead of them. Catches the interactable the player is pressed against or standing " +
             "beside, whose collider the cast would otherwise start inside or already past. Only " +
             "a fallback: whatever is ahead of the player always wins. Roughly the size of the " +
             "biggest prop you can stand against; 0 turns the fallback off.")]
    [SerializeField, Min(0f)] private float closeRangeLead = 1f;

    [Tooltip("Fallback height above the player's pivot used as the reach origin when the player " +
             "has no CapsuleCollider to read. With one, the capsule's own centre is used, so the " +
             "origin follows the crouch automatically.")]
    [SerializeField, Min(0f)] private float fallbackOriginHeight = 1.2f;

    public float InteractionDistance => interactionDistance;
    public float HandReachDistance => handReachDistance;
    public LayerMask InteractableLayers => interactableLayers;
    public LayerMask BlockingLayers => blockingLayers;
    public LayerMask SupportLayers => supportLayers;
    public Vector2 CrosshairViewportPoint => crosshairViewportPoint;
    public float CastRadius => castRadius;
    public float CloseRangeLead => closeRangeLead;
    public float FallbackOriginHeight => fallbackOriginHeight;
}
