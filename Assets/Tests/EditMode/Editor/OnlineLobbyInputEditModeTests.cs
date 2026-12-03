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
            masks.SetValue(null, new byte[] { 0, UnlockProgress.CharacterUnlockMask(p2), 0 });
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
        var state = buttons[1].transform.Find("RoomState").GetComponent<TextMeshProUGUI>();
        StringAssert.Contains(GameTextDatabase.Online.MatchInProgress, state.text);
        StringAssert.Contains("0/0", state.text);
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
        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) Capture(menu);
    }

    static void Capture(OnlineLobbyMenu menu)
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
        File.WriteAllBytes(Path.GetFullPath("Captures/OnlineLobby/three-rooms-discord.png"), image.EncodeToPNG());
        RenderTexture.active = previous;
        camera.targetTexture = null;
        Object.Destroy(image); Object.Destroy(render); Object.Destroy(actor);
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.worldCamera = null; fitter.enabled = true;
    }
}
#endif
