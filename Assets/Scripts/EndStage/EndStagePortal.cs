using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
[RequireComponent(typeof(AnimatedSpriteRenderer))]
public sealed class EndStagePortal : EndStage
{
    [Header("Visual")]
    [SerializeField] private AnimatedSpriteRenderer portalRenderer;

    [Header("Unlock Visual Mode")]
    [SerializeField] private bool enableLoopWhenUnlocked = true;

    private Collider2D col;
    private bool forceHiddenVisuals;
    private bool open;

    // As in Super Bomberman 6 of the Super Nintendo, counted in pictures of 1/60 s: the plate
    // blinks five times, rests for half a second and lights up. Only then somebody may step in.
    private const float Picture = 1f / 60f;
    private const int Blinks = 5, BlinkPictures = 3, RestPictures = 30, OpenPictures = 3;
    private static AudioClip appearSfx;

    private void Awake()
    {
        col = GetComponent<Collider2D>();
        if (col != null)
            col.isTrigger = true;

        if (portalRenderer == null)
            portalRenderer = GetComponent<AnimatedSpriteRenderer>();
    }

    protected override void OnStartSetup()
    {
        if (portalRenderer != null)
        {
            if (forceHiddenVisuals)
            {
                HideVisuals();
                return;
            }

            portalRenderer.enabled = true;

            portalRenderer.idle = true;
            portalRenderer.loop = false;
            portalRenderer.SetFrozen(false);

            portalRenderer.CurrentFrame = 0;
            portalRenderer.RefreshFrame();
        }
    }

    protected override void OnUnlocked()
    {
        if (portalRenderer != null)
        {
            if (forceHiddenVisuals)
            {
                open = true;
                HideVisuals();
                return;
            }

            StartCoroutine(Appear());
        }
        else open = true;
    }

    private IEnumerator Appear()
    {
        if (appearSfx == null) appearSfx = Resources.Load<AudioClip>("Sounds/Portal Appear");
        GameAudioSettings.PlaySfxAtPoint(appearSfx, Camera.main != null ? Camera.main.transform.position : transform.position);

        var picture = portalRenderer.GetComponent<SpriteRenderer>();
        for (int i = 0; i < Blinks * 2; i++)
        {
            portalRenderer.enabled = i % 2 == 0;
            if (picture != null) picture.enabled = portalRenderer.enabled;
            yield return new WaitForSeconds(BlinkPictures * Picture);
        }

        portalRenderer.enabled = true;
        if (picture != null) picture.enabled = true;
        portalRenderer.RefreshFrame();
        yield return new WaitForSeconds(RestPictures * Picture);

        portalRenderer.idle = false;
        portalRenderer.loop = enableLoopWhenUnlocked;
        portalRenderer.animationTime = OpenPictures * Picture;
        portalRenderer.SetFrozen(false);
        portalRenderer.CurrentFrame = 0;
        portalRenderer.RefreshFrame();

        open = true;
        // Somebody may have been waiting on it.
        foreach (var other in Physics2D.OverlapPointAll(transform.position))
            if (CanTrigger(other)) { OnTriggerEnter2D(other); break; }
    }

    protected override bool CanTrigger(Collider2D other) => open && base.CanTrigger(other);

    // The endless mode goes on at once: no dance, no fanfare.
    protected override void OnTriggerEnter2D(Collider2D other)
    {
        if (!EndlessRun.Active) { base.OnTriggerEnter2D(other); return; }
        if (!CanTrigger(other)) return;
        isActivated = true;
        SendPlayersOff(other);
        if (enterSfx != null && other.TryGetComponent<AudioSource>(out var voice)) GameAudioSettings.PlaySfx(voice, enterSfx);
        EndlessRun.Enter(gameManager);
    }

    public void SetForceHiddenVisuals(bool value)
    {
        forceHiddenVisuals = value;
        if (forceHiddenVisuals)
            HideVisuals();
    }

    private void HideVisuals()
    {
        SpriteRenderer[] spriteRenderers = GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < spriteRenderers.Length; i++)
        {
            if (spriteRenderers[i] != null)
                spriteRenderers[i].enabled = false;
        }

        AnimatedSpriteRenderer[] animatedRenderers = GetComponentsInChildren<AnimatedSpriteRenderer>(true);
        for (int i = 0; i < animatedRenderers.Length; i++)
        {
            if (animatedRenderers[i] != null)
                animatedRenderers[i].enabled = false;
        }
    }
}
