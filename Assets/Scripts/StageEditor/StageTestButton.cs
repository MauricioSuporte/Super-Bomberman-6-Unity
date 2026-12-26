using UnityEngine;
using UnityEngine.InputSystem;

// The way back to the editor for hands on a mouse or on the glass. A pad has Start and a keyboard has F5.
public sealed class StageTestButton : MonoBehaviour
{
    static readonly Rect Area = new(2f, 28f, 50f, 14f); // Over the border of the arena, below the clock.

    StageUi ui;
    StageWidget button;
    StagePage page;
    Vector2 last;
    float shownUntil;

    public static void Create() => new GameObject("Back to the editor").AddComponent<StageTestButton>();

    void Start()
    {
        ui = new StageUi(transform);
        page = new StagePage(ui, "Test");
        button = page.Add(Area, StageText.Get(StageTestPlay.FromCommunity ? "Back" : "Editor"), StageIcons.Get(StageIcon.Left), size: 6f, color: StageUi.Good);
        if (Mouse.current != null) last = Mouse.current.position.ReadValue();
        page.root.gameObject.SetActive(Application.isMobilePlatform);
    }

    void Update()
    {
        if (!CustomArena.Testing) { Destroy(gameObject); return; }
        bool pressed = false;
        Vector2 point = default;
        if (Touchscreen.current is { } screen)
            foreach (var touch in screen.touches)
            {
                if (!touch.press.wasPressedThisFrame) continue;
                pressed = true;
                point = touch.position.ReadValue();
                if (Pressed(point)) return;
            }
        if (!pressed && Mouse.current is { } mouse)
        {
            point = mouse.position.ReadValue();
            pressed = mouse.leftButton.wasPressedThisFrame;
            if (pressed || (point - last).sqrMagnitude > 0.5f) shownUntil = Time.unscaledTime + 4f;
            last = point;
            if (pressed && Pressed(point)) return;
        }
        else if (pressed) shownUntil = Time.unscaledTime + 4f;
        // Someone playing with a pad or the keys never sees it.
        bool show = Application.isMobilePlatform || Time.unscaledTime < shownUntil;
        if (page.root.gameObject.activeSelf != show) page.root.gameObject.SetActive(show);
        if (show) ui.Fit();
        if (show && !Cursor.visible && !Application.isMobilePlatform) Cursor.visible = true;
    }

    bool Pressed(Vector2 point)
    {
        ui.Fit();
        if (!button.area.Contains(ui.FromScreen(point)) || GamePauseController.Instance == null) return false;
        GamePauseController.Instance.ReturnToEditor();
        return true;
    }
}
