using System.Collections.Generic;
using UnityEngine;

public class MobileInputBridge : MonoBehaviour
{
    private static readonly PlayerAction[] Actions = (PlayerAction[])System.Enum.GetValues(typeof(PlayerAction));

    public static MobileInputBridge Instance { get; private set; }

    private readonly Dictionary<PlayerAction, bool> held = new();
    private readonly Dictionary<PlayerAction, bool> down = new();

    private Vector2 moveVector;
    private bool moveVectorActive;
    private bool pendingPress;

    public Vector2 MoveVector => moveVectorActive ? moveVector : Vector2.zero;
    public bool HasMoveVector => moveVectorActive && moveVector.sqrMagnitude > 0f;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        foreach (PlayerAction action in Actions)
        {
            held[action] = false;
            down[action] = false;
        }
    }

    void LateUpdate()
    {
        if (!pendingPress) return;
        pendingPress = false;
        for (int i = 0; i < Actions.Length; i++)
            down[Actions[i]] = false;
    }

    public void Press(PlayerAction action)
    {
        if (!Get(action))
        {
            down[action] = true;
            pendingPress = true;
        }

        held[action] = true;
    }

    public void Release(PlayerAction action)
    {
        held[action] = false;
    }

    public bool Get(PlayerAction action)
    {
        return held.TryGetValue(action, out bool value) && value;
    }

    public bool GetDown(PlayerAction action)
    {
        return down.TryGetValue(action, out bool value) && value;
    }

    public void SetMoveVector(Vector2 value)
    {
        moveVector = Vector2.ClampMagnitude(value, 1f);
        moveVectorActive = moveVector.sqrMagnitude > 0f;
    }

    public void ClearMoveVector()
    {
        moveVector = Vector2.zero;
        moveVectorActive = false;
    }

    public void ClearAll()
    {
        pendingPress = false;
        foreach (var action in Actions) { held[action] = false; down[action] = false; }
        ClearMoveVector();
    }

    void OnDisable() => ClearAll();
    void OnApplicationFocus(bool focus) { if (!focus) ClearAll(); }

    void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }
}
