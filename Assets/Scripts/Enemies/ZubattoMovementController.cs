
using UnityEngine;

/// <summary>
/// Zubatto movement and explosion evasion with ascend,
/// flip, descend, ground shadow and landing stand.
/// </summary>
public sealed class ZubattoMovementController : PenguinMovementController
{
    [Header("Zubatto Jump Visuals")]
    [SerializeField] private AnimatedSpriteRenderer ascend;
    [SerializeField] private AnimatedSpriteRenderer flip;
    [SerializeField] private AnimatedSpriteRenderer descend;
    [SerializeField] private AnimatedSpriteRenderer stand;
    [SerializeField] private GameObject shadow;

    protected override void Awake()
    {
        ResolveVisuals();

        SetShadowVisible(false);

        base.Awake();
    }

    protected override void ShowJumpVisual(Vector2 jumpDirection)
    {
        SetZubattoVisual(ascend);
        SetShadowVisible(true);
    }

    protected override void Die()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
            return;

        SetShadowVisible(false);
        SetZubattoVisual(null);
        ClearJumpArc();

        base.Die();
    }

    protected override void ApplyJumpArc(float progress)
    {
        // Phase boundaries in top00.gif, measured from takeoff.
        float elapsed = progress * jumpDurationSeconds;
        SetZubattoVisual(elapsed < 0.37f ? ascend : elapsed < 0.80f ? flip : descend);
    }

    protected override void BeginLandingPause()
    {
        SetShadowVisible(false);
        ClearJumpArc();

        base.BeginLandingPause();

        SetZubattoVisual(stand);
    }

    protected override void ResumeWalking()
    {
        SetShadowVisible(false);
        SetZubattoVisual(null);
        ClearJumpArc();

        base.ResumeWalking();

        // Restore the walking renderer even when the
        // movement direction has not changed.
        UpdateSpriteDirection(direction);
    }

    /// <summary>
    /// Lets a Rocket Penguin impact trigger the same
    /// evasion as an explosion.
    /// </summary>
    public bool TryEvadeRocketImpact(Vector2 impactPosition)
    {
        return TryEvadeExplosion();
    }

    protected override void SetJumpVisualsEnabled(bool enabled)
    {
        if (!enabled)
        {
            SetShadowVisible(false);
            SetZubattoVisual(null);
        }
    }

    protected override void ClearJumpArc()
    {
        ClearOffset(ascend);
        ClearOffset(flip);
        ClearOffset(descend);
        ClearOffset(stand);
    }

    private void ResolveVisuals()
    {
        ascend ??= FindVisual("Ascend");
        flip ??= FindVisual("Flip");
        descend ??= FindVisual("Descend");
        stand ??= FindVisual("Stand");

        if (shadow == null)
        {
            Transform shadowChild = transform.Find("Shadow");

            if (shadowChild != null)
                shadow = shadowChild.gameObject;
        }
    }

    private AnimatedSpriteRenderer FindVisual(string childName)
    {
        Transform child = transform.Find(childName);

        return child != null
            ? child.GetComponent<AnimatedSpriteRenderer>()
            : null;
    }

    private void SetShadowVisible(bool visible)
    {
        if (shadow == null)
            return;

        if (shadow.activeSelf != visible)
            shadow.SetActive(visible);
    }

    private void SetZubattoVisual(AnimatedSpriteRenderer selected)
    {
        if (selected != null)
            SetWalkingVisualsEnabled(false);

        SetVisible(ascend, selected == ascend);
        SetVisible(flip, selected == flip);
        SetVisible(descend, selected == descend);
        SetVisible(stand, selected == stand);
    }

    private void SetWalkingVisualsEnabled(bool enabled)
    {
        if (spriteUp != null)
            spriteUp.enabled = enabled;

        if (spriteDown != null)
            spriteDown.enabled = enabled;

        if (spriteLeft != null)
            spriteLeft.enabled = enabled;

        if (spriteRight != null)
            spriteRight.enabled = enabled;
    }

    private void SetVisible(
        AnimatedSpriteRenderer visual,
        bool visible
    )
    {
        if (visual == null)
            return;

        if (visible)
        {
            visual.idle = false;

            if (!visual.enabled)
                visual.enabled = true;

            return;
        }

        visual.enabled = false;
    }

    private static void ClearOffset(AnimatedSpriteRenderer visual)
    {
        if (visual != null)
            visual.ClearExternalBase();
    }
}
