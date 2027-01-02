using UnityEngine;

namespace StageAssets
{
    /// <summary>Connects the two open vertical edges in Stage 3-2, Room 1.</summary>
    public sealed class Stage32Room1VerticalWrap : MonoBehaviour
    {
        [Header("Room 1 openings")]
        [SerializeField] private Vector2 bottomOpeningCell = new(5f, -7f);
        [SerializeField] private Vector2 topOpeningCell = new(5f, 5f);
        [SerializeField, Min(0.1f)] private float openingWidth = 1f;

        private void Awake() => gameObject.AddComponent<StageEdgePassages>()
            .Open(false, topOpeningCell.x, bottomOpeningCell.y, topOpeningCell.y, openingWidth);
    }
}
