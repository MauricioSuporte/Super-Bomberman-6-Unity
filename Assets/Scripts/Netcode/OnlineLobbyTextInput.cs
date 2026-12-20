using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Assets.Scripts.Netcode
{
    public partial class OnlineLobbyMenu
    {
        TouchScreenKeyboard touchKeyboard;
        bool touchConfirm, touchCancel;
        bool keyboardConfirm, keyboardCancel;
        int previousTextKeys;
        string typedPassword = "";

        static bool ValidRoomName(string value) => !string.IsNullOrWhiteSpace(value) &&
            value.Length <= MaxRoomNameLength && value.All(c => char.IsLetterOrDigit(c) || c is ' ' or '_' or '-' or '\'');
        bool TextInputDown(PlayerAction action) => PlayerInputManager.Instance != null && PlayerInputManager.Instance.GetTextDialogDown(action);
        bool TextConfirm => touchConfirm || keyboardConfirm || TextInputDown(PlayerAction.Start) || TextInputDown(PlayerAction.ActionA);
        bool TextCancel => touchCancel || keyboardCancel || TextInputDown(PlayerAction.ActionB);
        static int TextKeys => Keyboard.current == null ? 0 :
            (Keyboard.current.enterKey.isPressed || Keyboard.current.numpadEnterKey.isPressed ? 1 : 0) |
            (Keyboard.current.escapeKey.isPressed ? 2 : 0);

        void OpenTouchKeyboard(string value, bool password)
        {
            touchConfirm = touchCancel = false;
            keyboardConfirm = keyboardCancel = false;
            previousTextKeys = TextKeys;
            typedPassword = "";
            // PortMaster's host keyboard swaps A and B; its dialogs read the pads directly.
            if (TouchScreenKeyboard.isSupported && Application.isMobilePlatform && !MobileControlsAutoBootstrap.IsPortMaster)
                touchKeyboard = TouchScreenKeyboard.Open(value, password ? TouchScreenKeyboardType.NumberPad : TouchScreenKeyboardType.Default,
                    false, false, password, false, "", password ? 6 : NameLength);
        }

        void CloseTouchKeyboard()
        {
            ReleasePasswordKeyboard();
            if (touchKeyboard != null) touchKeyboard.active = false;
            touchKeyboard = null;
            touchConfirm = touchCancel = false;
        }

        void PollTouchKeyboard(bool password)
        {
            int keys = TextKeys;
            int pressed = keys & ~previousTextKeys;
            previousTextKeys = keys;
            keyboardConfirm = (pressed & 1) != 0;
            keyboardCancel = (pressed & 2) != 0;
            touchConfirm = touchCancel = false;
            if (touchKeyboard != null)
            {
                string value = touchKeyboard.text;
                if (password)
                {
                    typedPassword = new string(value.Where(c => c is >= '0' and <= '9').Take(6).ToArray());
                    for (int i = 0; i < 6; i++) passwordDigits[i] = i < typedPassword.Length ? typedPassword[i] - '0' : 0;
                    passwordDigit = Mathf.Min(typedPassword.Length, 5);
                }
                else
                {
                    editedName = new string(value.Where(c => editingRoomName ? char.IsLetterOrDigit(c) || c is ' ' or '_' or '-' or '\'' : OnlineVersionAuthenticator.IsPlayerNameCharacter(c)).Take(NameLength).ToArray());
                    nameCursor = Mathf.Min(editedName.Length, NameLength - 1);
                    invalidName = false;
                }
                touchConfirm = touchKeyboard.status == TouchScreenKeyboard.Status.Done;
                touchCancel = touchKeyboard.status is TouchScreenKeyboard.Status.Canceled or TouchScreenKeyboard.Status.LostFocus;
            }
            if (password && Keyboard.current != null)
            {
                // Text events are independent of the user's gameplay key bindings.
                if (!passwordKeyboardHooked)
                {
                    Keyboard.current.onTextInput += TypePassword;
                    passwordKeyboardHooked = true;
                    passwordKeyboard = Keyboard.current;
                }
            }
        }

        Keyboard passwordKeyboard;
        bool passwordKeyboardHooked;
        void TypePassword(char c)
        {
            if (!passwordOpen || touchKeyboard != null) return;
            if (c == '\b' && typedPassword.Length > 0) typedPassword = typedPassword[..^1];
            else if (c is >= '0' and <= '9' && typedPassword.Length < 6) typedPassword += c;
            else return;
            for (int i = 0; i < 6; i++) passwordDigits[i] = i < typedPassword.Length ? typedPassword[i] - '0' : 0;
            passwordDigit = Mathf.Min(typedPassword.Length, 5);
        }

        void ReleasePasswordKeyboard()
        {
            if (passwordKeyboard != null) passwordKeyboard.onTextInput -= TypePassword;
            passwordKeyboard = null;
            passwordKeyboardHooked = false;
        }

        // PortMaster's system keyboard belongs to the host and swaps A and B against the
        // game. Names are typed there with the letter grid of the L2 chat instead: A types,
        // B erases, Y adds a space, X switches case, START confirms and the chat button closes.
        static bool UseNamePad => MobileControlsAutoBootstrap.IsPortMaster;
        TMPro.TextMeshProUGUI namePadKeys;
        int namePadCursor;
        bool namePadLowerCase, namePadReleasing;
        OnlineChatOverlay.ChatKey namePadPrevious;

        static OnlineChatOverlay.ChatKey NamePadMask()
        {
            OnlineChatOverlay.ChatKey mask = 0;
            var devices = UniversalControllerInput.ConnectedControllers;
            for (int i = 0; i < devices.Count; i++) mask |= OnlineChatOverlay.PadMask(devices[i]);
            return mask;
        }

        // The chat opens on the chat button: after it closed this dialog, wait for its release.
        bool NamePadReleasing
        {
            get
            {
                if (namePadReleasing && (NamePadMask() & OnlineChatOverlay.ChatKey.Toggle) == 0) namePadReleasing = false;
                return namePadReleasing;
            }
        }

        void BeginNamePad()
        {
            namePadCursor = 0;
            namePadLowerCase = false;
            // A button still held from opening the dialog must not type.
            namePadPrevious = NamePadMask();
            DrawNamePad();
        }

        char NamePadLetter(int index) => namePadLowerCase
            ? char.ToLowerInvariant(OnlineChatOverlay.Letters[index]) : OnlineChatOverlay.Letters[index];

        /// <summary>Reads the pads: 1 confirms, -1 closes, 0 keeps editing.</summary>
        int UpdateNamePad()
        {
            var held = NamePadMask();
            var edge = held & ~namePadPrevious;
            namePadPrevious = held;
            if (edge == 0) return 0;
            if ((edge & OnlineChatOverlay.ChatKey.Toggle) != 0) { namePadReleasing = true; return -1; }
            if ((edge & OnlineChatOverlay.ChatKey.Send) != 0) return 1;
            int count = OnlineChatOverlay.Letters.Length, rows = (count + 9) / 10;
            int x = namePadCursor % 10, y = namePadCursor / 10;
            bool moved = (edge & (OnlineChatOverlay.ChatKey.Up | OnlineChatOverlay.ChatKey.Down |
                OnlineChatOverlay.ChatKey.Left | OnlineChatOverlay.ChatKey.Right)) != 0;
            if ((edge & OnlineChatOverlay.ChatKey.Up) != 0) y = (y + rows - 1) % rows;
            if ((edge & OnlineChatOverlay.ChatKey.Down) != 0) y = (y + 1) % rows;
            if ((edge & OnlineChatOverlay.ChatKey.Left) != 0) x = (x + 9) % 10;
            if ((edge & OnlineChatOverlay.ChatKey.Right) != 0) x = (x + 1) % 10;
            namePadCursor = Mathf.Min(y * 10 + x, count - 1);
            if (moved) PlayLobbySound(moveCursorSfx);
            if ((edge & OnlineChatOverlay.ChatKey.Shift) != 0) namePadLowerCase = !namePadLowerCase;
            if ((edge & OnlineChatOverlay.ChatKey.Insert) != 0) TypeName(NamePadLetter(namePadCursor));
            if ((edge & OnlineChatOverlay.ChatKey.Erase) != 0) TypeName('\b');
            if ((edge & OnlineChatOverlay.ChatKey.Space) != 0) TypeName(' ');
            DrawNamePad();
            return 0;
        }

        void DrawNamePad()
        {
            if (namePadKeys == null) return;
            var keys = new System.Text.StringBuilder("<mspace=9>");
            for (int i = 0; i < OnlineChatOverlay.Letters.Length; i++)
            {
                if (i > 0 && i % 10 == 0) keys.Append('\n');
                if (i == namePadCursor) keys.Append("<mark=#AC337AFF>");
                keys.Append(NamePadLetter(i));
                if (i == namePadCursor) keys.Append("</mark>");
            }
            namePadKeys.text = keys.Append("</mspace>").ToString();
        }

        string NamePadHelp()
        {
            var devices = UniversalControllerInput.ConnectedControllers;
            InputDevice pad = devices.Count > 0 ? devices[0] : null;
            int toggle = pad != null ? OnlineChatOverlay.ToggleButton(pad) : 6;
            string Key(int button) => OnlineChatOverlay.ButtonName(pad, button == toggle ? 6 : button);
            return string.Format(GameTextDatabase.Online.NamePadHelp,
                Key(1), Key(0), Key(2), Key(3), Key(8), OnlineChatOverlay.ButtonName(pad, toggle));
        }
    }
}
