using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[Serializable]
public class PlayerInputProfile
{
    public int playerId;

    [Header("Active Joystick (Legacy Display)")]
    [Range(1, 11)] public int joyIndex = 1;

    [Header("Active Gamepad (Stable Identity)")]
    public int gamepadDeviceId = -1;
    public string gamepadProduct = "";

    [Header("Legacy Input - DPad (Hat) Axes per Joystick")]
    [Range(0.05f, 0.95f)] public float axisDeadzone = 0.25f;

    [Tooltip("Invert DPad Y axis if your controller reports Up as -1.")]
    public bool invertDpadY;

    // Bindings are persisted explicitly through PlayerPrefs and SaveSystem's
    // SavedPlayerControls list; Unity does not serialize dictionaries.
    [NonSerialized] public Dictionary<PlayerAction, Binding> bindings = new();

    readonly Dictionary<PlayerAction, Binding> defaultBindings = new();

    [Serializable]
    class BindingWrapper { public Binding binding; }

    public PlayerInputProfile(int id)
    {
        playerId = id;

        BuildDefaultBindingsForPlayer(id);

        ResetToDefault();
    }

    void BuildDefaultBindingsForPlayer(int id)
    {
        defaultBindings.Clear();
        defaultBindings[PlayerAction.ActionL2] = id == 1 ? Binding.FromKey(KeyCode.T) : Binding.Empty();

        if (id == 1 && MobileControlsAutoBootstrap.IsPortMaster)
        {
            foreach (PlayerAction action in Enum.GetValues(typeof(PlayerAction)))
                defaultBindings[action] = NintendoBinding(action, 1);
            return;
        }

        if (id == 1)
        {
            defaultBindings[PlayerAction.MoveUp] = Binding.FromKey(KeyCode.UpArrow);
            defaultBindings[PlayerAction.MoveDown] = Binding.FromKey(KeyCode.DownArrow);
            defaultBindings[PlayerAction.MoveLeft] = Binding.FromKey(KeyCode.LeftArrow);
            defaultBindings[PlayerAction.MoveRight] = Binding.FromKey(KeyCode.RightArrow);

            defaultBindings[PlayerAction.Start] = Binding.FromKey(KeyCode.Return);
            defaultBindings[PlayerAction.Select] = Binding.FromKey(KeyCode.Space);

            defaultBindings[PlayerAction.ActionA] = Binding.FromKey(KeyCode.C);
            defaultBindings[PlayerAction.ActionB] = Binding.FromKey(KeyCode.X);
            defaultBindings[PlayerAction.ActionC] = Binding.FromKey(KeyCode.Z);

            defaultBindings[PlayerAction.ActionL] = Binding.FromKey(KeyCode.S);
            defaultBindings[PlayerAction.ActionR] = Binding.FromKey(KeyCode.D);

            return;
        }

        defaultBindings[PlayerAction.MoveUp] = Binding.Empty();
        defaultBindings[PlayerAction.MoveDown] = Binding.Empty();
        defaultBindings[PlayerAction.MoveLeft] = Binding.Empty();
        defaultBindings[PlayerAction.MoveRight] = Binding.Empty();

        defaultBindings[PlayerAction.Start] = Binding.Empty();
        defaultBindings[PlayerAction.Select] = Binding.Empty();
        defaultBindings[PlayerAction.ActionA] = Binding.Empty();
        defaultBindings[PlayerAction.ActionB] = Binding.Empty();
        defaultBindings[PlayerAction.ActionC] = Binding.Empty();

        defaultBindings[PlayerAction.ActionL] = Binding.Empty();
        defaultBindings[PlayerAction.ActionR] = Binding.Empty();
    }

    public bool HasControllerBindings
    {
        get
        {
            foreach (var binding in bindings.Values)
                if (binding.kind is BindKind.DPad or BindKind.JoyButton)
                    return true;
            return false;
        }
    }

    public static Binding NintendoBinding(PlayerAction action, int index) => action switch
    {
        PlayerAction.MoveUp => Binding.FromDpad(index, 0),
        PlayerAction.MoveDown => Binding.FromDpad(index, 1),
        PlayerAction.MoveLeft => Binding.FromDpad(index, 2),
        PlayerAction.MoveRight => Binding.FromDpad(index, 3),
        PlayerAction.ActionA => Binding.FromJoyButton(index, 1),
        PlayerAction.ActionB => Binding.FromJoyButton(index, 0),
        PlayerAction.ActionC => Binding.FromJoyButton(index, 2),
        PlayerAction.ActionL => Binding.FromJoyButton(index, 4),
        PlayerAction.ActionR => Binding.FromJoyButton(index, 5),
        PlayerAction.ActionL2 => Binding.FromJoyButton(index, 6),
        PlayerAction.Start => Binding.FromJoyButton(index, 8),
        PlayerAction.Select => Binding.FromJoyButton(index, 9),
        _ => Binding.Empty()
    };

    public Binding GetBinding(PlayerAction action) => bindings[action];

