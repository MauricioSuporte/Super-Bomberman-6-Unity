using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Assets.Scripts.Netcode
{
    public partial class OnlineLobbyMenu
    {
        // Visual language shared by the three lobby screens (browser, new room, waiting room):
        // one small palette, a single focus treatment (gold) and fixed regions on the 256x224 frame.
        enum ButtonStyle { Secondary, Primary, Field, Card }

        readonly List<Button> styledButtons = new();
        readonly Dictionary<Button, ButtonStyle> buttonStyles = new();
        readonly Image[] slotPanels = new Image[8];
        readonly Image[] slotTags = new Image[8];
        readonly TextMeshProUGUI[] slotNames = new TextMeshProUGUI[8];
        readonly TextMeshProUGUI[] slotBadges = new TextMeshProUGUI[8];
        readonly bool[] occupiedSlots = new bool[8];
        readonly float[] arrivalUntil = new float[8];
        readonly Button[] slotButtons = new Button[8];
        GameObject rosterRoot;
        TextMeshProUGUI arrivalNotice, roomTitle, roomInfo, roomTimer, roomModeChip;
        Image hintStrip;
        TextMeshProUGUI hintLabel;
        bool rosterInitialized;
        float noticeUntil;
        string arrivalName;
        bool ownArrival;
        int presentedLocalId;
        string joinedRoomName = "";
        bool joinedRoomPrivate;

        static readonly Color32 Ink = new(19, 15, 43, 255);
        static readonly Color32 CardFill = new(33, 26, 70, 255);
        static readonly Color32 FocusFill = new(64, 51, 103, 255);
        static readonly Color32 Edge = new(105, 87, 151, 255);
        static readonly Color32 EdgeDim = new(58, 48, 92, 255);
        static readonly Color32 Gold = new(255, 216, 106, 255);
        static readonly Color32 Paper = new(248, 240, 208, 255);
        static readonly Color32 Muted = new(157, 150, 177, 255);
        static readonly Color32 Good = new(126, 224, 129, 255);
        static readonly Color32 Warn = new(255, 170, 72, 255);
        static readonly Color32 Bad = new(255, 128, 128, 255);
        static readonly Color32 Info = new(120, 200, 255, 255);
        static readonly Color32[] PlayerColors =
        {
            new(236, 236, 236, 255), new(70, 70, 96, 255), new(226, 70, 70, 255),
            new(72, 122, 236, 255), new(72, 196, 96, 255), new(236, 206, 64, 255)
        };

        static Color32 ModeColor(OnlineRoomMode mode) => mode switch
        {
            OnlineRoomMode.NormalGame => new Color32(46, 142, 78, 255),
            OnlineRoomMode.BossRush => new Color32(136, 76, 200, 255),
            OnlineRoomMode.Roguelike => new Color32(222, 112, 26, 255),
            OnlineRoomMode.Endless => new Color32(24, 142, 158, 255),
            _ => new Color32(196, 60, 60, 255)
        };

        static string Hex(Color32 color) => ColorUtility.ToHtmlStringRGB(color);

        Image PixelPanel(Transform parent, string name, float x, float y, float width, float height)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Outline));
            go.transform.SetParent(parent, false);
            Position(go.GetComponent<RectTransform>(), x, y, width, height);
            var image = go.GetComponent<Image>();
            image.color = Ink;
            image.raycastTarget = false;
            var edge = go.GetComponent<Outline>();
            edge.effectColor = Edge;
            edge.effectDistance = new Vector2(1, -1);
            return image;
        }

        static Image Fill(Transform parent, string name, float x, float y, float width, float height, Color32 color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Position(go.GetComponent<RectTransform>(), x, y, width, height);
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        TextMeshProUGUI LabelLeft(Transform parent, string name, float left, float y, float width, float height, int size)
        {
            var label = Label(parent, name, left + width / 2, y, width, height, size);
            label.alignment = TextAlignmentOptions.Left;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }

        TextMeshProUGUI LabelRight(Transform parent, string name, float right, float y, float width, float height, int size)
        {
            var label = Label(parent, name, right - width / 2, y, width, height, size);
            label.alignment = TextAlignmentOptions.Right;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }

        // A filled tag (mode, lock). Returns its label; the fill is the label's parent.
        TextMeshProUGUI Chip(Transform parent, string name, float y, float height)
        {
            var fill = Fill(parent, name, 0, y, 10, height, Ink);
            return Label(fill.transform, "Text", 0, 0, 10, height, 6);
        }

        // Sizes the chip to its text and anchors its left edge (or right edge when left is NaN). Returns its width.
        static float PlaceChip(TextMeshProUGUI label, string value, Color32 fill, Color32 ink, float left, float right = float.NaN)
        {
            label.text = value;
            label.color = ink;
            float width = Mathf.Ceil(label.GetPreferredValues(value).x) + 6;
            var rect = (RectTransform)label.transform.parent;
            rect.GetComponent<Image>().color = fill;
            float x = float.IsNaN(right) ? left + width / 2 : right - width / 2;
            rect.anchoredPosition = new Vector2(Mathf.Round(x), rect.anchoredPosition.y);
            rect.sizeDelta = new Vector2(width, rect.sizeDelta.y);
            label.rectTransform.sizeDelta = new Vector2(width, rect.sizeDelta.y);
            return width;
        }

        void CreateHintBar(Transform parent)
        {
            hintStrip = Fill(parent, "ControlsHint", 0, -85, 224, 9, new Color32(10, 8, 24, 230));
            hintLabel = Label(hintStrip.transform, "Text", 0, 0, 220, 9, 6);
            hintLabel.color = Muted;
            hintLabel.overflowMode = TextOverflowModes.Ellipsis;
        }

        void UpdateHintBar(bool idle, bool connected, bool incompatible, OnlineRoomText text)
        {
            bool visible = !incompatible && (connected || idle);
            hintStrip.gameObject.SetActive(visible);
            if (!visible) return;
            hintLabel.text = connected ? text.HintRoom :
                creationOpen && (cursorButton == modeButton || cursorButton == passwordButton || cursorButton == capacityButton || cursorButton == spectatorSetting)
                    ? text.HintForm : text.HintBrowse;
        }

        void CreatePixelPanels(Transform parent)
        {
            rosterRoot = new GameObject("PlayerRoster", typeof(RectTransform));
            rosterRoot.transform.SetParent(parent, false);
            Position(rosterRoot.GetComponent<RectTransform>(), 0, 0, 256, 224);

            // Header: what room am I in, what mode, who can enter and how long until it closes.
            var header = PixelPanel(rosterRoot.transform, "RoomHeader", 0, 64, 216, 22);
            header.color = CardFill;
            roomTitle = LabelLeft(header.transform, "RoomName", -104, 5, 150, 10, 6);
            roomTitle.color = Gold;
            roomTitle.richText = false;
            roomModeChip = Chip(header.transform, "Mode", 5, 9);
            roomInfo = LabelLeft(header.transform, "Info", -104, -5, 140, 10, 6);
            roomInfo.color = Muted;
            roomTimer = LabelRight(header.transform, "Timer", 104, -5, 66, 10, 6);
            roomTimer.overflowMode = TextOverflowModes.Overflow; // The seconds count more than anything beside them.
            roomTimer.textWrappingMode = TextWrappingModes.NoWrap;
            roomInfo.enableAutoSizing = true;
            roomInfo.fontSizeMin = 4;
            roomInfo.fontSizeMax = 6;

            for (int i = 0; i < slotPanels.Length; i++)
            {
                bool spectator = i >= 6;
                float x = i % 2 == 0 ? -54 : 54;
                float y = spectator ? -20 : 41 - i / 2 * 22;
                int slot = i < 6 ? i + 1 : -(i - 5);
                slotPanels[i] = PixelPanel(rosterRoot.transform, (i < 6 ? "SlotP" : "Spectator") + Mathf.Abs(slot), x, y, 106, spectator ? 12 : 20);
                slotPanels[i].raycastTarget = true;
                var button = slotPanels[i].gameObject.AddComponent<Button>();
                slotButtons[i] = button;
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(() => BombermanNetworkManager.SelectLobbySlot(slot));
                AddPointerFocus(button);
                var panel = slotPanels[i].transform;
                if (!spectator)
                {
                    slotTags[i] = Fill(panel, "Tag", -44, 0, 14, 14, PlayerColors[i]);
                    var number = Label(slotTags[i].transform, "PlayerId", 0, 0, 14, 14, 8);
                    number.text = (i + 1).ToString();
                    number.color = i == 1 ? Paper : Ink;
                    slotNames[i] = LabelLeft(panel, "Name", -34, 4, 86, 9, 6);
                    slotBadges[i] = LabelLeft(panel, "State", -34, -5, 86, 9, 6);
                }
                else
                {
                    var number = LabelLeft(panel, "PlayerId", -50, 0, 14, 10, 6);
                    number.text = "S" + (i - 5);
                    number.color = Info;
                    slotNames[i] = LabelLeft(panel, "Name", -34, 0, 86, 10, 6);
                    slotBadges[i] = LabelLeft(panel, "State", -34, 0, 86, 10, 6);
                    slotBadges[i].gameObject.SetActive(false);
                }
                slotNames[i].richText = false;
            }
            arrivalNotice = Label(rosterRoot.transform, "Status", 0, -36, 216, 10, 6);
            arrivalNotice.richText = false;
            arrivalNotice.overflowMode = TextOverflowModes.Ellipsis;
        }

        void RememberJoinedRoom(string name, bool isPrivate)
        {
            joinedRoomName = name ?? "";
            joinedRoomPrivate = isPrivate;
        }

        void UpdateRoomPresentation(bool connected, OnlineRoomText text)
        {
            rosterRoot.SetActive(connected);
            if (!connected)
            {
                rosterInitialized = false;
                presentedLocalId = 0;
                System.Array.Clear(occupiedSlots, 0, occupiedSlots.Length);
                System.Array.Clear(arrivalUntil, 0, arrivalUntil.Length);
                noticeUntil = 0;
                return;
            }
            if (!rosterInitialized) cursorButton = BombermanNetworkManager.CanConfigure ? configureButton : leaveButton;
            int localId = BombermanNetworkManager.LocalRoomPlayerId;
            if (localId <= 0 && !OnlineVersionAuthenticator.RequestSpectator) return; // Wait for the roster that identifies this connection.
            if (presentedLocalId != localId)
            {
                presentedLocalId = localId;
                ownArrival = true;
                noticeUntil = Time.unscaledTime + 5f;
            }
            creationOpen = false;
            if (browser != null && !string.IsNullOrEmpty(OnlineRoomBrowser.CurrentRoomId))
            {
                var listed = browser.Rooms.Find(room => room.id == OnlineRoomBrowser.CurrentRoomId);
                if (listed != null) RememberJoinedRoom(listed.name, listed.requiresPassword);
            }
            bool joined = false;
            int count = 0;
            string adminName = "";
            int admin = BombermanNetworkManager.RoomAdminPlayerId;
            for (int i = 0; i < slotPanels.Length; i++)
            {
                int id = i + 1;
                bool spectator = i >= 6;
                int position = i - 6;
                bool available = spectator ? position < BombermanNetworkManager.RoomSpectatorLimit : id <= BombermanNetworkManager.RoomCapacity;
                slotPanels[i].gameObject.SetActive(available);
                if (!available) continue;
                var spectators = BombermanNetworkManager.RoomSpectators;
                string name = spectator ? (position < spectators.Length ? spectators[position] : "") : BombermanNetworkManager.RoomPlayerName(id);
                bool occupied = spectator ? !string.IsNullOrEmpty(name) : BombermanNetworkManager.IsConnectedSlot(id);
                slotButtons[i].interactable = !occupied;
                if (occupied && !spectator) count++;
                if (occupied && !spectator && id == admin) adminName = name;
                if (rosterInitialized && occupied && !occupiedSlots[i] && id != localId)
                {
                    arrivalUntil[i] = Time.unscaledTime + 5f;
                    noticeUntil = Time.unscaledTime + 5f;
                    arrivalName = name;
                    ownArrival = false;
                    joined = true;
                }
                occupiedSlots[i] = occupied;
                bool recent = occupied && Time.unscaledTime < arrivalUntil[i];
                bool local = occupied && !spectator && id == localId;
                bool focused = slotButtons[i] == cursorButton && slotButtons[i].interactable;
                slotPanels[i].color = focused || recent ? FocusFill : occupied ? CardFill : Ink;
                slotPanels[i].GetComponent<Outline>().effectColor = focused ? Gold : recent ? Good : local ? Info : occupied ? Edge : EdgeDim;
                slotNames[i].text = occupied ? name : spectator && focused ? text.MoveHere : text.FreeSlot;
                slotNames[i].color = occupied ? Paper : focused ? Gold : Muted;
                if (spectator) continue;
                var tag = PlayerColors[i];
                slotTags[i].color = occupied ? tag : new Color32((byte)(tag.r / 3), (byte)(tag.g / 3), (byte)(tag.b / 3), 255);
                var badges = new System.Text.StringBuilder();
                if (recent) badges.Append("<color=#").Append(Hex(Good)).Append('>').Append(text.NewTag).Append("</color> ");
                if (occupied && id == admin) badges.Append("<color=#").Append(Hex(Gold)).Append('>').Append(text.AdminTag).Append("</color> ");
                if (local) badges.Append("<color=#").Append(Hex(Info)).Append('>').Append(text.YouTag).Append("</color>");
                slotBadges[i].text = occupied ? badges.ToString().TrimEnd() : focused ? "<color=#" + Hex(Gold) + ">" + text.MoveHere + "</color>" : "";
            }
            rosterInitialized = true;
            if (joined) PlayLobbySound(confirmSfx);
            // Without spectator seats the status sits right under the player grid.
            arrivalNotice.rectTransform.anchoredPosition = new Vector2(0, BombermanNetworkManager.RoomSpectatorLimit > 0 ? -36 : -24);

            var mode = BombermanNetworkManager.RoomMode;
            float chipWidth = PlaceChip(roomModeChip, text.TableModeName(mode), ModeColor(mode), Paper, float.NaN, 104);
            roomTitle.rectTransform.sizeDelta = new Vector2(204 - chipWidth, 10);
            roomTitle.rectTransform.anchoredPosition = new Vector2(-104 + (204 - chipWidth) / 2, 5);
            roomTitle.text = string.IsNullOrEmpty(joinedRoomName) ? text.Room : joinedRoomName;
            bool isPrivate = joinedRoomPrivate || !string.IsNullOrEmpty(OnlineVersionAuthenticator.RoomPassword);
            roomInfo.text = (isPrivate ? text.PrivateRoom : text.PublicRooms) + " · " +
                string.Format(text.PlayersCount, count, BombermanNetworkManager.RoomCapacity);
            float remaining = BombermanNetworkManager.RoomTimeoutSeconds;
            roomTimer.text = string.Format(text.Closes, System.TimeSpan.FromSeconds(Mathf.CeilToInt(remaining)).ToString(@"mm\:ss"));
            // The width follows the words, so the other label gets what is left in every language.
            float timerWidth = Mathf.Ceil(roomTimer.GetPreferredValues(roomTimer.text).x) + 2;
            Position(roomTimer.rectTransform, 104 - timerWidth / 2, -5, timerWidth, 10);
            Position(roomInfo.rectTransform, -104 + (204 - timerWidth) / 2, -5, 204 - timerWidth, 10);
            roomTimer.color = remaining > 60 ? Muted : remaining > 30 || Mathf.Repeat(Time.unscaledTime, 0.6f) < 0.4f ? Warn : Bad;

            bool notice = Time.unscaledTime < noticeUntil;
            arrivalNotice.text = notice ? (ownArrival ? text.YouJoined : string.Format(text.PlayerJoined, arrivalName)) :
                BombermanNetworkManager.OwnerModeLocked ? GameTextDatabase.Title.BossRushLocked :
                BombermanNetworkManager.RoomCompleted ? text.RunCompleted :
                OnlineVersionAuthenticator.RequestSpectator && localId <= 0 ? text.WatchingRoom :
                BombermanNetworkManager.CanConfigure ? (count >= 2 ? text.ReadyToStart : text.NeedMorePlayers) :
                string.Format(text.WaitingHost, string.IsNullOrEmpty(adminName) ? text.AdminTag : adminName);
            arrivalNotice.color = notice ? Good : BombermanNetworkManager.OwnerModeLocked ? Warn :
                BombermanNetworkManager.CanConfigure && count >= 2 ? Good : Muted;
        }

        void SetStyle(Button button, ButtonStyle style) => buttonStyles[button] = style;

        void RefreshButtonPresentation()
        {
            bool blink = Mathf.Repeat(Time.unscaledTime, 0.8f) < 0.5f;
            foreach (var button in styledButtons)
            {
                if (button == null) continue;
                buttonStyles.TryGetValue(button, out var style);
                bool focused = button == cursorButton && button.interactable;
                var image = button.GetComponent<Image>();
                var edge = button.GetComponent<Outline>();
                switch (style)
                {
                    case ButtonStyle.Card:
                        image.color = focused ? FocusFill : button.interactable ? CardFill : Ink;
                        edge.effectColor = focused ? Gold : button.interactable ? Edge : EdgeDim;
                        break;
                    case ButtonStyle.Field:
                        image.color = focused ? FocusFill : Ink;
                        edge.effectColor = focused ? Gold : Edge;
                        foreach (var label in button.GetComponentsInChildren<TextMeshProUGUI>(true))
                        {
                            if (label.name == "Caption") label.color = focused ? Gold : Muted;
                            else if (label.name.StartsWith("Previous") || label.name.StartsWith("Next"))
                            {
                                label.color = Gold;
                                label.gameObject.SetActive(focused && button.interactable && blink);
                            }
                            else label.color = button.interactable ? Paper : Muted;
                        }
                        break;
                    default:
                        bool primary = style == ButtonStyle.Primary;
                        image.color = focused ? Gold : primary && button.interactable ? new Color32(52, 40, 22, 255) : Ink;
                        edge.effectColor = focused ? Paper : !button.interactable ? EdgeDim : primary ? new Color32(150, 118, 40, 255) : Edge;
                        foreach (var label in button.GetComponentsInChildren<TextMeshProUGUI>(true))
                            label.color = !button.interactable ? Muted : focused ? Ink : primary ? Gold : Paper;
                        break;
                }
            }
        }

        void AddPointerFocus(Button button) => button.gameObject.AddComponent<OnlineLobbyPointerFocus>().Bind(this, button);

        internal void FocusFromPointer(Button button)
        {
            if (button == null || !button.interactable || cursorButton == button) return;
            cursorButton = button;
        }
    }

    // Moves the lobby cursor to the hovered element so mouse, touch and pad share one focus.
    sealed class OnlineLobbyPointerFocus : MonoBehaviour, IPointerEnterHandler
    {
        OnlineLobbyMenu menu;
        Button button;
        public void Bind(OnlineLobbyMenu owner, Button target) { menu = owner; button = target; }
        public void OnPointerEnter(PointerEventData eventData)
        {
            if (menu != null) menu.FocusFromPointer(button);
        }
    }
}
