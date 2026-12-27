using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

// Pages, focus and input shared by the hub and the result of a run. Pad, keys, mouse and fingers all work.
public abstract class RoguePages : MonoBehaviour
{
    const float RepeatDelay = 0.26f, RepeatEvery = 0.09f;

    protected StageUi ui;
    protected readonly List<StagePage> pages = new();
    protected StagePage Top => pages.Count > 0 ? pages[^1] : null;
    protected bool Busy { get; set; } // Nothing listens while a scene goes away.

    Vector2 pointer, lastPointer = new(-1f, -1f);
    Vector2Int heading;
    float nextStep;
    bool swallow = true, wasTouching;

    protected enum Sound { Move, Select, Back, Denied, Prize, Relic, Curse, Clear, Doors, Enter, Armor, Danger, Fusion, Lost, Won }

    protected static void Play(Sound sound)
    {
        var sounds = RogueSounds.All;
        if (!sounds) return;
        var clip = sound switch { Sound.Move => sounds.move, Sound.Select => sounds.select, Sound.Back => sounds.back, Sound.Denied => sounds.denied,
            Sound.Clear => RogueRun.IsBoss || sounds.clear.Length == 0 ? sounds.bossClear : sounds.clear[Mathf.Min(RogueRun.State.room - RogueRun.World + 1, sounds.clear.Length - 1)],
            Sound.Doors => InTune(sounds.doors), Sound.Enter => InTune(sounds.enter), Sound.Armor => sounds.armor, Sound.Danger => sounds.danger, Sound.Fusion => sounds.fusion,
            Sound.Lost => sounds.lost, Sound.Won => sounds.won, Sound.Relic => sounds.relic, Sound.Curse => sounds.curse, _ => sounds.prize };
        if (clip && GameMusicController.Instance) GameMusicController.Instance.PlayLocalSfxIgnoringListenerPause(clip, sound == Sound.Move ? 0.6f : 0.9f);
    }

    // The same sound in the key of the song that plays: one for each world, the last one for the rivals.
    static AudioClip InTune(AudioClip[] clips) => clips.Length == 0 ? null : clips[Mathf.Min(RogueRun.IsBoss ? clips.Length - 1 : RogueRun.World - 1, clips.Length - 1)];

    protected StagePage Open(string name, bool dim = false)
    {
        MobileControlsRoot.EnsureEvents();
        var page = new StagePage(ui, name, dim) { back = Close };
        pages.Add(page);
        return page;
    }

    protected void Close()
    {
        if (pages.Count == 0) return;
        var page = Top;
        pages.RemoveAt(pages.Count - 1);
        page.Close();
        Top?.Refresh();
    }

    protected void Run()
    {
        ui.Fit();
        var page = Top;
        if (page == null || Busy) return;
        bool pointed = ReadPointer(out bool pressed, out bool cancelled, out int wheel);
        var input = PlayerInputManager.Instance;
        bool accept = input != null && (input.AnyGetDown(PlayerAction.ActionA) || input.AnyGetDown(PlayerAction.Start));
        bool back = cancelled || input != null && input.AnyGetDown(PlayerAction.ActionB) || Keyboard.current is { } keys && keys.escapeKey.wasPressedThisFrame;
        // A button still held from the arena must not press anything here.
        if (swallow)
        {
            if (accept || back || pressed || input != null && (input.AnyGet(PlayerAction.ActionA) || input.AnyGet(PlayerAction.ActionB))) return;
            swallow = false;
        }
        var step = ReadStep(input);
        if (wheel != 0 && page.CanScroll) page.ScrollRows(-wheel);
        if (pointed && page.At(pointer) is { } under)
        {
            if (page.Focus != under) page.SetFocus(under);
            if (pressed)
            {
                if (under.adjust != null && under.enabled) { under.adjust(pointer.x < under.area.center.x ? -1 : 1); Play(Sound.Move); page.Refresh(); }
                else Press(page, under);
                return;
            }
        }
        if (back && page.back != null) { Play(Sound.Back); page.back(); return; }
        if (step != Vector2Int.zero)
        {
            if (step.x != 0 && page.Focus is { adjust: not null, enabled: true } item) { item.adjust(step.x); page.Refresh(); Play(Sound.Move); }
            else if (page.Move(step)) Play(Sound.Move);
        }
        else if (accept && page.Focus != null) Press(page, page.Focus);
        page = Top;
        page?.Pulse(Time.unscaledTime);
        page?.animate?.Invoke(Time.unscaledTime);
    }

