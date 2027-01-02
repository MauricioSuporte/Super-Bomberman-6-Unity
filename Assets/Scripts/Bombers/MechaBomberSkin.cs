using UnityEngine;

/// <summary>
/// Draws a Mecha of Stage 1-6 with the sheet, the animations and the palette of the playable Mecha Bomber.
/// </summary>
[RequireComponent(typeof(PlayerBomberSkinController))]
public sealed class MechaBomberSkin : MonoBehaviour
{
    [SerializeField] private BomberSkin palette = BomberSkin.Palette1;

    public BomberSkin Palette => palette;

    private void Awake() => GetComponent<PlayerBomberSkinController>().Apply(palette);
}
