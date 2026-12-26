using System.Collections;
using UnityEngine;

// The last words of an adventure, over the dark screen of its last stage.
public static class AdventureClear
{
    const float LeastSeconds = 1.5f, MostSeconds = 12f;

    public static IEnumerator Show()
    {
        Display();
        for (float elapsed = 0f; elapsed < MostSeconds; elapsed += Time.unscaledDeltaTime)
        {
            yield return null;
            if (elapsed < LeastSeconds || PlayerInputManager.Instance is not { } input) continue;
            bool online = Assets.Scripts.Netcode.NetSync.IsOnline;
            bool Pressed(PlayerAction action) => online ? input.GetDown(1, action) : input.AnyGetDown(action);
            if (Pressed(PlayerAction.ActionA) || Pressed(PlayerAction.Start)) break;
        }
        AdventureSession.Leave();
    }

    // The label normally sits below the fade.
    public static void Display()
    {
        if (StageIntroTransition.Instance is not { stageLabel: { } label }) return;
        NormalGameOverOverlay.HideNormalGameHudInCurrentScene();
        if (label.gameObject.activeSelf) return;
        var frame = label.transform;
        while (frame.parent && !frame.parent.TryGetComponent<Canvas>(out _)) frame = frame.parent;
        frame.SetAsLastSibling();
        label.gameObject.SetActive(true);
        label.SetAdventureClear();
    }
}
