using System.Text;
using System.Collections.Generic;
using Assets.Scripts.MenuBackgrounds;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Assets.Scripts.Netcode
{
    public partial class OnlineLobbyMenu : MonoBehaviour
    {
        public bool ChatModalOpen => (nameRoot != null && nameRoot.activeSelf) || passwordOpen || creationOpen || NamePadReleasing;
        GameObject canvasRoot;
        [SerializeField] TMP_FontAsset lobbyFont;
        [SerializeField] AudioClip moveCursorSfx;
        [SerializeField] AudioClip confirmSfx, returnSfx;
        Image background;
        Sprite[] backgroundFrames;
        string backgroundTitle;
        RectTransform panelRect;
        RectTransform safeRect;
        RectTransform roomContent;
        ScrollRect roomScroll;
        TextMeshProUGUI details;
        GameObject roomEventSystem;
        Button hostButton, configureButton, leaveButton;
        Button modeButton, capacityButton, passwordButton;
        TextMeshProUGUI modeLeft, modeRight, capacityLeft, capacityRight;
        GameObject nameRoot;
        TextMeshProUGUI nameText, nameTitle, nameHints;
        string editedName = "";
        int nameCursor, nameTextFrame = -1;
        bool invalidName, nameRejectionShown;
        const string NameCharacters = " ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_-";
        GameObject passwordRoot;
        TextMeshProUGUI passwordText, passwordTitle, passwordHints;
        readonly int[] passwordDigits = new int[6];
        int passwordDigit;
        bool privateRoom, passwordOpen, createAfterPassword;
        string creationPassword = "";
        OnlineListedRoom passwordRoom;
        OnlineRoomMode selectedMode = OnlineRoomMode.BattleMode;
        OnlineRoomBrowser browser;
        GameObject browserRoot;
        TextMeshProUGUI browserName, browserStatus, browserCount, emptyRoomList;
        Image browserBanner;
        Button nameButton, updateButton, discordButton;
        bool nameRequired;
        int NameLength => editingRoomName ? MaxRoomNameLength : OnlineVersionAuthenticator.MaxPlayerNameLength;
        readonly List<Button> roomButtons = new();
        readonly List<OnlineListedRoom> visibleRooms = new();
        bool roomSceneTransition;
        Button cursorButton;
        bool chooseRoomCursor, wasConnected, startWasAvailable;
        readonly List<Button> navigationButtons = new();
        float nextNavigation;
        TextMeshProUGUI timeoutLabel;
        GameObject timeoutRoot;


        void OnEnable() => SceneManager.sceneLoaded += OnRoomSceneLoaded;

        void OnDisable()
        {
            SceneManager.sceneLoaded -= OnRoomSceneLoaded;
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null)
                UnityEngine.InputSystem.Keyboard.current.onTextInput -= TypeName;
#endif
            CloseTouchKeyboard();
            ReleaseRoomEventSystem();
        }

        void OnRoomSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == NetworkLobby.SceneName)
            {
                roomSceneTransition = false;
                if (!Application.isBatchMode && GameMusicController.Instance != null)
                    GameMusicController.Instance.PlayDefaultMusic(false);
            }
        }

        void Start()
        {
            var manager = NetworkManager.singleton;
            if (manager == null || !manager.enabled) return;
            browser = GetComponent<OnlineRoomBrowser>();
            if (manager is BombermanNetworkManager dedicated && dedicated.IsDedicatedServer)
            {
                if (!NetworkServer.active)
                {
                    manager.maxConnections += OnlineVersionAuthenticator.SpectatorLimit;
                    manager.StartServer();
                }
                return;
            }
            CreateRoomCanvas();
            if (GetComponent<OnlineChatOverlay>() == null)
                gameObject.AddComponent<OnlineChatOverlay>().SetFont(lobbyFont);
            if (GameMusicController.Instance != null)
                GameMusicController.Instance.PlayDefaultMusic(false);
        }

        void Update()
        {
            if (canvasRoot == null) return;
            bool inRoom = NetworkServer.active || NetworkClient.isConnected;
            OpenCommunityRoom(inRoom);
            float remaining = BombermanNetworkManager.RoomTimeoutSeconds;
            bool inLobby = SceneManager.GetActiveScene().name == NetworkLobby.SceneName;
            // In the lobby the countdown lives in the room header; elsewhere only the idle warning overlays gameplay.
            timeoutRoot.SetActive(inRoom && !inLobby && remaining <= 60);
            timeoutLabel.fontSize = 7;
            timeoutLabel.text = string.Format(GameTextDatabase.Online.IdleTimeout,
                System.TimeSpan.FromSeconds(Mathf.CeilToInt(remaining)).ToString(@"mm\:ss"));

            bool lobby = !roomSceneTransition && SceneManager.GetActiveScene().name == NetworkLobby.SceneName;
            if (lobby) EnsureRoomEventSystem();
            canvasRoot.SetActive(lobby);
            if (!canvasRoot.activeSelf) return;
            var text = GameTextDatabase.Online;
            UpdateBackground(text);
            bool connected = NetworkServer.active || NetworkClient.isConnected;
            if (connected != wasConnected) chooseRoomCursor = connected;
            wasConnected = connected;
            bool idle = !NetworkServer.active && !NetworkClient.active;
            bool incompatible = OnlineVersionAuthenticator.VersionRejected || (browser != null && browser.VersionBlocked);
            if (incompatible)
            {
                if (nameRoot.activeSelf) CloseName();
                passwordOpen = false;
                CloseTouchKeyboard();
                passwordRoot.SetActive(false);
            }
            nameButton.gameObject.SetActive(idle && !incompatible);
            updateButton.gameObject.SetActive(idle && incompatible && !Application.isEditor);
            updateButton.GetComponentInChildren<TextMeshProUGUI>(true).text = text.RunUpdater;
            roomScroll.gameObject.SetActive(!incompatible);
            nameButton.GetComponentInChildren<TextMeshProUGUI>(true).text = text.EditName;
            hostButton.gameObject.SetActive(idle && lobby && creationOpen && !incompatible);
            hostButton.interactable = browser != null && browser.DirectoryConfigured && browser.CanUseOnline && !browser.Creating && !browser.AtCapacity;
            passwordButton.gameObject.SetActive(idle && creationOpen && !incompatible);
            modeButton.gameObject.SetActive(idle && creationOpen && !incompatible);
            capacityButton.gameObject.SetActive(idle && creationOpen && !incompatible);
            modeButton.interactable = capacityButton.interactable = browser != null && !browser.Creating;
            configureButton.gameObject.SetActive(lobby && BombermanNetworkManager.CanConfigure);
            configureButton.interactable = BombermanNetworkManager.RoomPlayers.Length >= 2;
            hostButton.GetComponentInChildren<TextMeshProUGUI>(true).text = text.Host;
            configureButton.GetComponentInChildren<TextMeshProUGUI>(true).text = configureButton.interactable ? text.StartGame : text.NeedTwoPlayers;
            bool inviteVisible = connected && lobby && browser != null && browser.InviteLink.Length > 0;
            inviteButton.gameObject.SetActive(inviteVisible);
            inviteButton.GetComponentInChildren<TextMeshProUGUI>(true).text = Time.unscaledTime < copiedUntil ? text.Copied : text.Invite;
            leaveButton.GetComponentInChildren<TextMeshProUGUI>(true).text = idle ? text.Back : text.Leave;
            LayoutLeaveButton(idle, connected, inviteVisible);
            string status = "";
            if (!connected && (NetworkClient.active || (browser != null && browser.Creating && !creationOpen))) status = ConnectingText(text);
            else if (!connected && !idle && OnlineVersionAuthenticator.VersionRejected) status = text.VersionMismatch;
            UpdateRoomPresentation(connected, text);
            details.text = status;
            details.gameObject.SetActive(!idle && !connected);
            UpdateBrowser(idle && lobby && !creationOpen);
            UpdateCreationForm(idle && !incompatible);
            UpdateHintBar(idle, connected, incompatible, text);
            if (!OnlineVersionAuthenticator.NameRejected) nameRejectionShown = false;
            if (idle && !incompatible && OnlineVersionAuthenticator.NameRejected && !nameRejectionShown)
            {
                nameRejectionShown = true;
                OpenName();
            }
            if (!OnlineChatOverlay.BlocksLocalInput && !GameUpdateController.IsOpen)
            {
                if (nameRoot.activeSelf) UpdateName(); else if (passwordOpen) UpdatePassword(); else UpdateNavigation();
            }
        }

        // Generated from the layered Resources art; regenerated only when the localized title changes.
        void UpdateBackground(OnlineRoomText text)
        {
            var style = MenuBackgroundStyle.OnlineLobby;
            string title = text.LobbyTitle;
            if (backgroundFrames == null || backgroundTitle != title)
            {
                backgroundTitle = title;
                backgroundFrames = MenuBackgroundGenerator.GetFrames(style, title);
            }
            var frame = MenuBackgroundGenerator.FrameAt(backgroundFrames, style, Time.unscaledTime);
            if (frame != null && background.sprite != frame) background.sprite = frame;
        }

        void CreateRoomCanvas()
        {
            canvasRoot = new GameObject("OnlineRoomCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasRoot.transform.SetParent(transform, false);
            var canvas = canvasRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            canvas.pixelPerfect = true;
            var scaler = canvasRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            var safe = new GameObject("SafeFrame", typeof(RectTransform), typeof(UICameraViewportFitter));
            safe.transform.SetParent(canvasRoot.transform, false);
            safeRect = safe.GetComponent<RectTransform>();
            var panel = new GameObject("RoomPanel", typeof(RectTransform));
            panel.transform.SetParent(safe.transform, false);
            panelRect = panel.GetComponent<RectTransform>();
            Position(panelRect, 0, 0, 256, 224);
            var art = new GameObject("Background", typeof(RectTransform), typeof(Image));
            art.transform.SetParent(panel.transform, false);
            Position(art.GetComponent<RectTransform>(), 0, 0, 256, 224);
            background = art.GetComponent<Image>();
            background.raycastTarget = false;
            UpdateBackground(GameTextDatabase.Online);
            timeoutRoot = new GameObject("RoomTimeout", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            timeoutRoot.transform.SetParent(transform, false);
            timeoutRoot.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            timeoutRoot.GetComponent<Canvas>().sortingOrder = 200;
            var timeoutSafe = new GameObject("SafeFrame", typeof(RectTransform), typeof(UICameraViewportFitter));
            timeoutSafe.transform.SetParent(timeoutRoot.transform, false);
            timeoutLabel = Label(timeoutSafe.transform, "Timeout", 0, 0, 246, 20, 7);
            timeoutLabel.rectTransform.anchorMin = timeoutLabel.rectTransform.anchorMax = new Vector2(0.5f, 1);
            timeoutLabel.rectTransform.anchoredPosition = new Vector2(0, -16);
            timeoutLabel.textWrappingMode = TextWrappingModes.Normal;
            timeoutRoot.SetActive(false);
            CreatePixelPanels(panel.transform);
            details = Label(panel.transform, "Connecting", 0, 8, 212, 24, 8);
            details.color = Gold;
            details.textWrappingMode = TextWrappingModes.Normal;
            details.overflowMode = TextOverflowModes.Truncate;
            hostButton = MakeButton(panel.transform, "Create", 0, -50, CreateSelectedRoom);
            Position(hostButton.GetComponent<RectTransform>(), 0, -50, 212, 16);
            SetStyle(hostButton, ButtonStyle.Primary);
            inviteButton = MakeButton(panel.transform, "Invite", 54, -70, () =>
            {
                GUIUtility.systemCopyBuffer = browser.InviteLink;
                copiedUntil = Time.unscaledTime + 2;
            });
            Position(inviteButton.GetComponent<RectTransform>(), 54, -70, 104, 14);
            configureButton = MakeButton(panel.transform, "Configure", 0, -52, BombermanNetworkManager.ServerBeginConfiguration);
            Position(configureButton.GetComponent<RectTransform>(), 0, -52, 212, 16);
            SetStyle(configureButton, ButtonStyle.Primary);
            leaveButton = MakeButton(panel.transform, "Leave", 0, -70, LeaveLobby);
            modeButton = MakeButton(panel.transform, "RoomType", 0, 33, () => ChangeMode(1));
            capacityButton = MakeButton(panel.transform, "Capacity", 0, -5, () => ChangeCapacity(1));
            passwordButton = MakeButton(panel.transform, "EditPassword", 0, 14, () => OpenPassword(null, false));
            cursorButton = modeButton;
            modeLeft = Label(modeButton.transform, "PreviousType", 0, 0, 8, 14, 6); modeLeft.text = "<";
            modeRight = Label(modeButton.transform, "NextType", 0, 0, 8, 14, 6); modeRight.text = ">";
            capacityLeft = Label(capacityButton.transform, "PreviousVisibility", 0, 0, 8, 14, 6); capacityLeft.text = "<";
            capacityRight = Label(capacityButton.transform, "NextVisibility", 0, 0, 8, 14, 6); capacityRight.text = ">";
            passwordRoot = Dialog(panel.transform, "Password", out passwordTitle, out passwordHints);
            var entry = new GameObject("PasswordEntry", typeof(RectTransform), typeof(Image), typeof(Outline));
            entry.transform.SetParent(passwordRoot.transform, false);
            Position(entry.GetComponent<RectTransform>(), 0, 18, 200, 26);
            entry.GetComponent<Image>().color = Ink;
            entry.GetComponent<Outline>().effectColor = Gold;
            entry.GetComponent<Outline>().effectDistance = Vector2.one;
            passwordText = Label(entry.transform, "PasswordText", 0, 0, 194, 22, 8);
            passwordRoot.SetActive(false);
            nameRoot = Dialog(panel.transform, "PlayerName", out nameTitle, out nameHints);
            var nameEntry = new GameObject("NameEntry", typeof(RectTransform), typeof(Image), typeof(Outline));
            nameEntry.transform.SetParent(nameRoot.transform, false);
            Position(nameEntry.GetComponent<RectTransform>(), 0, 18, 216, 26);
            nameEntry.GetComponent<Image>().color = Ink;
            nameEntry.GetComponent<Outline>().effectColor = Gold;
            nameEntry.GetComponent<Outline>().effectDistance = Vector2.one;
            nameText = Label(nameEntry.transform, "Name", 0, 0, 212, 24, 8);
            namePadKeys = Label(nameRoot.transform, "PadKeys", 0, -8, 220, 32, 6);
            namePadKeys.richText = true;
            namePadKeys.gameObject.SetActive(false);
            CloseTouchKeyboard();
            nameRoot.SetActive(false);
            CreateBrowser(panel.transform);
            CreateCreationForm(panel.transform);
            CreateHintBar(panel.transform);
            passwordRoot.transform.SetAsLastSibling();
            nameRoot.transform.SetAsLastSibling();
            EnsureRoomEventSystem();
        }

        // Modal used by the name and password editors: title, entry box (added by the caller) and hints.
        GameObject Dialog(Transform parent, string name, out TextMeshProUGUI title, out TextMeshProUGUI hints)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(Image));
            root.transform.SetParent(parent, false);
            Position(root.GetComponent<RectTransform>(), 0, 0, 256, 224);
            root.GetComponent<Image>().color = new Color32(8, 6, 20, 200);
            var box = PixelPanel(root.transform, "Box", 0, 0, 232, 120);
            box.color = CardFill;
            box.GetComponent<Outline>().effectColor = Gold;
            title = Label(root.transform, "Title", 0, 44, 220, 20, 6);
            title.color = Gold;
            title.textWrappingMode = TextWrappingModes.Normal;
            hints = Label(root.transform, "Hints", 0, -30, 220, 44, 6);
            hints.color = Muted;
            hints.alignment = TextAlignmentOptions.Center;
            return root;
        }

        void LayoutLeaveButton(bool idle, bool connected, bool inviteVisible)
        {
            var rect = leaveButton.GetComponent<RectTransform>();
            if (idle && !creationOpen) Position(rect, -78, -69, 60, 14);       // Browser footer: BACK | NAME | DISCORD
            else if (idle) Position(rect, 0, -68, 212, 14);                    // New room: below CREATE
            else if (connected) Position(rect, inviteVisible ? -54 : 0, -70, inviteVisible ? 104 : 212, 14);
            else Position(rect, 0, -40, 212, 16);                              // Connecting: cancel
            Position(leaveButton.GetComponentInChildren<TextMeshProUGUI>(true).rectTransform, 0, 0, rect.sizeDelta.x - 4, 12);
        }

        void LateUpdate()
        {
            if (panelRect == null || safeRect == null) return;
            int displayMode = global::SaveSystem.GetVideoSettings().displayMode;
            panelRect.localScale = PixelPerfectViewport.ResolveUiScale(safeRect.rect.size, displayMode);
            var warningSafe = timeoutLabel.transform.parent.GetComponent<RectTransform>();
            Vector3 warningScale = PixelPerfectViewport.ResolveUiScale(warningSafe.rect.size, displayMode);
            timeoutLabel.rectTransform.localScale = warningScale;
            timeoutLabel.rectTransform.anchorMin = timeoutLabel.rectTransform.anchorMax = new Vector2(0.5f, 0);
            timeoutLabel.rectTransform.sizeDelta = new Vector2(246, 20);
            timeoutLabel.rectTransform.anchoredPosition = new Vector2(0, 22 * warningScale.y);
            // Keep keyboard/controller selection inside the scrolling room list.
            var selected = cursorButton != null ? cursorButton.gameObject : null;
            if (selected == null || roomContent == null || selected.transform.parent != roomContent) return;
            var rect = selected.GetComponent<RectTransform>();
            float rowHeight = rect.rect.height;
            float top = -rect.anchoredPosition.y - rowHeight / 2;
            float offset = roomContent.anchoredPosition.y;
            float height = roomScroll.viewport.rect.height;
            if (top < offset) offset = top;
            else if (top + rowHeight > offset + height) offset = top + rowHeight - height;
            roomContent.anchoredPosition = new Vector2(0, Mathf.Clamp(offset, 0, Mathf.Max(0, roomContent.rect.height - height)));
        }

        void CreateBrowser(Transform parent)
        {
            browserRoot = new GameObject("RoomBrowser", typeof(RectTransform));
            browserRoot.transform.SetParent(parent, false);
            Position(browserRoot.GetComponent<RectTransform>(), 0, 0, 256, 224);
            // Profile bar: who I am (left) and how full the directory is (right).
            browserName = LabelLeft(browserRoot.transform, "PlayerName", -108, 71, 150, 10, 6);
            browserName.richText = true;
            browserCount = LabelRight(browserRoot.transform, "RoomCount", 108, 71, 62, 10, 6);
            browserCount.color = Muted;
            // Status banner: only shown when something needs the player's attention.
            browserBanner = Fill(browserRoot.transform, "StatusBanner", 0, 59, 216, 11, new Color32(74, 24, 40, 255));
            browserStatus = Label(browserBanner.transform, "BrowserStatus", 0, 0, 212, 11, 6);
            browserStatus.overflowMode = TextOverflowModes.Ellipsis;
            var viewport = new GameObject("RoomList", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            viewport.transform.SetParent(browserRoot.transform, false);
            Position(viewport.GetComponent<RectTransform>(), 0, 5, 216, 92);
            viewport.GetComponent<Image>().color = new Color32(12, 9, 29, 255);
            var listEdge = viewport.AddComponent<Outline>();
            listEdge.effectColor = EdgeDim;
            listEdge.effectDistance = new Vector2(1, -1);
            emptyRoomList = Label(viewport.transform, "EmptyRooms", 0, 0, 204, 40, 6);
            emptyRoomList.textWrappingMode = TextWrappingModes.Normal;
            roomScroll = viewport.GetComponent<ScrollRect>();
            roomScroll.viewport = viewport.GetComponent<RectTransform>();
            roomScroll.horizontal = false;
            roomScroll.movementType = ScrollRect.MovementType.Clamped;
            roomScroll.scrollSensitivity = 20;
            roomScroll.inertia = false;
            var content = new GameObject("Rooms", typeof(RectTransform));
            content.transform.SetParent(viewport.transform, false);
            roomContent = content.GetComponent<RectTransform>();
            roomContent.anchorMin = roomContent.anchorMax = new Vector2(0.5f, 1);
            roomContent.pivot = new Vector2(0.5f, 1);
            roomContent.sizeDelta = new Vector2(216, 92);
            roomScroll.content = roomContent;
            emptyRoomList.rectTransform.SetParent(roomContent, false);
            emptyRoomList.rectTransform.anchorMin = emptyRoomList.rectTransform.anchorMax = new Vector2(.5f, 1);
            nameButton = MakeButton(browserRoot.transform, "EditName", 0, -69, OpenName);
            Position(nameButton.GetComponent<RectTransform>(), 0, -69, 88, 14);
            Position(nameButton.GetComponentInChildren<TextMeshProUGUI>(true).rectTransform, 0, 0, 84, 12);
            discordButton = MakeButton(browserRoot.transform, "Discord", 78, -69, GameUpdateController.OpenDiscord);
            Position(discordButton.GetComponent<RectTransform>(), 78, -69, 60, 14);
            Position(discordButton.GetComponentInChildren<TextMeshProUGUI>(true).rectTransform, 0, 0, 56, 12);
            discordButton.GetComponentInChildren<TextMeshProUGUI>(true).text = "DISCORD";
            updateButton = MakeButton(browserRoot.transform, "UpdateGame", 0, 28, RunUpdater);
            Position(updateButton.GetComponent<RectTransform>(), 0, 28, 212, 16);
            SetStyle(updateButton, ButtonStyle.Primary);
            updateButton.gameObject.SetActive(false);
        }

        bool inviteUnavailable;

        void JoinListedRoom(int index)
        {
            if (browser == null || !browser.CanUseOnline || index < 0 || index >= visibleRooms.Count) return;
            var room = visibleRooms[index];
            if (room == null || !room.Enterable || NetworkClient.active || NetworkServer.active || !browser.Rooms.Contains(room)) return;
            if (!HasPlayerName()) return;
            RememberJoinedRoom(room.name, room.requiresPassword);
            if (room.requiresPassword) OpenPassword(room, false);
            else browser.JoinRoom(room, spectator: !room.Joinable);
        }

        void UpdateBrowser(bool visible)
        {
            browserRoot.SetActive(visible);
            if (!visible || browser == null) return;
            var text = GameTextDatabase.Online;
            string savedName = OnlineVersionAuthenticator.PlayerName;
            bool hasName = !string.IsNullOrEmpty(savedName);
            browserName.text = "<color=#" + Hex(Muted) + ">" + text.PlayerLabel + ":</color> " +
                (hasName ? "<noparse>" + savedName + "</noparse>" : "<color=#" + Hex(Bad) + ">" + text.Empty + "</color>");
            browserName.color = Paper;
            browserCount.text = string.Format(text.RoomsCount, browser.Rooms.Count, browser.RoomCapacity);
            browserCount.color = browser.AtCapacity ? Warn : Muted;
            bool searching = !browser.ListingLoaded && !browser.DirectoryFailed;
            int waitingHeight = UpdateWaitingList();
            emptyRoomList.rectTransform.anchoredPosition = new Vector2(0, -Mathf.Max(46, waitingHeight + 24));
            emptyRoomList.gameObject.SetActive(browser.Rooms.Count == 0 && !browser.VersionBlocked);
            emptyRoomList.text = searching
                ? "<color=#" + Hex(Muted) + ">" + text.SearchingRooms + new string('.', (int)(Time.unscaledTime * 3f) % 4) + "</color>"
                : "<color=#" + Hex(Paper) + ">" + text.EmptyRoomsTitle + "</color>\n\n<color=#" + Hex(Gold) + ">" + text.EmptyRoomsHint + "</color>";
            string status;
            bool problem = true;
            if (browser.VersionBlocked) status = text.VersionMismatch;
            else if (!browser.DirectoryConfigured) status = text.PublicNotConfigured;
            else if (OnlineVersionAuthenticator.NameRejected) status = text.NameInUse.Replace('\n', ' ');
            else if (nameRequired) status = text.ChangeNameRequired;
            else if (OnlineVersionAuthenticator.PasswordRejected) status = text.WrongPassword;
            else if (browser.BuildRejected || OnlineVersionAuthenticator.VersionRejected) status = text.VersionMismatch;
            else if (browser.DirectoryFailed) status = text.PublicUnavailable;
            else if (inviteUnavailable) status = text.InviteUnavailable;
            else if (browser.Creating) { status = ConnectingText(text); problem = false; }
            else if (browser.AtCapacity) status = text.RoomLimitReached;
            else status = "";
            UpdateBrowserBanner(status, problem);
            if (browser.VersionBlocked)
            {
                foreach (var button in roomButtons) button.gameObject.SetActive(false);
                return;
            }
            while (roomButtons.Count < browser.Rooms.Count)
            {
                int index = roomButtons.Count;
                var button = MakeButton(roomContent, "Room" + index, 0, 0, () => JoinListedRoom(index));
                var rect = button.GetComponent<RectTransform>();
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1);
                SetStyle(button, ButtonStyle.Card);
                roomButtons.Add(button);
                visibleRooms.Add(null);
            }
            float rowTop = 4 + waitingHeight;
            for (int i = 0; i < roomButtons.Count; i++)
            {
                int index = i;
                visibleRooms[i] = index < browser.Rooms.Count ? browser.Rooms[index] : null;
                roomButtons[i].gameObject.SetActive(visibleRooms[i] != null);
                if (visibleRooms[i] == null) continue;
                var room = visibleRooms[i];
                float rowHeight = 24;
                var row = roomButtons[i].GetComponent<RectTransform>();
                row.anchoredPosition = new Vector2(0, -rowTop - rowHeight / 2);
                row.sizeDelta = new Vector2(208, rowHeight);
                rowTop += rowHeight + 6;
                roomButtons[i].interactable = room.Enterable;
                UpdateRoomTableRow(roomButtons[i], room, text);
                if (OnlineRoomBrowser.PendingInvite == room.id && browser.CanUseOnline && !nameRoot.activeSelf && !passwordOpen)
                {
                    if (!HasPlayerName()) { OpenName(); return; }
                    OnlineRoomBrowser.PendingInvite = null;
                    inviteUnavailable = !room.Joinable && !room.Watchable;
                    if (inviteUnavailable) break;
                    JoinListedRoom(i);
                }
            }
            roomContent.sizeDelta = new Vector2(216, Mathf.Max(92, browser.Rooms.Count == 0 ? waitingHeight + 48 : rowTop - 2));
            if (OnlineRoomBrowser.PendingInvite != null && browser.ListingLoaded && !browser.DirectoryFailed &&
                !browser.Rooms.Exists(room => room.id == OnlineRoomBrowser.PendingInvite))
            {
                OnlineRoomBrowser.PendingInvite = null;
                inviteUnavailable = true;
            }
            if (inviteUnavailable) UpdateBrowserBanner(text.InviteUnavailable, true);
        }

        void UpdateBrowserBanner(string status, bool problem)
        {
            browserBanner.gameObject.SetActive(!string.IsNullOrEmpty(status));
            browserStatus.text = status;
            browserStatus.color = problem ? Bad : Gold;
            browserBanner.color = problem ? new Color32(74, 24, 40, 255) : CardFill;
        }

        void UpdateNavigation()
        {
            navigationButtons.Clear();
            AddNavigationButton(roomNameButton);
            AddNavigationButton(modeButton);
            AddNavigationButton(passwordButton);
            AddNavigationButton(capacityButton);
            AddNavigationButton(spectatorSetting);
            foreach (var slot in slotButtons) AddNavigationButton(slot);
            foreach (var button in roomButtons) AddNavigationButton(button);
            AddNavigationButton(browseCreateButton);
            AddNavigationButton(hostButton);
            AddNavigationButton(configureButton);
            AddNavigationButton(leaveButton);
            AddNavigationButton(inviteButton);
            AddNavigationButton(nameButton);
            AddNavigationButton(discordButton);
            AddNavigationButton(updateButton);
            if (navigationButtons.Count == 0) return;
            bool canStart = navigationButtons.Contains(configureButton);
            if (canStart && (!startWasAvailable || chooseRoomCursor))
            {
                cursorButton = configureButton;
                chooseRoomCursor = false;
            }
            startWasAvailable = canStart;
            if (chooseRoomCursor)
            {
                cursorButton = navigationButtons.Find(button => button != leaveButton);
                if (cursorButton == null)
                {
                    var controls = PlayerInputManager.Instance;
                    if (controls == null) return;
                    if (controls.GetDown(1, PlayerAction.ActionB)) { LeaveLobby(); return; }
                    if (!controls.GetDown(1, PlayerAction.MoveUp) && !controls.GetDown(1, PlayerAction.MoveDown) &&
                        !controls.GetDown(1, PlayerAction.MoveLeft) && !controls.GetDown(1, PlayerAction.MoveRight)) return;
                    cursorButton = leaveButton;
                }
                chooseRoomCursor = false;
            }
            if (!navigationButtons.Contains(cursorButton)) cursorButton = navigationButtons[0];
            var input = PlayerInputManager.Instance;
            if (input != null)
            {
                bool previous = input.Get(1, PlayerAction.MoveUp);
                bool next = input.Get(1, PlayerAction.MoveDown);
                if (!previous && !next) nextNavigation = 0;
                else if (Time.unscaledTime >= nextNavigation)
                {
                    // First step is immediate, holding repeats after a short pause.
                    nextNavigation = Time.unscaledTime + (nextNavigation == 0 ? 0.3f : 0.12f);
                    MoveCursor(Neighbour(cursorButton, 0, previous ? 1 : -1));
                }
                bool left = input.GetDown(1, PlayerAction.MoveLeft);
                if (left || input.GetDown(1, PlayerAction.MoveRight))
                {
                    int direction = left ? -1 : 1;
                    if (cursorButton == modeButton) ChangeMode(direction);
                    else if (cursorButton == capacityButton) ChangeCapacity(direction);
                    else if (cursorButton == passwordButton) TogglePrivacy();
                    else if (cursorButton == spectatorSetting) ToggleSpectators();
                    else MoveCursor(Neighbour(cursorButton, direction, 0));
                }
                if (canStart && input.GetDown(1, PlayerAction.Start))
                {
                    cursorButton = configureButton;
                    PlayLobbySound(confirmSfx);
                    configureButton.onClick.Invoke();
                }
                else if (input.GetDown(1, PlayerAction.ActionA) || input.GetDown(1, PlayerAction.Start))
                {
                    if (cursorButton != leaveButton) PlayLobbySound(confirmSfx);
                    cursorButton.onClick.Invoke();
                }
                else if (input.GetDown(1, PlayerAction.ActionB)) LeaveLobby();
            }
            RefreshButtonPresentation();
        }

        void MoveCursor(Button target)
        {
            if (target == null || target == cursorButton) return;
            cursorButton = target;
            PlayLobbySound(moveCursorSfx);
        }

        Vector2 PanelPoint(Button button) => panelRect.InverseTransformPoint(button.transform.position);

        // Spatial navigation: pick the closest control in the pressed direction (grids, footers and
        // lists all behave the same); wrap to the opposite edge when nothing lies that way.
        Button Neighbour(Button from, int dx, int dy)
        {
            if (from == null) return navigationButtons.Count > 0 ? navigationButtons[0] : null;
            Vector2 origin = PanelPoint(from);
            if (dy != 0 && from != configureButton && navigationButtons.Contains(configureButton) &&
                (PanelPoint(configureButton).y - origin.y) * dy > 0)
            {
                bool interveningRow = false;
                foreach (var slot in slotButtons)
                    if (navigationButtons.Contains(slot) && (PanelPoint(slot).y - origin.y) * dy > 3 &&
                        (PanelPoint(configureButton).y - PanelPoint(slot).y) * dy > 0)
                        interveningRow = true;
                if (!interveningRow) return configureButton;
            }
            Button best = null, wrap = null;
            float bestScore = float.MaxValue, wrapScore = float.MaxValue;
            foreach (var button in navigationButtons)
            {
                if (button == from) continue;
                Vector2 delta = PanelPoint(button) - origin;
                if (dy != 0)
                {
                    float along = delta.y * dy;
                    if (along > 3)
                    {
                        float score = along + Mathf.Abs(delta.x) * 0.6f;
                        if (score < bestScore) { bestScore = score; best = button; }
                    }
                    else if (along < -3)
                    {
                        float score = along + Mathf.Abs(delta.x) * 0.6f;
                        if (score < wrapScore) { wrapScore = score; wrap = button; }
                    }
                }
                else if (Mathf.Abs(delta.y) <= 6)
                {
                    float along = delta.x * dx;
                    if (along > 3 && along < bestScore) { bestScore = along; best = button; }
                    else if (along < -3 && along < wrapScore) { wrapScore = along; wrap = button; }
                }
            }
            return best != null ? best : wrap;
        }

        void PlayLobbySound(AudioClip clip) => GameMusicController.Instance?.PlaySfx(clip, 0.5f);

        void LeaveLobby()
        {
            PlayLobbySound(returnSfx);
            if (creationOpen && !NetworkClient.active && !NetworkServer.active)
            { creationOpen = false; cursorButton = browseCreateButton; return; }
            if (NetworkClient.active || NetworkServer.active) BombermanNetworkManager.LeaveRoomToBrowser();
            else BombermanNetworkManager.LeaveRoom();
        }

        void ChangeMode(int delta)
        {
            selectedMode = NextCreationMode(selectedMode, delta, StageUnlockProgress.IsBossRushUnlocked());
            selectedMaxPlayers = Mathf.Min(selectedMaxPlayers, OnlineRoomRules.Capacity(selectedMode));
            PlayLobbySound(moveCursorSfx);
        }

        static OnlineRoomMode NextCreationMode(OnlineRoomMode current, int delta, bool bossRushUnlocked)
        {
            int direction = delta < 0 ? -1 : 1, count = OnlineRoomRules.Order.Length;
            do { current = OnlineRoomRules.Order[(System.Array.IndexOf(OnlineRoomRules.Order, current) + direction + count) % count]; }
            while (current == OnlineRoomMode.BossRush && !bossRushUnlocked);
            return current;
        }

        void TogglePrivacy()
        {
            privateRoom = !privateRoom;
            PlayLobbySound(moveCursorSfx);
            if (privateRoom && string.IsNullOrEmpty(creationPassword)) OpenPassword(null, false);
        }

        void CreateSelectedRoom()
        {
            if (browser == null || !browser.CanUseOnline) return;
            if (selectedMode == OnlineRoomMode.BossRush && !StageUnlockProgress.IsBossRushUnlocked())
            { selectedMode = OnlineRoomMode.BattleMode; return; }
            if (!ValidRoomName(CurrentRoomName)) { OpenRoomName(); return; }
            if (!HasPlayerName()) { OpenName(); return; }
            if (privateRoom && string.IsNullOrEmpty(creationPassword)) { OpenPassword(null, true); return; }
            RememberJoinedRoom(CurrentRoomName, privateRoom);
            browser.CreateRoom(selectedMode, privateRoom ? creationPassword : "", CurrentRoomName, selectedMaxPlayers, allowSpectators);
        }

        bool HasPlayerName()
        {
            nameRequired = !OnlineVersionAuthenticator.ValidPlayerName(OnlineVersionAuthenticator.PlayerName);
            if (nameRequired) cursorButton = nameButton;
            return !nameRequired;
        }

        void RunUpdater() => GameUpdateController.Run();

        void OpenName()
        {
            editingRoomName = false;
            BeginNameEdit(OnlineVersionAuthenticator.PlayerName);
        }

        void BeginNameEdit(string value)
        {
            invalidName = false;
            editedName = value;
            nameCursor = Mathf.Min(editedName.Length, NameLength - 1);
            OpenTouchKeyboard(value, false);
            nameRoot.SetActive(true); nameRoot.transform.SetAsLastSibling();
            bool pad = UseNamePad;
            namePadKeys.gameObject.SetActive(pad);
            // The letter grid takes the hint area; the button help moves under it.
            Position(nameHints.rectTransform, 0, pad ? -44 : -30, 220, pad ? 22 : 44);
            nameHints.enableAutoSizing = pad;
            nameHints.fontSizeMin = 5;
            nameHints.fontSizeMax = 6;
            if (pad) BeginNamePad();
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null)
            {
                UnityEngine.InputSystem.Keyboard.current.onTextInput -= TypeName;
                UnityEngine.InputSystem.Keyboard.current.onTextInput += TypeName;
            }
