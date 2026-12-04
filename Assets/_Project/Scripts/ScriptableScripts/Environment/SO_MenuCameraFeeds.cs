using System;
using UnityEngine;

/// <summary>
/// Every place the main menu's monitors can show, and how fast they take turns. Adding a place is
/// adding an entry here: nothing in the scene has to change.
/// </summary>
[CreateAssetMenu(fileName = "SO_MenuCameraFeeds", menuName = "WIRED/Environment/Menu Camera Feeds")]
public class SO_MenuCameraFeeds : ScriptableObject
{
    [Serializable]
    public class Feed
    {
        [Tooltip("Name of the place. Only to tell the entries apart in this list: nothing writes it on screen.")]
        public string label;

        [Tooltip("Picture of the empty place: a still, or a Render Texture for a live view.")]
        public Texture picture;
    }

    [Tooltip("The first ones fill the monitors in order (top row left to right, then the bottom row); " +
             "the rest wait their turn in this order. Append new places (Zone 3) at the end.")]
    [SerializeField] private Feed[] feeds = new Feed[0];

    [Header("Rotation")]
    [Tooltip("Shortest wait, in seconds, before one monitor switches to another place.")]
    [SerializeField, Min(0.5f)] private float minSwitchSeconds = 2.5f;

    [Tooltip("Longest wait, in seconds, before one monitor switches to another place.")]
    [SerializeField, Min(0.5f)] private float maxSwitchSeconds = 5f;

    [Tooltip("Length of the burst of static that covers a switch.")]
    [SerializeField, Min(0.02f)] private float staticSeconds = 0.3f;

    public Feed[] Feeds => feeds;
    public float StaticSeconds => staticSeconds;

    public float NextWaitSeconds() =>
        UnityEngine.Random.Range(minSwitchSeconds, Mathf.Max(minSwitchSeconds, maxSwitchSeconds));
}
