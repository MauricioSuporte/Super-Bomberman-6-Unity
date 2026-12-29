using System.Collections.Generic;
using Assets.Scripts.Netcode;
using UnityEngine;
using UnityEngine.UI;

// At the beginning of every room it jumps over the player of this screen, as in the countdown of Battle Mode.
// Around one sofa everybody has one, and alone nobody needs it.
public sealed class QuickMarker : MonoBehaviour
{
    public const float Seconds = 3f;

    sealed class Cursor { public int id; public Image image; public float left = Seconds; }
    readonly List<Cursor> cursors = new();
    RectTransform frame;

    internal int Shown => cursors.FindAll(cursor => cursor.image.isActiveAndEnabled).Count;

    // Whose places are shown on this screen.
    public static List<int> Whose(IReadOnlyList<int> players, bool online, int local)
    {
        var result = new List<int>();
        foreach (int id in players) if (online ? id == local : players.Count > 1) result.Add(id);
        return result;
    }

    public static void Show(GameObject hud, StageUi ui, IReadOnlyList<int> players)
    {
        var marker = hud.AddComponent<QuickMarker>();
        marker.frame = ui.root;
        foreach (int id in Whose(players, NetSync.IsOnline, BombermanNetworkManager.LocalRoomPlayerId))
        {
            var image = StageIntroTransition.CreateBattlePlayerCursor(ui.root, id);
            image.gameObject.SetActive(false);
            marker.cursors.Add(new Cursor { id = id, image = image });
        }
    }

    void LateUpdate()
    {
        for (int i = cursors.Count - 1; i >= 0; i--)
        {
            var cursor = cursors[i];
            var body = RogueDirector.Body(cursor.id);
            bool here = body && body.TryGetComponent<MovementController>(out var walk) && !walk.isDead;
            // The time starts once the player is there. A room that goes on waits in the pause first.
            if (here && !GamePauseController.IsPaused) cursor.left -= Time.deltaTime;
            if (cursor.left <= 0f)
            {
                Destroy(cursor.image.gameObject);
                cursors.RemoveAt(i);
                continue;
            }
            if (cursor.image.gameObject.activeSelf != here) cursor.image.gameObject.SetActive(here);
            if (here) StageIntroTransition.PointAt(cursor.image, frame, body.transform, Time.unscaledTime);
        }
        if (cursors.Count == 0) Destroy(this);
    }
}
