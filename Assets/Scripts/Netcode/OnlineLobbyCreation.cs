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
        TextMeshProUGUI creationTitle, passwordLeft, passwordRight;

        static string ConnectingText(OnlineRoomText text) => text.Connecting.TrimEnd('.') + new string('.', (int)(Time.unscaledTime * 3f) % 4);
        readonly TextMeshProUGUI[] creationCaptions = new TextMeshProUGUI[4];
        readonly TextMeshProUGUI[] tableHeaders = new TextMeshProUGUI[5];
        static readonly float[] ColumnX = { -83, -33, 17, 56, 89 };
        static readonly float[] ColumnWidth = { 42, 54, 42, 32, 30 };

        void CreateCreationForm(Transform parent)
        {
            creationForm = new GameObject("NewRoom", typeof(RectTransform));
            creationForm.transform.SetParent(parent, false);
            Position(creationForm.GetComponent<RectTransform>(), 0, 0, 256, 224);
            creationTitle = Label(creationForm.transform, "Title", 0, 74, 212, 12, 6);
            creationTitle.color = Gold;
            passwordLeft = Label(passwordButton.transform, "PreviousPassword", -108, 0, 10, 16, 8); passwordLeft.text = "<";
            passwordRight = Label(passwordButton.transform, "NextPassword", 108, 0, 10, 16, 8); passwordRight.text = ">";
            roomNameButton = MakeButton(creationForm.transform, "RoomName", 0, 46, OpenRoomName);
            Button[] fields = { roomNameButton, modeButton, passwordButton, capacityButton };
            for (int i = 0; i < fields.Length; i++)
            {
                fields[i].transform.SetParent(creationForm.transform, false);
                Position(fields[i].GetComponent<RectTransform>(), 0, 46 - i * 22, 196, 16);
                creationCaptions[i] = Label(creationForm.transform, "FieldCaption" + i, 0, 57 - i * 22, 212, 8, 4);
                creationCaptions[i].color = Gold;
            }
            spectatorSetting = MakeButton(creationForm.transform, "Spectators", 0, -42, () => allowSpectators = !allowSpectators);
            browseCreateButton = MakeButton(browserRoot.transform, "NewRoom", 0, -61, () =>
            {
                if (!HasPlayerName()) { OpenName(); return; }
                creationOpen = true;
                cursorButton = roomNameButton;
                PlayLobbySound(confirmSfx);
            });
        }

        void UpdateCreationForm(bool idle)
        {
            if (creationOpen && selectedMode == OnlineRoomMode.BossRush && !StageUnlockProgress.IsBossRushUnlocked())
                selectedMode = OnlineRoomMode.BattleMode;
            creationForm.SetActive(idle && creationOpen);
            var text = GameTextDatabase.Online;
            spectatorSetting.GetComponentInChildren<TextMeshProUGUI>(true).text = text.Spectators + "  " + (allowSpectators ? text.Yes : text.No);
            Position(browseCreateButton.GetComponent<RectTransform>(), 0, -61, 196, 16);
            creationTitle.text = browser != null && browser.Creating ? ConnectingText(text) : text.NewRoom;
            browseCreateButton.gameObject.SetActive(idle);
            foreach (var heading in tableHeaders) heading.gameObject.SetActive(idle);
            browseCreateButton.GetComponentInChildren<TextMeshProUGUI>(true).text = text.Host;
            browseCreateButton.interactable = browser != null && browser.CanUseOnline && !browser.Creating && !browser.AtCapacity;
            roomNameButton.GetComponentInChildren<TextMeshProUGUI>(true).text = CurrentRoomName;
            creationCaptions[0].text = text.RoomName;
            creationCaptions[1].text = text.RoomType;
            creationCaptions[2].text = text.RoomPassword;
            creationCaptions[3].text = text.MaxPlayers;
            roomNameButton.interactable = passwordButton.interactable = browser != null && !browser.Creating;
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

        void CreateRoomTableHeader(Transform parent)
        {
            for (int i = 0; i < tableHeaders.Length; i++)
            {
                tableHeaders[i] = Label(parent, "Column" + i, ColumnX[i], 46, ColumnWidth[i], 10, 6);
                tableHeaders[i].color = Gold;
            }
        }

        void RefreshRoomTableHeader(OnlineRoomText text)
        {
            string[] headings = { text.Creator, text.NameColumn, text.TypeColumn, text.PlayersColumn, text.PasswordColumn };
            for (int i = 0; i < tableHeaders.Length; i++) tableHeaders[i].text = headings[i];
        }

        void UpdateRoomTableRow(Button button, OnlineListedRoom room, OnlineRoomText text)
        {
            var cells = button.GetComponentsInChildren<TextMeshProUGUI>(true);
            if (cells.Length == 1)
            {
                for (int i = 1; i < 5; i++) Label(button.transform, "Cell" + i, ColumnX[i], 4, ColumnWidth[i], 18, 4);
                cells = button.GetComponentsInChildren<TextMeshProUGUI>(true);
            }
            string[] values = { string.IsNullOrEmpty(room.creator) ? "-" : room.creator, room.name,
                text.TableModeName(room.Mode), room.players + "/" + room.maxPlayers, room.requiresPassword ? text.Yes : text.No };
            for (int i = 0; i < 5; i++)
            {
                Position(cells[i].rectTransform, ColumnX[i], 4, ColumnWidth[i], 18);
                cells[i].fontSize = 6;
                cells[i].richText = false;
                cells[i].textWrappingMode = TextWrappingModes.NoWrap;
                cells[i].overflowMode = TextOverflowModes.Ellipsis;
                cells[i].text = values[i];
            }
            var state = button.transform.Find("RoomState");
            var stateLabel = state != null ? state.GetComponent<TextMeshProUGUI>() : Label(button.transform, "RoomState", 0, -8, 198, 8, 4);
            stateLabel.text = room.inMatch ? text.MatchInProgress : room.players >= room.maxPlayers ? text.RoomFull : !room.available ? text.Connecting : text.Join;
            stateLabel.text += " · " + text.Spectators + " " + room.spectators + "/" + room.spectatorLimit;
            stateLabel.color = room.Enterable ? Gold : Muted;
        }
    }
}
