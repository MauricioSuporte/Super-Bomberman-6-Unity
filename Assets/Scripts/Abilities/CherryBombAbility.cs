using UnityEngine;

// Its bombs burn blue, and the fire stays in the arena for longer.
[DisallowMultipleComponent]
public sealed class CherryBombAbility : MonoBehaviour, IPlayerAbility
{
    public const string AbilityId = "CherryBomb";
    [SerializeField] private bool enabledAbility;

    public string Id => AbilityId;
    public bool IsEnabled => enabledAbility;

    public void Enable() => enabledAbility = true;
    public void Disable() => enabledAbility = false;
}
