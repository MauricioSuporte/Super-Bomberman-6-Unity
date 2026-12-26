using System;
using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.MenuBackgrounds;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// The stage creator. This part owns the pages, the input and the small messages.
// The workbench, the shelf of saved stages and the dialogs live in their own files.
public sealed partial class StageEditorController : MonoBehaviour
{
    [SerializeField] AudioClip moveSound, selectSound, backSound, deniedSound;

    const float RepeatDelay = 0.26f, RepeatEvery = 0.075f;

    StageUi ui;
    StageBoard board;
    readonly List<StagePage> pages = new();
    Image toastBox;
    TextMeshProUGUI toastText;
    float toastUntil;
    int toastFrame;
    bool leaving;

    StageDraft draft
    {
        get => StageTestPlay.Draft;
        set => StageTestPlay.Draft = value;
    }

    StagePage Top => pages.Count > 0 ? pages[^1] : null;

    void Start()
    {
        Time.timeScale = 1f;
        StageUserTiles.EnsureFolders();
        ownTilesStamp = StageUserTiles.Stamp();
        ui = new StageUi(transform);
        board = new StageBoard(transform, Camera.main);
        BuildToast();
        BuildCurtain();
        fadeIn = StartCoroutine(Fade(0f));
        // The touch buttons of the game listen through an event system.
        if (MobileControlsRoot.Instance && !EventSystem.current)
            new GameObject("Touch events", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
        SwallowHeldInput();
        if (draft == null && CustomStage.FromJson(SaveSystem.StageEditorDraft) is { } open) draft = new StageDraft(open.Normalize(), true);
        string visit = OpenCommunityNext;
        bool home = false;
        OpenCommunityNext = null;
        if (CommunityPlay.Returned && CommunityPlay.Open != null)
        {
            if (!communityFromCreator) { ShowOnly(CommunityPlay.Open.kind); OpenCommunity(); }
            OpenCommunityStage(CommunityPlay.Open);
        }
        else if (visit != null)
        {
            communityFromCreator = false;
            ShowOnly(visit);
            OpenCommunity();
        }
        else if (StageTestPlay.Returned && StageTestPlay.FromList) { if (!ReturnFromProof()) OpenAdventure(); }
        else if (StageTestPlay.Returned && draft != null) OpenWorkbench();
        else
        {
            home = true;
            OpenHome();
        }
        CommunityPlay.Returned = false;
        StageTestPlay.Returned = StageTestPlay.FromList = false;
        StartCoroutine(StageMusic.Play(StageMusic.Chosen));
        if (home && !SaveSystem.StageEditorTourSeen)
        {
            SaveSystem.StageEditorTourSeen = true;
            OpenHelp();
        }
    }

    void Update()
    {
        if (leaving) return;
        ui.Fit();
        ReadInput();
        if (toastBox.gameObject.activeSelf && Time.unscaledTime > toastUntil) toastBox.gameObject.SetActive(false);
        var top = Top;
        if (top != null && (top.tick == null || !top.tick())) Navigate(top);
        if (workbench != null) DrawBoard();
        Top?.Pulse(Time.unscaledTime);
        Top?.animate?.Invoke(Time.unscaledTime);
        LoadNextThumbnail();
    }

    void OnDestroy() => ReleaseThumbnails();

    // ----- Fade -----

    const float FadeSeconds = 0.5f; // As in the Battle Mode menu.
    Image curtain;
    Coroutine fadeIn;

    // Black over the whole window, also over the bars beside the picture.
    void BuildCurtain()
    {
        var canvas = new GameObject("Fade", typeof(Canvas)).GetComponent<Canvas>();
        canvas.transform.SetParent(transform, false);
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        curtain = new GameObject("Black", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        curtain.transform.SetParent(canvas.transform, false);
        curtain.rectTransform.anchorMin = Vector2.zero;
        curtain.rectTransform.anchorMax = Vector2.one;
        curtain.rectTransform.offsetMin = curtain.rectTransform.offsetMax = Vector2.zero;
        curtain.color = Color.black;
        curtain.raycastTarget = false;
    }

    IEnumerator Fade(float to)
    {
        curtain.gameObject.SetActive(true);
        float alpha = curtain.color.a;
        yield return null;
        while (alpha != to)
        {
            // A slow first frame may not swallow the fade.
            alpha = Mathf.MoveTowards(alpha, to, Mathf.Min(Time.unscaledDeltaTime, 0.05f) / FadeSeconds);
            curtain.color = new Color(0f, 0f, 0f, alpha);
            yield return null;
        }
        if (to <= 0f) curtain.gameObject.SetActive(false);
    }

    void FadeAway(Action then)
    {
        KeepDraft();
        leaving = true;
        if (fadeIn != null) StopCoroutine(fadeIn);
        StartCoroutine(Go());

        IEnumerator Go()
        {
            yield return Fade(1f);
            StageMusic.Leave();
            then();
        }
    }

    // The work survives a closed window, an empty battery or a crash during a test.
    void KeepDraft() => SaveSystem.StageEditorDraft = draft is { Dirty: true } ? draft.Stage.ToJson() : "";
    void OnApplicationQuit() => KeepDraft();
    void OnApplicationPause(bool paused) { if (paused) KeepDraft(); }

    // ----- Pages -----

    StagePage Open(string title, bool dim = false)
    {
        var page = new StagePage(ui, title, dim);
        page.back = Close;
        pages.Add(page);
        // An old message would cover the title of the new window.
        if (toastFrame != Time.frameCount) toastBox.gameObject.SetActive(false);
        toastBox.transform.SetAsLastSibling();
        return page;
    }

    // A whole screen with the frame, the title plate and the moving squares of the other menus.
    StagePage OpenScreen(string titleKey) => OpenScreen(StageText.Get(titleKey), StageText.Get(titleKey, GameLanguage.English));

    StagePage OpenScreen(string title, string english)
    {
        var page = Open(title);
        var style = MenuBackgroundStyle.StageCreator;
        var frames = MenuBackgroundGenerator.GetFrames(style, MenuBackgroundGenerator.RenderableTitle(title, english));
        var picture = ui.Picture(page.root, page.window, frames[0]);
        page.animate = time =>
        {
            var next = MenuBackgroundGenerator.FrameAt(frames, style, time);
            if (picture.sprite != next) picture.sprite = next;
        };
        return page;
    }

    void Close()
    {
        if (pages.Count == 0) return;
        var page = Top;
        pages.RemoveAt(pages.Count - 1);
        page.Close();
        Top?.Refresh();
    }

    enum Slide { None, Wait, List, Bar }
    Slide slide;
    StagePage slidePage;
    float slideFrom, slideScroll;

    // A finger or the mouse drags a long list from anywhere, or its bar. A piece is only chosen on
    // release, and only when the list did not move.
    bool SlideList(StagePage page)
    {
        if (slide != Slide.None && (slidePage != page || !pointerHeld && !pointerUp || pointerDown)) slide = Slide.None;
        if (slide == Slide.None)
        {
            if (!pointerDown || !page.CanScroll || page.Focus is { grabbed: true }) return false;
            if (page.OverBar(pointer)) slide = Slide.Bar;
            else if (page.OverScroll(pointer)) slide = Slide.Wait;
            else return false;
            slidePage = page;
            slideFrom = pointer.y;
            slideScroll = page.ScrollValue;
            if (slide == Slide.Wait && page.At(pointer) is { } under) page.SetFocus(under);
        }
        if (slide == Slide.Wait && Mathf.Abs(pointer.y - slideFrom) > 5f) slide = Slide.List;
        if (slide == Slide.List) page.DragTo(slideScroll + slideFrom - pointer.y);
        if (slide == Slide.Bar) page.DragBar(pointer.y);
        if (!pointerUp) return true;
        bool tapped = slide == Slide.Wait;
        slide = Slide.None;
        if (tapped && page.At(pointer) is { } chosen) Click(page, chosen);
        return true;
    }

    void Click(StagePage page, StageWidget under)
    {
        page.SetFocus(under);
        if (under.adjust != null && under.enabled) Adjust(page, under, pointer.x < under.area.center.x ? -1 : 1);
        else Press(page, under);
    }

    void Navigate(StagePage page)
    {
        if (pointing && SlideList(page)) return;
        if (pointing)
        {
            var under = page.At(pointer);
            if (pointerMoved && under != null) page.SetFocus(under);
            if (pointerDown)
            {
                if (under != null)
                {
                    Click(page, under);
                    return;
                }
                if (page.dismissible && !page.window.Contains(pointer)) { Back(page); return; }
            }
        }
        if (wheel != 0 && page.OverScroll(pointer)) page.ScrollRows(-wheel);
        if (page.Focus is { grabbed: true } held)
        {
            bool gone = pointerDown || !pointerMoved && pointing;
            if (acceptDown || backDown || startDown || gone)
            {
                held.grabbed = false;
                Play(backSound, 0.6f);
                page.Refresh();
            }
            else if (step != Vector2Int.zero) Adjust(page, held, step.x != 0 ? step.x : -5 * step.y);
            return;
        }
        if (backDown || rightDown) { Back(page); return; }
        if (step != Vector2Int.zero)
        {
            if (step.x != 0 && page.Focus is { adjust: not null, enabled: true, grab: false } item) { Adjust(page, item, step.x); return; }
            if (page.Move(step)) Play(moveSound, 0.6f);
            return;
        }
        if ((acceptDown || startDown) && page.Focus != null) Press(page, page.Focus);
    }

    void Adjust(StagePage page, StageWidget widget, int amount)
    {
        widget.adjust(amount);
        Play(moveSound, 0.6f);
        if (Top == page) page.Refresh();
    }

    void Press(StagePage page, StageWidget widget)
    {
        if (!widget.enabled) { Play(deniedSound); return; }
        if (widget.press == null)
        {
            if (widget.grab)
            {
                widget.grabbed = true;
                Play(selectSound, 0.8f);
                page.Refresh();
            }
            else if (widget.adjust != null) Adjust(page, widget, 1);
            return;
        }
        Play(selectSound, 0.8f);
        widget.press();
        if (Top == page) page.Refresh();
    }

    void Back(StagePage page)
    {
        Play(backSound);
        page.back?.Invoke();
    }

    // ----- Messages and sounds -----

    void BuildToast()
    {
        if (toastBox) Destroy(toastBox.gameObject);
        // Over the board and under the title plates, never over the pieces.
        toastBox = ui.Box(ui.root, new Rect(10f, 24f, 192f, 22f), StageUi.Gold, true);
        ui.Box(toastBox.transform, new Rect(1f, 1f, 190f, 20f), StageUi.Dark, true);
        toastText = ui.Label(toastBox.transform, new Rect(4f, 1f, 184f, 20f), "", 7f, TextAlignmentOptions.Center, StageUi.Focus, true);
        toastBox.gameObject.SetActive(false);
    }

    void Toast(string text)
    {
        toastText.text = text;
        toastBox.gameObject.SetActive(true);
        toastBox.transform.SetAsLastSibling();
        toastFrame = Time.frameCount;
        toastUntil = Time.unscaledTime + 1.6f + text.Length * 0.03f;
    }

    void Refuse(string text)
    {
        Toast(text);
        Play(deniedSound);
    }

    static void Play(AudioClip clip, float volume = 1f)
    {
        if (clip && GameMusicController.Instance) GameMusicController.Instance.PlaySfx(clip, volume);
    }

    void Leave(string scene) => FadeAway(() => SceneManager.LoadScene(scene));

    // ----- Input -----

    Vector2 pointer, lastPointer = new(-1f, -1f);
    static bool pointing; // Kept while a test runs.
    static bool touching;       // The last pointer was a finger.
    int finger;                 // The touch that draws. The others may hold the buttons.
    bool pointerMoved, pointerDown, pointerHeld, pointerUp, rightDown, rightHeld, rightUp, middleDown;
    bool acceptDown, acceptHeld, acceptUp, backDown, backHeld, backUp, turnDown, undoDown, pickDown, selectDown, startDown;
    bool control, shift, typing;
    int wheel;
    Vector2Int step, heading;
    float nextStep;
    bool repeated;
    bool swallow;

    void SwallowHeldInput() => swallow = true;

    void ReadInput()
    {
        ReadPointer();
        ReadButtons();
        ReadDirections();
        if (step != Vector2Int.zero || acceptDown || backDown || startDown) if (!pointerDown && !pointerHeld) pointing = false;
        // A button still held from the previous scene must not press anything here.
        if (swallow)
        {
            if (acceptHeld || backHeld || pointerHeld || rightHeld) acceptDown = backDown = startDown = pointerDown = rightDown = false;
            else swallow = false;
        }
    }

    void ReadPointer()
    {
        pointerDown = pointerUp = rightDown = rightUp = middleDown = pointerMoved = false;
        wheel = 0;
        if (Touchscreen.current is { } screen && ReadTouch(screen)) return;
        if (Mouse.current is not { } mouse) return;
        if (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame) touching = false;
        var position = mouse.position.ReadValue();
        pointerMoved = lastPointer.x >= 0f && (position - lastPointer).sqrMagnitude > 0.5f;
        lastPointer = position;
        pointer = ui.FromScreen(position);
        pointerDown = mouse.leftButton.wasPressedThisFrame;
        pointerUp = mouse.leftButton.wasReleasedThisFrame;
        pointerHeld = mouse.leftButton.isPressed;
        rightDown = mouse.rightButton.wasPressedThisFrame;
        rightUp = mouse.rightButton.wasReleasedThisFrame;
        rightHeld = mouse.rightButton.isPressed;
        middleDown = mouse.middleButton.wasPressedThisFrame;
        float roll = mouse.scroll.ReadValue().y;
        wheel = roll > 0.01f ? 1 : roll < -0.01f ? -1 : 0;
        if (pointerMoved || pointerDown || rightDown || wheel != 0) pointing = true;
        if (pointing && !Cursor.visible) Cursor.visible = true;
    }

    bool ReadTouch(Touchscreen screen)
    {
        UnityEngine.InputSystem.Controls.TouchControl found = null;
        foreach (var touch in screen.touches)
        {
            if (!touch.press.isPressed) continue;
            int id = touch.touchId.ReadValue();
            if (finger == id) { found = touch; break; }
            if (finger != 0 || found != null || !touch.press.wasPressedThisFrame) continue;
            if (MobileControlsRoot.Instance && MobileControlsRoot.Instance.Covers(touch.startPosition.ReadValue())) continue;
            found = touch;
        }
        if (found == null)
        {
            bool lifted = finger != 0;
            finger = 0;
            pointerUp = lifted;
            if (lifted) pointerHeld = false;
            // On a phone some systems repeat the touch as a mouse, also the one on a button.
            return lifted || screen.primaryTouch.press.isPressed;
        }
        pointerDown = finger == 0;
        finger = found.touchId.ReadValue();
        pointer = ui.FromScreen(found.position.ReadValue());
        touching = pointing = pointerMoved = pointerHeld = true;
        return true;
    }

    void ReadButtons()
    {
        var keyboard = Keyboard.current;
        control = keyboard != null && (keyboard.ctrlKey.isPressed || keyboard.leftCommandKey.isPressed || keyboard.rightCommandKey.isPressed);
        shift = keyboard != null && keyboard.shiftKey.isPressed;
        var input = PlayerInputManager.Instance;
        bool wasAccept = acceptHeld, wasBack = backHeld;
        // The keys of player 1 are letters. Shortcuts and text come first.
        bool Down(PlayerAction action) => input != null && !control && (typing ? input.GetTextDialogDown(action) : input.AnyGetDown(action));
        bool Held(PlayerAction action) => input != null && !control && !typing && input.AnyGet(action);
        acceptDown = Down(PlayerAction.ActionA);
        backDown = Down(PlayerAction.ActionB) || keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
        turnDown = Down(PlayerAction.ActionC);
        undoDown = Down(PlayerAction.ActionL);
        pickDown = Down(PlayerAction.ActionR);
        selectDown = Down(PlayerAction.Select);
        startDown = Down(PlayerAction.Start);
        acceptHeld = Held(PlayerAction.ActionA);
        backHeld = Held(PlayerAction.ActionB);
        acceptUp = wasAccept && !acceptHeld;
        backUp = wasBack && !backHeld;
    }

    void ReadDirections()
    {
        var input = PlayerInputManager.Instance;
        step = Vector2Int.zero;
        repeated = false;
        if (input == null || control) return;
        if (typing)
        {
            if (input.GetTextDialogDown(PlayerAction.MoveLeft)) step.x--;
            else if (input.GetTextDialogDown(PlayerAction.MoveRight)) step.x++;
            else if (input.GetTextDialogDown(PlayerAction.MoveUp)) step.y--;
            else if (input.GetTextDialogDown(PlayerAction.MoveDown)) step.y++;
            // Letters write, but the arrows of a keyboard have nothing else to do.
            if (Key(UnityEngine.InputSystem.Key.LeftArrow)) step = Vector2Int.left;
            else if (Key(UnityEngine.InputSystem.Key.RightArrow)) step = Vector2Int.right;
            else if (Key(UnityEngine.InputSystem.Key.UpArrow)) step = Vector2Int.down;
            else if (Key(UnityEngine.InputSystem.Key.DownArrow)) step = Vector2Int.up;
            return;
        }
        var now = Vector2Int.zero;
        if (input.AnyGet(PlayerAction.MoveLeft)) now.x--;
        if (input.AnyGet(PlayerAction.MoveRight)) now.x++;
        if (now.x == 0)
        {
            if (input.AnyGet(PlayerAction.MoveUp)) now.y--;
            if (input.AnyGet(PlayerAction.MoveDown)) now.y++;
        }
        if (now != heading)
        {
            heading = now;
            step = now;
            nextStep = Time.unscaledTime + RepeatDelay;
        }
        else if (now != Vector2Int.zero && Time.unscaledTime >= nextStep)
        {
            step = now;
            repeated = true;
            nextStep = Time.unscaledTime + RepeatEvery;
        }
    }

    static bool Key(Key key) => Keyboard.current != null && Keyboard.current[key].wasPressedThisFrame;
}
