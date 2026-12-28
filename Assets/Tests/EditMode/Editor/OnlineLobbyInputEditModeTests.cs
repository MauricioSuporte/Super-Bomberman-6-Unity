#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Reflection;
using Assets.Scripts.Netcode;
using Mirror;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class OnlineLobbyInputEditModeTests
{
    const BindingFlags LayoutFields = BindingFlags.Instance | BindingFlags.NonPublic;

    static void SetLayoutField(object target, string name, object value) =>
        target.GetType().GetField(name, LayoutFields).SetValue(target, value);

    static void CheckControlsText(Transform parent, Vector2 size, string context, params TMP_Text[] labels)
    {
        var lines = new System.Collections.Generic.List<Rect>();
        foreach (var label in labels)
        {
            label.ForceMeshUpdate(true);
            var info = label.textInfo;
            Assert.IsFalse(label.isTextTruncated, context + label.text);
            Assert.Positive(info.characterCount, context);
            // Preview canvases have zero world scale until the first render.
            Assert.AreSame(parent, label.transform.parent);
            var matrix = Matrix4x4.TRS(label.transform.localPosition, label.transform.localRotation, label.transform.localScale);
            for (int row = 0; row < info.lineCount; row++)
            {
                var line = info.lineInfo[row];
                float right = float.NegativeInfinity;
                Rect box = default;
                for (int i = line.firstCharacterIndex; i <= line.lastCharacterIndex; i++)
                {
                    var c = info.characterInfo[i];
                    if (!c.isVisible) continue;
                    if (c.origin < right - .1f) Assert.Fail($"{context} overlapping columns on row {row} at {c.character}");
                    right = c.xAdvance;
                    var min = matrix.MultiplyPoint3x4(new Vector3(c.origin, c.descender));
                    var max = matrix.MultiplyPoint3x4(new Vector3(c.xAdvance, c.ascender));
                    box = box.width == 0 ? Rect.MinMaxRect(min.x, min.y, max.x, max.y) :
                        Rect.MinMaxRect(Mathf.Min(box.xMin, min.x), Mathf.Min(box.yMin, min.y),
                        Mathf.Max(box.xMax, max.x), Mathf.Max(box.yMax, max.y));
                }
                if (box.width <= 0) continue;
                if (box.xMin < -size.x / 2 - .1f || box.xMax > size.x / 2 + .1f ||
                    box.yMin < -size.y / 2 - .1f || box.yMax > size.y / 2 + .1f)
                    Assert.Fail($"{context} outside viewport: {box}, {label.name}, row {row}");
                foreach (var other in lines)
                    if (Mathf.Min(box.xMax, other.xMax) - Mathf.Max(box.xMin, other.xMin) > .1f &&
                        Mathf.Min(box.yMax, other.yMax) - Mathf.Max(box.yMin, other.yMin) > .1f)
                        Assert.Fail($"{context} overlap: {box} vs {other}, {label.name}, row {row}");
                lines.Add(box);
            }
        }
        Assert.IsNotEmpty(lines, context);
    }

    [TestCase(GameLanguage.English)]
    [TestCase(GameLanguage.PortugueseBr)]
    [TestCase(GameLanguage.Spanish)]
    [TestCase(GameLanguage.Japanese)]
    public void ControlsTextFitsEveryScreen(GameLanguage language)
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/Scenes/ControlsMenu.unity");
        var singleton = typeof(PlayerInputManager).GetProperty("Instance");
        var previous = singleton.GetValue(null);
        var oldLanguage = SaveSystem.Data.language;
        var actor = new GameObject("Layout profiles");
        actor.SetActive(false);
        try
        {
            SaveSystem.Data.language = (int)language;
            var input = actor.AddComponent<PlayerInputManager>();
            singleton.SetValue(null, input);
            var profile = input.GetPlayer(1);
            profile.SetBinding(PlayerAction.ActionL2, Binding.FromJoyButton(11, 12));
            ControlsConfigMenu menu = null;
            foreach (var root in scene.GetRootGameObjects())
                if ((menu = root.GetComponentInChildren<ControlsConfigMenu>(true)) != null) break;
            Assert.IsNotNull(menu);
            var type = typeof(ControlsConfigMenu);
            T Field<T>(string name) => (T)type.GetField(name, LayoutFields).GetValue(menu);
            var main = Field<TMP_Text>("menuText");
            for (var tr = main.transform; tr != null; tr = tr.parent) tr.gameObject.SetActive(true);
            SetLayoutField(menu, "cursorRenderer", null);
            SetLayoutField(menu, "targetPlayerId", 1);
            SetLayoutField(menu, "_menuTextBaseCaptured", true);
            main.textWrappingMode = TextWrappingModes.NoWrap;
            main.overflowMode = TextOverflowModes.Overflow;
            main.fontStyle |= FontStyles.Bold;
            main.verticalAlignment = VerticalAlignmentOptions.Top;
            var frame = Field<RectTransform>("referenceRect");
            frame.anchorMin = frame.anchorMax = Vector2.one * .5f;
            var states = type.GetField("state", LayoutFields);
            var actions = (PlayerAction[])type.GetField("BulkActions", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            Assert.Contains(PlayerAction.ActionL2, actions);
            foreach (var size in new[] { new Vector2(256,224), new Vector2(320,240), new Vector2(640,480),
                new Vector2(720,1600), new Vector2(1366,768), new Vector2(1920,1080), new Vector2(3440,1440), new Vector2(3840,2160) })
            {
                frame.sizeDelta = size;
                Assert.AreEqual(size, frame.rect.size);
                foreach (var state in System.Enum.GetValues(states.FieldType))
                foreach (float scale in new[] { .5f, .75f, 1f, 1.25f, 2f, 4f, 10f })
                {
                    states.SetValue(menu, state);
                    SetLayoutField(menu, "_currentUiScale", scale);
                    bool bulk = state.ToString() == "BulkRemap";
                    int count = bulk ? actions.Length : 1;
                    for (int step = 0; step < count; step++)
                    {
                        SetLayoutField(menu, "bulkStep", step);
                        SetLayoutField(menu, "blockedMessageUntil", step % 2 == 0 ? float.MaxValue : 0f);
                        SetLayoutField(menu, "blockedMessageLine", string.Format(GameTextDatabase.Controls.KeyAlreadyInUse, "RIGHT CONTROL") +
                            "\n" + GameTextDatabase.Controls.PleasePressAnotherKey);
                        type.GetMethod("RefreshText", LayoutFields).Invoke(menu, null);
                        var footer = Field<TMP_Text>("footerText");
                        if (bulk) StringAssert.Contains(GameTextDatabase.Online.ChatToggle, footer.text);
                        CheckControlsText(main.transform.parent, size, $"{language} {state} {size} x{scale} #{step}", main, footer);
                    }
                }
            }
            CheckTouchScreens(main, language);
        }
        finally
        {
            singleton.SetValue(null, previous);
            SaveSystem.Data.language = oldLanguage;
            Object.DestroyImmediate(actor);
            UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    static void CheckTouchScreens(TMP_Text source, GameLanguage language)
    {
        foreach (var size in new[] { new Vector2(720, 1600), new Vector2(960, 720), new Vector2(1920, 1080) })
        for (int page = 1; page <= 19; page++)
        {
            var go = new GameObject("Touch preview", typeof(RectTransform));
            try
            {
                var panel = (RectTransform)go.transform;
                panel.SetParent(source.transform.parent, false);
                panel.sizeDelta = size;
                var menu = go.AddComponent<TouchControlsMenu>();
                SetLayoutField(menu, "font", source.font);
                SetLayoutField(menu, "textMaterial", source.fontSharedMaterial);
                SetLayoutField(menu, "panel", panel);
                SetLayoutField(menu, "first", Mathf.Min(page, 10));
                SetLayoutField(menu, "confirmReset", page == 11);
                SetLayoutField(menu, "editing", page > 11);
                typeof(TouchControlsMenu).GetMethod("DrawContent", LayoutFields).Invoke(menu,
                    new object[] { size.y > size.x, Mathf.Max(0, page - 12) });
                CheckControlsText(panel, size, $"Touch {language} {size} #{page}", go.GetComponentsInChildren<TMP_Text>());
            }
            finally { Object.DestroyImmediate(go); }
        }
    }

    [TestCase(NetSync.NetMode.Host)]
    [TestCase(NetSync.NetMode.Client)]
    public void BigBomberAvailabilityFollowsTheActivePlayer(NetSync.NetMode mode)
    {
        var big = System.Array.Find(BomberSkinResourceCatalog.GetAvailableCharacters(),
            candidate => BomberSkinResourceCatalog.GetCharacterFolderName(candidate) == "BigBomber");
        Assert.AreEqual("BigBomber", BomberSkinResourceCatalog.GetCharacterFolderName(big));
        var p2 = new SaveData();
        p2.unlockedCharacters.Add("BigBomber");
        var roster = typeof(BombermanNetworkManager).GetProperty("RoomPlayers");
        var masks = typeof(BombermanNetworkManager).GetField("roomCharacterUnlocks",
            BindingFlags.NonPublic | BindingFlags.Static);
        var previousRoster = roster.GetValue(null);
        var previousMasks = masks.GetValue(null);
        var previousMode = NetSync.Mode;
        var root = new GameObject("Personal roster test");
        root.SetActive(false);
        try
        {
            NetSync.Mode = mode;
            roster.SetValue(null, new[] { 1, 2, 3 });
            masks.SetValue(null, new ushort[] { 0, UnlockProgress.CharacterUnlockMask(p2), 0 });
            var menu = root.AddComponent<BomberSkinSelectMenu>();
            Call(menu, "EnsureSelectableCharacters");
            var cursors = (IList)Field(menu, "players");
            var cursorType = cursors.GetType().GetGenericArguments()[0];
            for (int id = 1; id <= 3; id++)
            {
                var cursor = System.Activator.CreateInstance(cursorType, true);
                cursorType.GetField("playerId").SetValue(cursor, id);
                cursors.Add(cursor);
            }
            var available = typeof(BomberSkinSelectMenu).GetMethod("IsSelectionAvailable", Private);
            for (int i = 0; i < cursors.Count; i++)
            {
                Assert.AreEqual(i + 1, menu.ActiveOnlineSelectionPlayerId);
                Assert.AreEqual(i == 1, available.Invoke(menu, new object[] { big, BomberSkin.Palette1, null }));
                Assert.IsTrue(BombermanNetworkManager.CanChooseCharacter(i + 1, BomberCharacter.LadyBomber));
                cursorType.GetField("confirmed").SetValue(cursors[i], true);
            }
        }
        finally
        {
            roster.SetValue(null, previousRoster);
            masks.SetValue(null, previousMasks);
            NetSync.Mode = previousMode;
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void CharacterUnlockMigrationUsesStageRecordsWhenEveryPaletteWasGranted()
    {
        var save = new SaveData();
        foreach (var palette in BomberSkinResourceCatalog.BombermanSkins)
            save.unlockedSkins.Add(palette.ToString());
        save.slots[0].hardClearedStages.Add("Stage_1-6");
        var normalize = typeof(SaveSystem).GetMethod("NormalizeData", BindingFlags.Static | BindingFlags.NonPublic);
        normalize.Invoke(null, new object[] { save });
        normalize.Invoke(null, new object[] { save });
        CollectionAssert.AreEquivalent(new[] { "MechaBomber" }, save.unlockedCharacters);
    }

    [TestCase(BomberCharacter.Bomberman, BomberSkin.Palette2)]
    [TestCase(BomberCharacter.LadyBomber, BomberSkin.Palette1)]
    public void BattleResultUsesSelectionExpressionsAndGameplayFrames(BomberCharacter character, BomberSkin skin)
    {
        Sprite neutral = HudCharacterPortraitCatalog.LoadSelection(character, skin, 0);
        Sprite focused = HudCharacterPortraitCatalog.LoadSelection(character, skin, 1);
        Assert.IsNotNull(neutral);
        Assert.IsNotNull(focused);
        Assert.AreNotSame(neutral, focused);
        Sprite[] victory = PlayerBomberSkinController.GetBattleResultFrames(character, skin, true);
        Sprite[] timeOver = PlayerBomberSkinController.GetBattleResultFrames(character, skin, false);
        Assert.AreEqual(PlayerBomberSkinController.GetEndStageFrames(character, skin).Length, victory.Length);
        Assert.GreaterOrEqual(timeOver.Length, 2);
        Assert.AreNotSame(victory[0], timeOver[0]);
        Assert.AreSame(victory[0].texture, timeOver[0].texture);
    }

    [Test]
    public void CossackPaletteCycleCrossesFormsInBothDirections()
    {
        var character = System.Array.Find(BomberSkinResourceCatalog.GetAvailableCharacters(),
            candidate => BomberSkinResourceCatalog.GetCharacterFolderName(candidate) == "CossackBomber");
        Assert.AreEqual("CossackBomber", BomberSkinResourceCatalog.GetCharacterFolderName(character));
        var root = new GameObject("Cossack selection test");
        root.SetActive(false);
        try
        {
            var menu = root.AddComponent<BomberSkinSelectMenu>();
            Call(menu, "EnsureSelectableCharacters");
            var next = typeof(BomberSkinSelectMenu).GetMethod("FindAvailablePaletteIndex", Private);
            int count = BomberSkinResourceCatalog.CossackPalettesPerForm;
            foreach (int current in new[] { 0, count - 1, count, 2 * count - 1 })
            {
                foreach (int direction in new[] { -1, 1 })
                {
                    int index = (int)next.Invoke(menu, new object[] { character, current + direction, direction });
                    Assert.AreEqual((current + direction + 2 * count) % (2 * count), index);
                    var skin = (BomberSkin)(index + 1);
                    Assert.AreEqual(skin, BomberSkinResourceCatalog.NormalizeGeneratedSkin(character, skin));
                    Assert.IsNotNull(HudCharacterPortraitCatalog.LoadSelection(character, skin, 0));
                }
            }
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void CreationModePickerSkipsLockedBossRushInBothDirections()
    {
        var method = typeof(OnlineLobbyMenu).GetMethod("NextCreationMode", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.AreEqual(OnlineRoomMode.NormalGame, method.Invoke(null, new object[] { OnlineRoomMode.BattleMode, -1, false }));
        Assert.AreEqual(OnlineRoomMode.BattleMode, method.Invoke(null, new object[] { OnlineRoomMode.NormalGame, 1, false }));
        Assert.AreEqual(OnlineRoomMode.BossRush, method.Invoke(null, new object[] { OnlineRoomMode.NormalGame, 1, true }));
    }

    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    Keyboard keyboard;
    string savedName;
    InputSettings.UpdateMode savedMode;
    bool started;

    static object Field(object owner, string name) => owner.GetType().GetField(name, Private).GetValue(owner);
    static void Call(object owner, string name, params object[] args) => owner.GetType().GetMethod(name, Private).Invoke(owner, args);

    void PrepareLobby()
    {
        savedName = OnlineVersionAuthenticator.PlayerName;
        savedMode = InputSystem.settings.updateMode;
        started = true;
        if (PlayerInputManager.Instance == null) new GameObject("LobbyTestInput").AddComponent<PlayerInputManager>();
        OnlineVersionAuthenticator.PlayerName = "Mauricio";
        var browser = Object.FindAnyObjectByType<OnlineRoomBrowser>();
        browser.StopAllCoroutines();
        Call(browser, "ApplyDirectoryHealth", new OnlineDirectoryHealth
        { ok = true, protocol = OnlineVersionAuthenticator.ProtocolVersion, buildIdentity = OnlineVersionAuthenticator.ConnectionBuildIdentity, capacity = 3 });
    }

    [UnityTearDown]
    public IEnumerator Cleanup()
    {
        if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
        if (started)
        {
            OnlineVersionAuthenticator.PlayerName = savedName;
            InputSystem.settings.updateMode = savedMode;
        }
        if (Application.isPlaying) yield return new ExitPlayMode();
        started = false;
    }

    void Keys(params Key[] keys)
    {
        // Register edge tracking before manual input updates, as in the chat fixtures.
        _ = keyboard.enterKey.wasPressedThisFrame;
        _ = keyboard.numpadEnterKey.wasPressedThisFrame;
        _ = keyboard.escapeKey.wasPressedThisFrame;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
        InputSystem.Update();
    }

    [UnityTest]
    public IEnumerator TextEntryIgnoresGameplayBindingsAndUsesEnterEscape()
    {
        yield return new EnterPlayMode();
        yield return SceneManager.LoadSceneAsync(NetworkLobby.SceneName);
        yield return null;
        yield return null;
        PrepareLobby();
        var menu = Object.FindAnyObjectByType<OnlineLobbyMenu>();
        keyboard = InputSystem.AddDevice<Keyboard>();
        InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
        var profile = PlayerInputManager.Instance.GetPlayer(1);
        var bindings = profile.CloneBindings();
        var changed = profile.CloneBindings();
        changed[PlayerAction.ActionB] = new Binding { kind = BindKind.Key, key = KeyCode.M };
        changed[PlayerAction.Start] = new Binding { kind = BindKind.Key, key = KeyCode.N };
        profile.ApplyBindings(changed);
        try
        {
            Call(menu, "BeginNameEdit", "A");
            Keys();
            InputSystem.QueueTextEvent(keyboard, 'm');
            Keys(Key.M);
            Call(menu, "UpdateName");
            Assert.IsTrue(((GameObject)Field(menu, "nameRoot")).activeSelf, "Typing the back binding must keep the editor open.");
            Assert.AreEqual("Am", Field(menu, "editedName"));
            Keys();
            InputSystem.QueueTextEvent(keyboard, 'n');
            Keys(Key.N);
            Call(menu, "UpdateName");
            Assert.IsTrue(((GameObject)Field(menu, "nameRoot")).activeSelf);
            Keys(); Keys(Key.Enter);
            Assert.IsTrue(keyboard.enterKey.isPressed, "Injected Enter must be visible to Input System.");
            Call(menu, "UpdateName");
            Assert.IsFalse(((GameObject)Field(menu, "nameRoot")).activeSelf);
            Assert.AreEqual("Amn", OnlineVersionAuthenticator.PlayerName);
            Keys(); Call(menu, "BeginNameEdit", "OTHER");
            Keys(Key.Escape); Call(menu, "UpdateName");
            Assert.IsFalse(((GameObject)Field(menu, "nameRoot")).activeSelf);
            Assert.AreEqual("Amn", OnlineVersionAuthenticator.PlayerName);

            Keys(); Call(menu, "OpenPassword", null, false);
            Call(menu, "UpdatePassword"); // Subscribe physical text input.
            foreach (char c in "123456") InputSystem.QueueTextEvent(keyboard, c);
            Keys(Key.M); Call(menu, "UpdatePassword");
            Assert.IsTrue((bool)Field(menu, "passwordOpen"));
            Keys(); Keys(Key.Enter); Call(menu, "UpdatePassword");
            Assert.AreEqual("123456", Field(menu, "creationPassword"));
            Assert.IsFalse((bool)Field(menu, "passwordOpen"));
        }
        finally { profile.ApplyBindings(bindings); }
    }

    [UnityTest]
    public IEnumerator ThreeRoomBrowserShowsMatchesAndBlocksEntryAtCapacity()
    {
        yield return new EnterPlayMode();
        yield return SceneManager.LoadSceneAsync(NetworkLobby.SceneName);
        yield return null;
        yield return null;
        PrepareLobby();
        var browser = Object.FindAnyObjectByType<OnlineRoomBrowser>();
        var menu = Object.FindAnyObjectByType<OnlineLobbyMenu>();
        Assert.AreEqual("Mauricio's Room", menu.GetType().GetProperty("CurrentRoomName", Private).GetValue(menu));
        browser.Rooms.Clear();
        browser.Rooms.Add(new OnlineListedRoom { id = "a", creator = "Mauricio", name = "Mauricio's Room", mode = "BattleMode", players = 2, maxPlayers = 6, available = true, uri = "kcp://127.0.0.1:7777" });
        browser.Rooms.Add(new OnlineListedRoom { id = "b", creator = "Mene", name = "Mene's Room", mode = "NormalGame", players = 4, maxPlayers = 4, available = false, inMatch = true, uri = "kcp://127.0.0.1:7778" });
        browser.Rooms.Add(new OnlineListedRoom { id = "c", creator = "Suporte", name = "Suporte's Room", mode = "BossRush", players = 3, maxPlayers = 4, requiresPassword = true, available = true, uri = "kcp://127.0.0.1:7779" });
        Call(menu, "Update");
        Assert.IsTrue(browser.AtCapacity);
        var buttons = (System.Collections.Generic.List<UnityEngine.UI.Button>)Field(menu, "roomButtons");
        Assert.AreEqual(3, buttons.Count);
        var first = buttons[0].GetComponent<RectTransform>();
        var last = buttons[2].GetComponent<RectTransform>();
        float topPadding = -first.anchoredPosition.y - first.rect.height / 2;
        float bottomPadding = 92 + last.anchoredPosition.y - last.rect.height / 2;
        Assert.AreEqual(4, topPadding);
        Assert.AreEqual(topPadding, bottomPadding);
        Assert.IsFalse(buttons[1].interactable);
        Assert.IsTrue(buttons[1].gameObject.activeInHierarchy);
        Assert.IsFalse(((UnityEngine.UI.Button)Field(menu, "browseCreateButton")).interactable);
        var state = buttons[1].transform.Find("Header/RoomState").GetComponent<TextMeshProUGUI>();
        StringAssert.Contains(GameTextDatabase.Online.MatchInProgress, state.text);
        browser.Rooms[1].spectatorLimit = 2;
        browser.Rooms[1].spectators = 1;
        Call(menu, "Update");
        Assert.IsTrue(buttons[1].interactable);
        StringAssert.Contains("1/2", state.text);
        browser.Rooms[1].spectators = 2;
        Call(menu, "Update");
        Assert.IsFalse(buttons[1].interactable);
        browser.JoinRoom(browser.Rooms[1]);
        Assert.IsFalse(NetworkClient.active, "Match in progress must never start a client connection.");
        browser.CreateRoom();
        Assert.IsFalse(browser.Creating, "A full directory must not allocate a fourth room.");
        yield return null;
        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) Capture(menu, "three-rooms-discord");
    }

    [UnityTest]
    public IEnumerator LobbyScreensKeepRegionsHintsAndSpatialNavigation()
    {
        yield return new EnterPlayMode();
        yield return SceneManager.LoadSceneAsync(NetworkLobby.SceneName);
        yield return null;
        yield return null;
        PrepareLobby();
        int savedLanguage = SaveSystem.Data.language;
        var browser = Object.FindAnyObjectByType<OnlineRoomBrowser>();
        var menu = Object.FindAnyObjectByType<OnlineLobbyMenu>();
        bool capture = SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
        try
        {
            foreach (var language in new[] { GameLanguage.PortugueseBr, GameLanguage.English })
            {
                SaveSystem.Data.language = (int)language;
                string suffix = "-" + language.ToString().ToLowerInvariant();
                browser.Rooms.Clear();
                Call(menu, "Update");
                var hint = (TextMeshProUGUI)Field(menu, "hintLabel");
                Assert.IsTrue(hint.gameObject.activeInHierarchy, "Every lobby screen explains its controls.");
                Assert.AreEqual(GameTextDatabase.Online.HintBrowse, hint.text);
                StringAssert.Contains("Mauricio", ((TextMeshProUGUI)Field(menu, "browserName")).text);
                if (capture) Capture(menu, "redesign-browser-empty" + suffix);

                browser.Rooms.Add(new OnlineListedRoom { id = "a", creator = "Mauricio", name = "Mauricio's Room", mode = "BattleMode", players = 2, maxPlayers = 6, available = true, uri = "kcp://127.0.0.1:7777" });
                browser.Rooms.Add(new OnlineListedRoom { id = "b", creator = "Mene", name = "Sala dos Amigos de Sexta", mode = "NormalGame", players = 4, maxPlayers = 4, inMatch = true, spectators = 1, spectatorLimit = 2, uri = "kcp://127.0.0.1:7778" });
                browser.Rooms.Add(new OnlineListedRoom { id = "c", creator = "Suporte", name = "Suporte's Room", mode = "BossRush", players = 3, maxPlayers = 4, requiresPassword = true, available = true, uri = "kcp://127.0.0.1:7779" });
                Call(menu, "Update");
                var rooms = (System.Collections.Generic.List<UnityEngine.UI.Button>)Field(menu, "roomButtons");
                browser.Rooms[0].playerNames = new[] { "Mauricio", "Pássaro" };
                menu.GetType().GetField("Waiting", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .SetValue(menu, new[] { new OnlineChatOverlay.Visitor { name = "Ana", active = true },
                        new OnlineChatOverlay.Visitor { name = "Pedro" } });
                Call(menu, "Update");
                Assert.IsNull(rooms[0].transform.Find("Header/Activity0"));
                var header = rooms[0].transform.parent.Find("Waiting");
                Assert.AreEqual("Pedro", header.Find("Participant1").GetComponent<TextMeshProUGUI>().text);
                var online = header.Find("Activity0").GetComponent<UnityEngine.UI.Image>().color;
                var idle = header.Find("Activity1").GetComponent<UnityEngine.UI.Image>().color;
                Assert.Greater(online.g, online.r);
                Assert.Greater(idle.r, idle.g);
                SetCursor(menu, rooms[0]);
                Call(menu, "Update");
                Assert.AreSame(rooms[1], Neighbour(menu, rooms[0], 0, -1), "Down moves to the next room card.");
                Assert.AreSame(Field(menu, "leaveButton"), Neighbour(menu, (UnityEngine.UI.Button)Field(menu, "nameButton"), -1, 0), "Footer buttons share a row.");
                StringAssert.Contains("1/2", rooms[1].transform.Find("Header/RoomState").GetComponent<TextMeshProUGUI>().text);
                Assert.IsTrue(rooms[2].transform.Find("Header/Lock").gameObject.activeSelf, "Password rooms show a lock tag.");
                if (capture) Capture(menu, "redesign-browser-rooms" + suffix);

                browser.Rooms.RemoveAt(2);
                menu.GetType().GetField("creationOpen", Private).SetValue(menu, true);
                SetCursor(menu, (UnityEngine.UI.Button)Field(menu, "modeButton"));
                Call(menu, "Update");
                Assert.AreEqual(GameTextDatabase.Online.HintForm, hint.text);
                Assert.AreEqual(GameTextDatabase.Online.DescMode(OnlineRoomMode.BattleMode), ((TextMeshProUGUI)Field(menu, "creationDescription")).text);
                Assert.AreSame(Field(menu, "passwordButton"), Neighbour(menu, (UnityEngine.UI.Button)Field(menu, "modeButton"), 0, -1));
                if (capture) Capture(menu, "redesign-create" + suffix);
                Call(menu, "BeginNameEdit", "Mauricio");
                Call(menu, "UpdateName");
                if (capture) Capture(menu, "redesign-name" + suffix);
                Call(menu, "CloseName");
                menu.GetType().GetField("creationOpen", Private).SetValue(menu, false);
            }

            SaveSystem.Data.language = (int)GameLanguage.PortugueseBr;
            var manager = Object.FindAnyObjectByType<BombermanNetworkManager>();
            if (manager.transport is kcp2k.KcpTransport transport) transport.Port = 0;
            manager.StartHost();
            float timeout = Time.realtimeSinceStartup + 3f;
            while (BombermanNetworkManager.LocalRoomPlayerId == 0 && Time.realtimeSinceStartup < timeout) yield return null;
            Assert.AreEqual(1, BombermanNetworkManager.LocalRoomPlayerId);
            yield return null;
            Call(menu, "Update");
            Call(menu, "Update");
            var slots = (UnityEngine.UI.Button[])Field(menu, "slotButtons");
            Assert.AreSame(slots[3], Neighbour(menu, slots[1], 0, -1), "Down keeps the column in the player grid.");
            Assert.AreSame(slots[1], Neighbour(menu, slots[0], 1, 0), "Right moves across the grid row.");
            Assert.AreEqual(GameTextDatabase.Online.HintRoom, ((TextMeshProUGUI)Field(menu, "hintLabel")).text);
            string status = ((TextMeshProUGUI)Field(menu, "arrivalNotice")).text;
            Assert.IsTrue(status == GameTextDatabase.Online.YouJoined || status == GameTextDatabase.Online.NeedMorePlayers, status);
            StringAssert.Contains(GameTextDatabase.Online.AdminTag, ((TextMeshProUGUI[])Field(menu, "slotBadges"))[0].text);
            StringAssert.Contains(GameTextDatabase.Online.YouTag, ((TextMeshProUGUI[])Field(menu, "slotBadges"))[0].text);
            Assert.IsFalse(((GameObject)Field(menu, "timeoutRoot")).activeSelf, "The lobby countdown lives in the room header.");
            StringAssert.Contains(":", ((TextMeshProUGUI)Field(menu, "roomTimer")).text);
            SetCursor(menu, slots[3]);
            Call(menu, "Update");
            if (capture) Capture(menu, "redesign-room-portuguesebr");
        }
        finally
        {
            SaveSystem.Data.language = savedLanguage;
            if (NetworkServer.active || NetworkClient.active) BombermanNetworkManager.LeaveRoom();
        }
        yield return null;
    }

    static void SetCursor(OnlineLobbyMenu menu, UnityEngine.UI.Button button) =>
        menu.GetType().GetField("cursorButton", Private).SetValue(menu, button);

    static UnityEngine.UI.Button Neighbour(OnlineLobbyMenu menu, UnityEngine.UI.Button from, int dx, int dy)
    {
        var buttons = (System.Collections.Generic.List<UnityEngine.UI.Button>)Field(menu, "navigationButtons");
        buttons.Clear();
        foreach (var button in Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsInactive.Exclude))
            if (button.interactable && button.transform.IsChildOf(((GameObject)Field(menu, "canvasRoot")).transform)) buttons.Add(button);
        return (UnityEngine.UI.Button)menu.GetType().GetMethod("Neighbour", Private).Invoke(menu, new object[] { from, dx, dy });
    }

    static void Capture(OnlineLobbyMenu menu, string name)
    {
        // Render the actual runtime uGUI with representative local data, without publishing test rooms.
        var canvas = ((GameObject)Field(menu, "canvasRoot")).GetComponent<Canvas>();
        var actor = new GameObject("LobbyPreviewCamera", typeof(Camera));
        var camera = actor.GetComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
        camera.transform.position = new Vector3(0, 0, -100);
        var render = new RenderTexture(1280, 1120, 24);
        camera.targetTexture = render;
        var safe = (RectTransform)Field(menu, "safeRect");
        var fitter = safe.GetComponent<UICameraViewportFitter>();
        fitter.enabled = false;
        canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 10;
        safe.anchorMin = Vector2.zero; safe.anchorMax = Vector2.one; safe.offsetMin = safe.offsetMax = Vector2.zero;
        ((RectTransform)Field(menu, "panelRect")).localScale = Vector3.one * 5;
        Canvas.ForceUpdateCanvases();
        camera.Render();
        var previous = RenderTexture.active;
        RenderTexture.active = render;
        var image = new Texture2D(1280, 1120, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, 1280, 1120), 0, 0); image.Apply();
        Directory.CreateDirectory("Captures/OnlineLobby");
        File.WriteAllBytes(Path.GetFullPath("Captures/OnlineLobby/" + name + ".png"), image.EncodeToPNG());
        RenderTexture.active = previous;
        camera.targetTexture = null;
        Object.Destroy(image); Object.Destroy(render); Object.Destroy(actor);
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.worldCamera = null; fitter.enabled = true;
    }
}
#endif