    protected void Swallow() => swallow = true;

    void Press(StagePage page, StageWidget widget)
    {
        if (!widget.enabled || widget.press == null && widget.adjust == null) { Play(Sound.Denied); return; }
        if (widget.press == null) widget.adjust(1);
        else widget.press();
        Play(Sound.Select);
        if (Top == page) page.Refresh();
    }

    bool ReadPointer(out bool pressed, out bool cancelled, out int wheel)
    {
        pressed = cancelled = false;
        wheel = 0;
        if (Touchscreen.current is { } screen && (screen.primaryTouch.press.isPressed || wasTouching))
        {
            var touch = screen.primaryTouch;
            var place = touch.position.ReadValue();
            pointer = ui.FromScreen(place);
            pressed = touch.press.wasPressedThisFrame && !(MobileControlsRoot.Instance && MobileControlsRoot.Instance.Covers(place));
            wasTouching = touch.press.isPressed;
            return pressed;
        }
        if (Mouse.current is not { } mouse) return false;
        var position = mouse.position.ReadValue();
        bool moved = lastPointer.x >= 0f && (position - lastPointer).sqrMagnitude > 0.5f;
        lastPointer = position;
        pointer = ui.FromScreen(position);
        pressed = mouse.leftButton.wasPressedThisFrame;
        cancelled = mouse.rightButton.wasPressedThisFrame;
        float roll = mouse.scroll.ReadValue().y;
        wheel = roll > 0.01f ? 1 : roll < -0.01f ? -1 : 0;
        if ((moved || pressed) && !Cursor.visible) Cursor.visible = true;
        return moved || pressed;
    }

    Vector2Int ReadStep(PlayerInputManager input)
    {
        if (input == null) return default;
        var now = Vector2Int.zero;
        if (input.AnyGet(PlayerAction.MoveLeft)) now.x--;
        if (input.AnyGet(PlayerAction.MoveRight)) now.x++;
        if (now.x == 0 && input.AnyGet(PlayerAction.MoveUp)) now.y--;
        if (now.x == 0 && input.AnyGet(PlayerAction.MoveDown)) now.y++;
        bool fresh = now != heading;
        heading = now;
        if (now == Vector2Int.zero || !fresh && Time.unscaledTime < nextStep) return default;
        nextStep = Time.unscaledTime + (fresh ? RepeatDelay : RepeatEvery);
        return now;
    }

    // ----- Pieces -----

    protected static Sprite PictureOf(string kind, RogueItem item) => kind switch
    {
        "character" => Portrait(item.id),
        "relic" or "curse" => RogueArt.Icon(item.icon),
        _ => RogueArt.Get(RogueArt.Mark.Hammer)
    };

    protected static Sprite Portrait(string folder, int skin = 1)
    {
        var character = CharacterOf(folder);
        return HudCharacterPortraitCatalog.LoadSelection(character, BomberSkinResourceCatalog.NormalizeGeneratedSkin(character, (BomberSkin)skin), 0);
    }

    protected static BomberCharacter CharacterOf(string folder) =>
        Array.Find(BomberSkinResourceCatalog.GetAvailableCharacters(), one => BomberSkinResourceCatalog.GetCharacterFolderName(one) == folder);

    // Name in gold, two lines below it.
    protected sealed class Card
    {
        public readonly TextMeshProUGUI name, text;
        public readonly RectTransform root;

        public Card(StageUi ui, Transform parent, Rect area, bool large = false)
        {
            float line = large ? 13f : 10f;
            root = ui.Group("Card", parent, area);
            ui.Window(root, new Rect(0f, 0f, area.width, area.height), large ? StageUi.Dark : StageUi.Glass);
            name = ui.Label(root, new Rect(5f, 2f, area.width - 10f, line + 1f), "", large ? 9f : 7f, TextAlignmentOptions.Left, StageUi.Focus);
            text = ui.Label(root, new Rect(5f, line + 3f, area.width - 10f, area.height - line - 5f), "", large ? 8f : 6.5f, TextAlignmentOptions.TopLeft, StageUi.Text, true);
            if (!large) return;
            // Long words of some language shrink before they leave the card.
            text.enableAutoSizing = true;
            text.fontSizeMax = text.fontSize;
            text.fontSizeMin = text.fontSize * 0.75f;
        }

        public void Say(string title, string words)
        {
            if (name.text != title) name.text = title;
            if (text.text != words) text.text = words;
        }
    }
}