    public void SetBinding(PlayerAction action, Binding binding) => bindings[action] = binding;

    public void ResetToDefault()
    {
        bindings.Clear();
        foreach (var kv in defaultBindings)
            bindings[kv.Key] = kv.Value;

        joyIndex = 1;
        gamepadDeviceId = -1;
        gamepadProduct = "";

        EnsureAllActionsExist();
    }

    public Dictionary<PlayerAction, Binding> CloneBindings()
    {
        var copy = new Dictionary<PlayerAction, Binding>(bindings.Count);
        foreach (var kv in bindings)
            copy[kv.Key] = kv.Value;
        return copy;
    }

    public void ApplyBindings(Dictionary<PlayerAction, Binding> source)
    {
        if (source == null) return;

        bindings.Clear();
        foreach (var kv in source)
            bindings[kv.Key] = kv.Value;

        EnsureAllActionsExist();
    }

    public void BindToGamepad(Gamepad pad, int fallbackJoyIndexForDisplay = -1)
    {
        if (pad == null)
            return;

        BindToInputDevice(pad, fallbackJoyIndexForDisplay);
    }

    public void BindToInputDevice(InputDevice device, int fallbackJoyIndexForDisplay = -1)
    {
        if (device == null)
            return;

        UniversalControllerInput.BindProfileToDevice(this, device, fallbackJoyIndexForDisplay);
    }

    public void ClearGamepadBinding()
    {
        gamepadDeviceId = -1;
        gamepadProduct = "";
    }

    public void SaveToPrefs()
    {
        foreach (var kv in bindings)
        {
            var w = new BindingWrapper { binding = kv.Value };
            PlayerPrefs.SetString(PrefKey(kv.Key), JsonUtility.ToJson(w));
        }

        PlayerPrefs.SetInt(PrefHasAny(), 1);
        PlayerPrefs.SetInt(PrefJoyIndex(), joyIndex);
        PlayerPrefs.SetInt(PrefGamepadDeviceId(), gamepadDeviceId);
        PlayerPrefs.SetString(PrefGamepadProduct(), gamepadProduct ?? "");
        PlayerPrefs.Save();
    }

    public void LoadFromPrefs()
    {
        if (!PlayerPrefs.HasKey(PrefHasAny()))
            return;

        if (PlayerPrefs.HasKey(PrefJoyIndex()))
            joyIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefJoyIndex(), joyIndex), 1, 11);

        if (PlayerPrefs.HasKey(PrefGamepadDeviceId()))
            gamepadDeviceId = PlayerPrefs.GetInt(PrefGamepadDeviceId(), -1);

        if (PlayerPrefs.HasKey(PrefGamepadProduct()))
            gamepadProduct = PlayerPrefs.GetString(PrefGamepadProduct(), "");

        foreach (var action in Enum.GetValues(typeof(PlayerAction)))
        {
            var a = (PlayerAction)action;
            var key = PrefKey(a);

            if (!PlayerPrefs.HasKey(key))
                continue;

            var json = PlayerPrefs.GetString(key, string.Empty);
            if (string.IsNullOrEmpty(json))
                continue;

            BindingWrapper w;
            try { w = JsonUtility.FromJson<BindingWrapper>(json); }
            catch { continue; }

            SetBinding(a, w.binding);
        }

        EnsureAllActionsExist();
    }

    void EnsureAllActionsExist()
    {
        foreach (var kv in defaultBindings)
        {
            if (!bindings.ContainsKey(kv.Key))
                bindings[kv.Key] = kv.Value;
        }
    }

    public static void ClearPrefs(int playerId)
    {
        PlayerPrefs.DeleteKey(PrefHasAny(playerId));

        foreach (var action in Enum.GetValues(typeof(PlayerAction)))
            PlayerPrefs.DeleteKey(PrefKey(playerId, (PlayerAction)action));

        PlayerPrefs.DeleteKey(PrefJoyIndex(playerId));
        PlayerPrefs.DeleteKey(PrefGamepadDeviceId(playerId));
        PlayerPrefs.DeleteKey(PrefGamepadProduct(playerId));

        PlayerPrefs.Save();
    }

    string PrefHasAny() => PrefHasAny(playerId);
    static string PrefHasAny(int playerId) => $"P{playerId}_BIND_HAS_ANY";

    string PrefKey(PlayerAction a) => PrefKey(playerId, a);
    static string PrefKey(int playerId, PlayerAction a) => $"P{playerId}_BIND_{a}";

    string PrefJoyIndex() => PrefJoyIndex(playerId);
    static string PrefJoyIndex(int playerId) => $"P{playerId}_JOY_INDEX";

    string PrefGamepadDeviceId() => PrefGamepadDeviceId(playerId);
    static string PrefGamepadDeviceId(int playerId) => $"P{playerId}_GAMEPAD_DEVICE_ID";

    string PrefGamepadProduct() => PrefGamepadProduct(playerId);
    static string PrefGamepadProduct(int playerId) => $"P{playerId}_GAMEPAD_PRODUCT";
}
