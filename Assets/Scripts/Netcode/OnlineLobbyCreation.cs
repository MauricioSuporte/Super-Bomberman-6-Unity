using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Assets.Scripts.Netcode
{
    public partial class OnlineLobbyMenu
    {
        bool creationOpen, editingRoomName;
        string createdRoomName = "";
        bool customRoomName, allowSpectators;
        Button spectatorSetting, inviteButton;
        float copiedUntil;
        const int MaxRoomNameLength = 32;
        string DefaultRoomName => OnlineVersionAuthenticator.PlayerName + "'s Room";
        string CurrentRoomName => customRoomName ? createdRoomName : DefaultRoomName;
        int selectedMaxPlayers = 6;
        GameObject creationForm;
        Button roomNameButton, browseCreateButton;
        TextMeshProUGUI creationTitle, creationDescription, passwordLeft, passwordRight, spectatorLeft, spectatorRight;

        static string ConnectingText(OnlineRoomText text) => text.Connecting.TrimEnd('.') + new string('.', (int)(Time.unscaledTime * 3f) % 4);
        readonly TextMeshProUGUI[] creationCaptions = new TextMeshProUGUI[5];

        sealed class RoomCard
        {
            public TextMeshProUGUI chip, name, players, creator, state, lockChip;
            public RectTransform header;
        }
        readonly Dictionary<Button, RoomCard> roomCards = new();

        // Form rows: caption on the left, value centred on the right with < > while focused.
        const float CaptionLeft = -102, CaptionWidth = 86, ValueX = 44, ValueWidth = 100, ArrowLeftX = -12, ArrowRightX = 100;

        void CreateCreationForm(Transform parent)
        {
            creationForm = new GameObject("NewRoom", typeof(RectTransform));
            creationForm.transform.SetParent(parent, false);
            Position(creationForm.GetComponent<RectTransform>(), 0, 0, 256, 224);
            creationTitle = Label(creationForm.transform, "Title", 0, 70, 212, 12, 8);
            creationTitle.color = Gold;
            roomNameButton = MakeButton(creationForm.transform, "RoomName", 0, 52, OpenRoomName);
            spectatorSetting = MakeButton(creationForm.transform, "Spectators", 0, -24, ToggleSpectators);
            Button[] fields = { roomNameButton, modeButton, passwordButton, capacityButton, spectatorSetting };
            for (int i = 0; i < fields.Length; i++)
            {
                var field = fields[i];
                field.transform.SetParent(creationForm.transform, false);
                Position(field.GetComponent<RectTransform>(), 0, 53 - i * 18, 212, 16);
                SetStyle(field, ButtonStyle.Field);
                var value = field.GetComponentInChildren<TextMeshProUGUI>(true);
                Position(value.rectTransform, ValueX, 0, ValueWidth, 14);
                value.overflowMode = TextOverflowModes.Ellipsis;
                creationCaptions[i] = LabelLeft(field.transform, "Caption", CaptionLeft, 0, CaptionWidth, 14, 6);
            }
            roomNameButton.GetComponentInChildren<TextMeshProUGUI>(true).richText = false;
            PlaceArrows(modeLeft, modeRight);
            PlaceArrows(capacityLeft, capacityRight);
            passwordLeft = Label(passwordButton.transform, "PreviousPassword", 0, 0, 8, 14, 6); passwordLeft.text = "<";
            passwordRight = Label(passwordButton.transform, "NextPassword", 0, 0, 8, 14, 6); passwordRight.text = ">";
            PlaceArrows(passwordLeft, passwordRight);
            spectatorLeft = Label(spectatorSetting.transform, "PreviousSpectators", 0, 0, 8, 14, 6); spectatorLeft.text = "<";
            spectatorRight = Label(spectatorSetting.transform, "NextSpectators", 0, 0, 8, 14, 6); spectatorRight.text = ">";
            PlaceArrows(spectatorLeft, spectatorRight);
            creationDescription = Label(creationForm.transform, "Description", 0, -34, 212, 10, 6);
            creationDescription.color = Muted;
            creationDescription.overflowMode = TextOverflowModes.Ellipsis;
            browseCreateButton = MakeButton(browserRoot.transform, "NewRoom", 0, -52, () =>
            {
                if (!HasPlayerName()) { OpenName(); return; }
                creationOpen = true;
                cursorButton = roomNameButton;
                PlayLobbySound(confirmSfx);
            });
            Position(browseCreateButton.GetComponent<RectTransform>(), 0, -52, 212, 16);
            SetStyle(browseCreateButton, ButtonStyle.Primary);
        }

        // Somebody chose a stage of the community and wants to play it with others: the form is ready to go.
        void OpenCommunityRoom(bool inRoom)
        {
            if (CommunityPlay.RoomMode is not { } mode || inRoom || browser == null || !browser.CanUseOnline) return;
            CommunityPlay.RoomMode = null;
            selectedMode = mode;
            selectedMaxPlayers = Mathf.Min(selectedMaxPlayers, OnlineRoomRules.Capacity(mode));
            if (!HasPlayerName()) { OpenName(); return; }
            creationOpen = true;
            cursorButton = hostButton;
        }

        static void PlaceArrows(TextMeshProUGUI left, TextMeshProUGUI right)
        {
            Position(left.rectTransform, ArrowLeftX, 0, 8, 14);
            Position(right.rectTransform, ArrowRightX, 0, 8, 14);
            left.fontSize = right.fontSize = 6;
        }

        void ToggleSpectators()
        {
            allowSpectators = !allowSpectators;
            PlayLobbySound(moveCursorSfx);
        }

        void UpdateCreationForm(bool idle)
        {
            if (creationOpen && selectedMode == OnlineRoomMode.BossRush && !StageUnlockProgress.IsBossRushUnlocked())
                selectedMode = OnlineRoomMode.BattleMode;
            creationForm.SetActive(idle && creationOpen);
            var text = GameTextDatabase.Online;
            bool creating = browser != null && browser.Creating;
            creationTitle.text = creating ? ConnectingText(text) : text.NewRoom;
            browseCreateButton.gameObject.SetActive(idle);
            browseCreateButton.GetComponentInChildren<TextMeshProUGUI>(true).text = text.Host;
            browseCreateButton.interactable = browser != null && browser.CanUseOnline && !browser.Creating && !browser.AtCapacity;
            roomNameButton.GetComponentInChildren<TextMeshProUGUI>(true).text = CurrentRoomName;
            modeButton.GetComponentInChildren<TextMeshProUGUI>(true).text = text.ModeName(selectedMode);
            passwordButton.GetComponentInChildren<TextMeshProUGUI>(true).text = privateRoom ? text.PrivateRoom + " ******" : text.PublicRooms;
            capacityButton.GetComponentInChildren<TextMeshProUGUI>(true).text = selectedMaxPlayers.ToString();
            spectatorSetting.GetComponentInChildren<TextMeshProUGUI>(true).text = allowSpectators ? text.Yes : text.No;
            creationCaptions[0].text = text.RoomName;
            creationCaptions[1].text = text.ModeCaption;
            creationCaptions[2].text = text.AccessCaption;
            creationCaptions[3].text = text.PlayersCaption;
            creationCaptions[4].text = text.Spectators;
            roomNameButton.interactable = passwordButton.interactable = spectatorSetting.interactable = !creating;
            creationDescription.text = cursorButton == roomNameButton ? text.DescName :
                cursorButton == modeButton ? text.DescMode(selectedMode) :
                cursorButton == passwordButton ? (privateRoom ? text.DescPrivate : text.DescPublic) :
                cursorButton == capacityButton ? string.Format(text.DescPlayers, OnlineRoomRules.Capacity(selectedMode)) :
                cursorButton == spectatorSetting ? text.DescSpectators :
                cursorButton == hostButton ? text.DescCreate : "";
            creationDescription.color = cursorButton == modeButton ? (Color)Paper : Muted;
        }

        void OpenRoomName()
        {
            editingRoomName = true;
            BeginNameEdit(CurrentRoomName);
        }

        void ChangeCapacity(int delta)
        {
            int maximum = OnlineRoomRules.Capacity(selectedMode);
            selectedMaxPlayers = 2 + (selectedMaxPlayers - 2 + delta + maximum - 1) % (maximum - 1);
            PlayLobbySound(moveCursorSfx);
        }

        internal OnlineChatOverlay.Visitor[] Waiting = System.Array.Empty<OnlineChatOverlay.Visitor>();
        readonly List<TextMeshProUGUI> waitingNames = new();
        readonly List<Image> waitingDots = new(), waitingCenters = new();
        TextMeshProUGUI waitingTitle;

        int UpdateWaitingList()
        {
            if (waitingTitle == null)
            {
                waitingTitle = Label(roomContent, "Waiting", 0, -9, 208, 10, 6);
                waitingTitle.rectTransform.anchorMin = waitingTitle.rectTransform.anchorMax = new Vector2(.5f, 1);
            }
            waitingTitle.gameObject.SetActive(Waiting.Length > 0 && !browser.VersionBlocked);
            if (!waitingTitle.gameObject.activeSelf) return 0;
            waitingTitle.text = GameTextDatabase.Online.WaitingPlayers;
            while (waitingNames.Count < Waiting.Length)
            {
                waitingNames.Add(null);
                waitingDots.Add(null);
                waitingCenters.Add(null);
            }
            for (int i = 0; i < waitingNames.Count; i++)
            {
                bool present = i < Waiting.Length;
                if (present && waitingNames[i] == null)
                {
                    float x = -98 + (i % 2) * 102, y = -11 - i / 2 * 10;
                    waitingNames[i] = LabelLeft(waitingTitle.rectTransform, "Participant" + i, x + 6, y, 92, 10, 6);
                    waitingNames[i].richText = false;
                    LocalizedTmpFontFallback.Apply(waitingNames[i], true);
                    waitingDots[i] = Fill(waitingTitle.rectTransform, "Activity" + i, x, y, 5, 3, Good);
                    waitingCenters[i] = Fill(waitingDots[i].transform, "Center", 0, 0, 3, 5, Good);
                }
                if (waitingNames[i] == null) continue;
                waitingNames[i].gameObject.SetActive(present);
                waitingDots[i].gameObject.SetActive(present);
                if (!present) continue;
                waitingNames[i].text = Waiting[i].name;
                bool active = Waiting[i].active;
                waitingDots[i].color = waitingCenters[i].color = active ? Good : Bad;
            }
            return 14 + (Waiting.Length + 1) / 2 * 10;
        }

        void UpdateRoomTableRow(Button button, OnlineListedRoom room, OnlineRoomText text)
        {
            if (!roomCards.TryGetValue(button, out var card))
            {
                var root = new GameObject("Header", typeof(RectTransform)).GetComponent<RectTransform>();
                root.SetParent(button.transform, false);
                var placeholder = button.GetComponentInChildren<TextMeshProUGUI>(true);
                placeholder.text = "";
                placeholder.gameObject.SetActive(false);
                card = new RoomCard
                {
                    header = root,
                    chip = Chip(root, "Mode", 5, 9),
                    name = LabelLeft(root, "RoomName", 0, 5, 100, 10, 6),
                    players = LabelRight(root, "Players", 102, 5, 30, 10, 6),
                    creator = LabelLeft(root, "Creator", -102, -5, 100, 10, 6),
                    state = LabelRight(root, "RoomState", 102, -5, 96, 10, 6),
                    lockChip = Chip(root, "Lock", -5, 9)
                };
                card.name.richText = card.creator.richText = false;
                roomCards[button] = card;
            }
            Position(card.header, 0, 0, 208, 24);
            bool enterable = room.Enterable;
            var modeColor = ModeColor(room.Mode);
            if (!enterable) modeColor = new Color32((byte)(modeColor.r / 2), (byte)(modeColor.g / 2), (byte)(modeColor.b / 2), 255);
            float chipWidth = PlaceChip(card.chip, text.TableModeName(room.Mode), modeColor, enterable ? Paper : Muted, -102);
            float nameLeft = -102 + chipWidth + 4, nameWidth = 102 - 32 - nameLeft;
            Position(card.name.rectTransform, nameLeft + nameWidth / 2, 5, nameWidth, 10);
            card.name.text = string.IsNullOrEmpty(room.name) ? "-" : room.name;
            card.name.color = enterable ? Paper : Muted;
            bool full = room.players >= room.maxPlayers;
            card.players.text = room.players + "/" + room.maxPlayers;
            card.players.color = !enterable ? Muted : full ? Bad : Gold;

            string state;
            Color32 stateColor;
            if (room.Joinable) { state = text.Join; stateColor = Good; }
            else if (room.Watchable) { state = string.Format(text.WatchCount, room.spectators, room.spectatorLimit); stateColor = Info; }
            else if (room.inMatch) { state = text.MatchInProgress; stateColor = Warn; }
            else if (full) { state = text.RoomFull; stateColor = Bad; }
            else { state = text.Connecting; stateColor = Muted; }
            card.state.text = state;
            card.state.color = stateColor;
            float stateWidth = Mathf.Min(96, Mathf.Ceil(card.state.GetPreferredValues(state).x));
            float creatorRight = 102 - stateWidth - 4;
            card.lockChip.transform.parent.gameObject.SetActive(room.requiresPassword);
            if (room.requiresPassword)
                creatorRight -= PlaceChip(card.lockChip, text.LockedTag, new Color32(84, 64, 20, 255), Gold, float.NaN, creatorRight) + 4;
            float creatorWidth = Mathf.Max(0, creatorRight + 102);
            Position(card.creator.rectTransform, -102 + creatorWidth / 2, -5, creatorWidth, 10);
            card.creator.text = string.IsNullOrEmpty(room.creator) ? "" : string.Format(text.ByCreator, room.creator);
            card.creator.color = Muted;
        }
    }
}