#endif
        }

        void TypeName(char c)
        {
            if (nameRoot == null || !nameRoot.activeSelf) return;
            nameTextFrame = Time.frameCount; invalidName = false;
            if (c == '\b' && editedName.Length > 0) editedName = editedName[..^1];
            else if (editedName.Length < NameLength && (editingRoomName ? char.IsLetterOrDigit(c) || c is ' ' or '_' or '-' or '\'' : OnlineVersionAuthenticator.IsPlayerNameCharacter(c))) editedName += c;
            nameCursor = Mathf.Min(editedName.Length, NameLength - 1);
        }

        void CloseName()
        {
            CloseTouchKeyboard();
            nameRoot.SetActive(false);
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null)
                UnityEngine.InputSystem.Keyboard.current.onTextInput -= TypeName;
#endif
        }

        void UpdateName()
        {
            var input = PlayerInputManager.Instance;
            if (input == null) return;
            PollTouchKeyboard(false);
            bool pad = UseNamePad;
            int padResult = pad ? UpdateNamePad() : 0;
            // The grid moves its own cursor; the directions do not cycle characters there.
            bool buttons = !pad && nameTextFrame != Time.frameCount;
            if (buttons && TextInputDown(PlayerAction.MoveLeft)) nameCursor = (nameCursor + NameLength - 1) % NameLength;
            if (buttons && TextInputDown(PlayerAction.MoveRight)) nameCursor = (nameCursor + 1) % NameLength;
            int delta = !buttons ? 0 : TextInputDown(PlayerAction.MoveUp) ? 1 : TextInputDown(PlayerAction.MoveDown) ? -1 : 0;
            if (delta != 0)
            {
                var characters = editedName.PadRight(NameLength).ToCharArray();
                int current = Mathf.Max(0, NameCharacters.IndexOf(char.ToUpperInvariant(characters[nameCursor])));
                characters[nameCursor] = NameCharacters[(current + delta + NameCharacters.Length) % NameCharacters.Length];
                editedName = new string(characters).TrimEnd(); invalidName = false;
                PlayLobbySound(moveCursorSfx);
            }
            nameTitle.text = !editingRoomName && OnlineVersionAuthenticator.NameRejected ? GameTextDatabase.Online.NameInUse : invalidName ? GameTextDatabase.Online.NameUnavailable : editingRoomName ? GameTextDatabase.Online.RoomName : GameTextDatabase.Online.EnterName;
            nameTitle.fontSize = 6; nameTitle.textWrappingMode = TextWrappingModes.Normal;
            var display = new StringBuilder();
            string padded = editedName.PadRight(NameLength);
            for (int i = 0; i < NameLength; i++)
                display.Append(i == nameCursor ? "<color=#C080FF><u>" + (padded[i] == ' ' ? '_' : padded[i]) + "</u></color>" : padded[i].ToString());
            nameText.fontSize = editingRoomName ? 6 : 8;
            nameText.text = display.ToString();
            nameHints.text = pad ? NamePadHelp() : "<line-height=10px>" + GameTextDatabase.Online.NameHint + "</line-height>";
            bool cancel = pad ? padResult < 0 || touchCancel || keyboardCancel : TextCancel;
            bool confirm = pad ? padResult > 0 || touchConfirm || keyboardConfirm : TextConfirm;
            if (cancel) { CloseName(); PlayLobbySound(returnSfx); return; }
            if (!confirm) return;
            if (!(editingRoomName ? ValidRoomName(editedName) : OnlineVersionAuthenticator.ValidPlayerName(editedName))) { invalidName = true; return; }
            if (editingRoomName) { createdRoomName = editedName.Trim(); customRoomName = true; }
            else OnlineVersionAuthenticator.PlayerName = editedName;
            CloseName(); PlayLobbySound(confirmSfx);
            if (!editingRoomName) { nameRequired = false; OnlineVersionAuthenticator.ClearNameRejection(); }
        }

        void OpenPassword(OnlineListedRoom room, bool create)
        {
            passwordRoom = room; createAfterPassword = create; passwordDigit = 0;
            System.Array.Clear(passwordDigits, 0, passwordDigits.Length);
            passwordOpen = true;
            OpenTouchKeyboard("", true);
            passwordRoot.SetActive(true); passwordRoot.transform.SetAsLastSibling();
        }

        void UpdatePassword()
        {
            var input = PlayerInputManager.Instance;
            if (input == null) return;
            PollTouchKeyboard(true);
            if (TextInputDown(PlayerAction.MoveLeft)) { passwordDigit = (passwordDigit + 5) % 6; PlayLobbySound(moveCursorSfx); }
            if (TextInputDown(PlayerAction.MoveRight)) { passwordDigit = (passwordDigit + 1) % 6; PlayLobbySound(moveCursorSfx); }
            if (TextInputDown(PlayerAction.MoveUp)) { passwordDigits[passwordDigit] = (passwordDigits[passwordDigit] + 1) % 10; PlayLobbySound(moveCursorSfx); }
            if (TextInputDown(PlayerAction.MoveDown)) { passwordDigits[passwordDigit] = (passwordDigits[passwordDigit] + 9) % 10; PlayLobbySound(moveCursorSfx); }
            var digits = new StringBuilder();
            for (int i = 0; i < 6; i++)
                digits.Append(i == passwordDigit ? "<color=#C080FF>[" + passwordDigits[i] + "]</color>" : " * ");
            passwordTitle.text = GameTextDatabase.Online.Password;
            passwordText.text = digits.ToString();
            passwordHints.text = "<line-height=10px>" + GameTextDatabase.Online.PasswordHint + "</line-height>";
            if (TextCancel)
            {
                CloseTouchKeyboard();
                PlayLobbySound(returnSfx);
                if (passwordRoom == null && string.IsNullOrEmpty(creationPassword)) privateRoom = false;
                passwordOpen = false; passwordRoot.SetActive(false); return;
            }
            if (!TextConfirm || ((touchKeyboard != null || typedPassword.Length > 0) && typedPassword.Length != 6)) return;
            CloseTouchKeyboard();
            PlayLobbySound(confirmSfx);
            string password = string.Concat(passwordDigits);
            passwordOpen = false; passwordRoot.SetActive(false);
            if (passwordRoom != null) browser.JoinRoom(passwordRoom, password, !passwordRoom.Joinable);
            else { creationPassword = password; privateRoom = true; if (createAfterPassword) CreateSelectedRoom(); }
            System.Array.Clear(passwordDigits, 0, passwordDigits.Length);
        }

        void AddNavigationButton(Button button)
        {
            if (button != null && button.gameObject.activeInHierarchy && button.interactable)
                navigationButtons.Add(button);
        }

        void EnsureRoomEventSystem()
        {
            if (roomSceneTransition || SceneManager.GetActiveScene().name != NetworkLobby.SceneName) return;
            if (EventSystem.current != null) return;
            var existing = FindAnyObjectByType<EventSystem>();
            if (existing != null && existing.isActiveAndEnabled) return;
            roomEventSystem = new GameObject("OnlineRoomEventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
            var module = roomEventSystem.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
            module.AssignDefaultActions();
            // Buttons use the project's configured actions; this module owns pointer/touch only.
            module.move = null; module.submit = null; module.cancel = null;
            // Keep input owned by the lobby scene rather than its persistent NetworkManager.
            SceneManager.MoveGameObjectToScene(roomEventSystem, SceneManager.GetActiveScene());

            EventSystem.current.SetSelectedGameObject(hostButton.gameObject);
        }

        public void ReleaseRoomEventSystem()
        {
            roomSceneTransition = true;
            if (canvasRoot != null) canvasRoot.SetActive(false);
            if (roomEventSystem == null) return;
            roomEventSystem.SetActive(false);
            Destroy(roomEventSystem);
            roomEventSystem = null;
        }

        static void Position(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }

        TextMeshProUGUI Label(Transform parent, string name, float x, float y, float width, float height, int size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            Position(go.GetComponent<RectTransform>(), x, y, width, height);
            var text = go.GetComponent<TextMeshProUGUI>();
            text.font = lobbyFont != null ? lobbyFont : TMP_Settings.defaultFontAsset;
            text.color = new Color32(248, 240, 208, 255);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.fontSize = Mathf.Max(6, size);
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            LocalizedTmpFontFallback.Apply(text, true);
            return text;
        }

        Button MakeButton(Transform parent, string name, float x, float y, UnityEngine.Events.UnityAction action)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            Position(go.GetComponent<RectTransform>(), x, y, 196, 16);
            go.GetComponent<Image>().color = Ink;
            var border = go.AddComponent<Outline>();
            border.effectColor = Edge;
            border.effectDistance = new Vector2(1, -1);
            var label = Label(go.transform, "Label", 0, 0, 188, 14, 6);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(2, 1);
            label.rectTransform.offsetMax = new Vector2(-2, -1);
            label.overflowMode = TextOverflowModes.Ellipsis;
            var button = go.GetComponent<Button>();
            var colors = button.colors;
            button.transition = Selectable.Transition.None;
            colors.highlightedColor = new Color32(93, 65, 149, 255);
            colors.selectedColor = new Color32(93, 65, 149, 255);
            colors.pressedColor = new Color32(255, 216, 86, 255);
            colors.disabledColor = new Color(0.45f, 0.45f, 0.45f, 1);
            colors.fadeDuration = 0;
            button.colors = colors;
            styledButtons.Add(button);
            AddPointerFocus(button);
            button.onClick.AddListener(action);
            return button;
        }
    }
}
