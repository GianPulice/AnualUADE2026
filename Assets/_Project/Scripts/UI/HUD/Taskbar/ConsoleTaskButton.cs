using UnityEngine;

/// <summary>
/// CONSOLE on the Architect's taskbar: flashes while he types a comment in the console window
/// (<see cref="ConsolePopupView"/>) and stays pushed in while the window is open.
/// </summary>
[RequireComponent(typeof(TaskbarButtonView))]
public class ConsoleTaskButton : MonoBehaviour
{
    [SerializeField, Min(0.1f)] private float flashHz = 4f;

    private TaskbarButtonView view;

    private void Awake() => view = GetComponent<TaskbarButtonView>();

    private void Update()
    {
        if (ConsolePopupView.IsTyping)
        {
            bool lit = Mathf.Repeat(Time.unscaledTime * flashHz, 1f) < 0.5f;
            view.SetState(lit ? TaskbarButtonState.Flash : TaskbarButtonState.Pressed);
            return;
        }

        view.SetState(ConsolePopupView.IsOpen ? TaskbarButtonState.Pressed : TaskbarButtonState.Normal);
    }
}
