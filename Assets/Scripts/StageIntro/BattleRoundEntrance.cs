using System.Collections;
using Assets.Scripts.Netcode;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public partial class StageIntroTransition
{
    // The dedicated server has no audio device. Use the same timeline on every peer.
    internal const double BattleCountdownSeconds = 83520d / 22050d; // Imported Battle Start samples / Hz.

    internal static int BattleCountdownNumber(double remaining) =>
        Mathf.Clamp(Mathf.CeilToInt((float)(remaining * 3 / BattleCountdownSeconds)), 1, 3);

    IEnumerator BattleRoundEntrance()
    {
        if (!NetSync.IsOnline) PlayerPersistentStats.EnsureSessionBooted();
        skipPreIntroWalkNextRound = false;
        skipPreIntroWalkNextRound_Inspector = false;
        StagePreIntroPlayersWalk.ConsumeSkipOnNextLoad();
        IntroRunning = true;
        EndingRunning = false;
        GamePauseController.ClearPauseFlag();
        Time.timeScale = 0f;
        GameMusicController.Instance?.StopMusic();
        if (stageLabel != null) stageLabel.gameObject.SetActive(false);
        if (gameplayRoot != null) gameplayRoot.SetActive(true);
        if (fadeImage != null)
        {
            fadeImage.gameObject.SetActive(true);
            fadeImage.transform.SetAsLastSibling();
            SetFadeAlpha(1f);
        }

        HoldBattlePlayers();
        bool graphical = !Application.isBatchMode && !(NetworkManager.singleton is BombermanNetworkManager manager && manager.IsDedicatedServer && !NetworkClient.active);
        var fanfare = graphical ? Resources.Load<AudioClip>("Sounds/Battle Start") : null;
        if (fanfare) RequestAudioDataLoad(fanfare);
        yield return PreloadIntroAudio();
        LoadProbe.Begin();
        FindAnyObjectByType<PlayersSpawner>()?.SpawnNow();
        LoadProbe.Mark("battle spawn total");
        if (!NetSync.IsOnline)
        {
            ResyncSpawnedPlayersFromIdentity();
            LoadProbe.Mark("battle resync");
            ApplyPersistentPlayerSkin();
            LoadProbe.Mark("battle skin");
        }

        for (float elapsed = 0; elapsed < 0.5f; elapsed += Time.unscaledDeltaTime)
        {
            if (fadeImage != null) SetFadeAlpha(1f - Mathf.Clamp01(elapsed / 0.5f));
            yield return null;
        }
        if (fadeImage != null) fadeImage.gameObject.SetActive(false);

        GameObject overlay = null;
        RectTransform safe = null;
        Image shade = null, cursor = null;
        var localCursors = new System.Collections.Generic.List<(Image cursor, Transform player, Vector2 origin)>();
        TextMeshProUGUI title = null, waiting = null;
        Canvas canvas = null;
        if (graphical)
        {
            overlay = new GameObject("BattleRoundEntrance", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            var scaler = overlay.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            var viewport = PixelPerfectViewport.ResolveFinalPixelRect(Camera.main);
            scaler.scaleFactor = Mathf.Max(1, Mathf.Floor(Mathf.Min(viewport.width / 256f, viewport.height / 224f)));
            safe = new GameObject("SafeFrame", typeof(RectTransform), typeof(UICameraViewportFitter)).GetComponent<RectTransform>();
            safe.SetParent(overlay.transform, false);
            safe.GetComponent<UICameraViewportFitter>().ForceApplyNow();
            shade = new GameObject("Dim", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            shade.transform.SetParent(safe, false);
            shade.rectTransform.anchorMin = Vector2.zero; shade.rectTransform.anchorMax = Vector2.one;
            shade.rectTransform.sizeDelta = Vector2.zero;
            shade.color = new Color(0, 0, 0, 0.55f); shade.raycastTarget = false;
            title = BattleEntranceText(safe, "StartingMatch", 16);
            waiting = BattleEntranceText(safe, "PleaseWait", -14);
            title.text = GameTextDatabase.Online.StartingMatch;
            waiting.text = GameTextDatabase.Online.PleaseWait;
            if (NetSync.IsOnline)
            {
                if (!OnlineVersionAuthenticator.RequestSpectator)
                    cursor = CreateBattlePlayerCursor(safe, BombermanNetworkManager.LocalRoomPlayerId);
            }
        }

        yield return null; // Let the HUD and spawned visual components finish their first layout.
        if (graphical && !NetSync.IsOnline)
        {
            var hud = FindAnyObjectByType<BattleModeHud>();
            foreach (var player in PlayerIdentity.ActivePlayers)
            {
                if (SaveSystem.GetBattleModePlayerControlMode(player.playerId) != BattleModePlayerControlMode.Man)
                    continue;
                var marker = CreateBattlePlayerCursor(safe, player.playerId);
                var portrait = hud != null ? hud.GetPortraitAnchor(player.playerId) : null;
                if (portrait != null)
                    PlaceCursorAtPortrait(marker, safe, portrait);
                else
                    MoveEntranceCursor(marker, safe, player.transform, Vector2.zero, 1f);
                localCursors.Add((marker, player.transform, marker.rectTransform.anchoredPosition));
            }
        }

        bool acknowledged = false;
        int readyFrames = 0;
        double localRelease = Time.realtimeSinceStartupAsDouble + BattleCountdownSeconds;
        while (NetSync.IsOnline && (BombermanNetworkManager.BattleReleaseTime == 0))
        {
            var hud = FindAnyObjectByType<BattleModeHud>();
            var portrait = hud != null ? hud.GetPortraitAnchor(BombermanNetworkManager.LocalRoomPlayerId) : null;
            if (cursor != null && portrait != null)
            {
                PlaceCursorAtPortrait(cursor, safe, portrait);
                UpdateBattleCursorIdentity(cursor, BombermanNetworkManager.LocalRoomPlayerId);
            }
            if (waiting != null)
            {
                waiting.enabled = Mathf.Repeat(Time.unscaledTime, 0.8f) < 0.5f;
                waiting.rectTransform.anchoredPosition = new Vector2(0, -14 + Mathf.Round(Mathf.Sin(Time.unscaledTime * 6f) * 2f));
            }
            readyFrames = NetworkClient.active && portrait != null && BombermanNetworkManager.HasAllBattlePlayerViews() ? readyFrames + 1 : 0;
            if (!acknowledged && readyFrames >= 2)
            {
                Canvas.ForceUpdateCanvases();
                BombermanNetworkManager.AcknowledgeBattleScreen();
                acknowledged = true;
            }
            yield return null;
        }

        double release = NetSync.IsOnline ? BombermanNetworkManager.BattleReleaseTime : localRelease;
        if (graphical)
        {
            double remaining = release - (NetSync.IsOnline ? NetworkTime.time : Time.realtimeSinceStartupAsDouble);
            if (!NetSync.IsOnline || !OnlineVersionAuthenticator.RequestSpectator || remaining > -0.25)
                PlayBattleCountdown(fanfare, remaining);
            shade.color = new Color(0, 0, 0, 0.2f);
            waiting.enabled = false;
            title.fontSize = 18;
            title.rectTransform.anchoredPosition = Vector2.zero;
            if (MazeJumpAbility.InArena && !(NetSync.IsOnline && OnlineVersionAuthenticator.RequestSpectator)) ShowJumpHint(safe, waiting);
        }
        Vector2 cursorOrigin = cursor != null ? cursor.rectTransform.anchoredPosition : Vector2.zero;
        double cursorStartedAt = Time.realtimeSinceStartupAsDouble;
        while ((NetSync.IsOnline ? NetworkTime.time : Time.realtimeSinceStartupAsDouble) < release)
        {
            double now = NetSync.IsOnline ? NetworkTime.time : Time.realtimeSinceStartupAsDouble;
            if (title != null) title.text = BattleCountdownNumber(release - now).ToString();
            if (cursor != null)
            {
                float cursorElapsed = (float)(Time.realtimeSinceStartupAsDouble - cursorStartedAt);
                var player = NetworkClient.localPlayer;
                if (player != null)
                    MoveEntranceCursor(cursor, safe, player.transform, cursorOrigin, cursorElapsed);
            }
            foreach (var marker in localCursors)
                MoveEntranceCursor(marker.cursor, safe, marker.player, marker.origin,
                    (float)(Time.realtimeSinceStartupAsDouble - cursorStartedAt));
            yield return null;
        }
        if (overlay != null) Destroy(overlay);
        GamePauseController.ClearPauseFlag();
        Time.timeScale = 1f;
        EnableGameplay();
        TryStartDefaultMusicNormalFlow();
        if (NetSync.IsOnline && OnlineVersionAuthenticator.RequestSpectator)
            BombermanNetworkManager.ApplySpectatorBattlePresentation();
    }

    // This arena gives everybody a jump that no HUD icon shows, so the countdown teaches the button.
    static void ShowJumpHint(RectTransform safe, TextMeshProUGUI label)
    {
        label.text = string.Format(StageText.Get("JumpHint"), JumpButtons());
        label.color = new Color32(255, 216, 106, 255);
        label.rectTransform.anchoredPosition = new Vector2(0, -24);
        label.enabled = true;
        var plate = new GameObject("HintPlate", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        plate.transform.SetParent(safe, false);
        plate.transform.SetSiblingIndex(label.transform.GetSiblingIndex());
        plate.rectTransform.anchoredPosition = label.rectTransform.anchoredPosition;
        plate.rectTransform.sizeDelta = new Vector2(Mathf.Ceil(label.GetPreferredValues().x * 0.5f) * 2f + 12f, 16f);
        plate.color = new Color32(20, 12, 48, 224);
        plate.raycastTarget = false;
    }

    // The name printed on what each local player holds: a pad button, a key or the touch button.
    static string JumpButtons()
    {
        var names = new System.Collections.Generic.List<string>();
        void Add(int id)
        {
            string name = PlayerInputManager.Instance != null ? PlayerInputManager.Instance.ButtonName(id, PlayerAction.ActionL, "L") : "L";
            if (!names.Contains(name)) names.Add(name);
        }
        if (NetSync.IsOnline) Add(1);
        else
            foreach (var player in PlayerIdentity.ActivePlayers)
                if (SaveSystem.GetBattleModePlayerControlMode(player.playerId) == BattleModePlayerControlMode.Man) Add(player.playerId);
        return names.Count > 0 ? string.Join(" / ", names) : "L";
    }

    // Ignore encoder padding and the quiet tail below -40 dB when cueing the voice.
    // The fanfare itself continues to play through its natural fade.
    internal static int VoiceCueFrame(float[] tail, int channels)
    {
        for (int i = tail.Length - 1; i >= 0; i--)
            if (Mathf.Abs(tail[i]) >= 0.01f) return i / channels + 1;
        return tail.Length / channels;
    }

    static int FanfareCue(AudioClip clip)
    {
        int frames = Mathf.Min(clip.samples, clip.frequency / 2);
        int offset = clip.samples - frames;
        var tail = new float[frames * clip.channels];
        return clip.GetData(tail, offset) ? offset + VoiceCueFrame(tail, clip.channels) : clip.samples;
    }

    void PlayBattleCountdown(AudioClip fanfare, double remaining)
    {
        // Scene-owned sources stop on exit. A late peer joins the clip at the current beat.
        var sound = new GameObject("BattleCountdownAudio");
        double voiceDelay = System.Math.Max(0, remaining);
        if (fanfare && remaining > 0)
        {
            var source = sound.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = fanfare;
            // Match the active level of bomb placement and the Start voice (~-22 dBFS).
            const float fanfareVolume = 0.43f;
            source.volume = GameAudioSettings.ApplySfxVolume(fanfareVolume);
            int offset = Mathf.Clamp(Mathf.RoundToInt((float)(BattleCountdownSeconds - remaining) * fanfare.frequency),
                0, fanfare.samples - 1);
            source.timeSamples = offset;
            voiceDelay = System.Math.Max(0, FanfareCue(fanfare) - offset) / (double)fanfare.frequency;
            source.Play();
        }

        EnsureStartClipLoaded();
        if (playStartSfxOnIntroEnd && s_startSfxClip)
        {
            var voice = sound.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.clip = s_startSfxClip;
            voice.volume = GameAudioSettings.ApplyVoiceSfxVolume(startSfxVolume);
            voice.PlayScheduled(AudioSettings.dspTime + voiceDelay);
        }
        Destroy(sound, (s_startSfxClip ? s_startSfxClip.length : 0) + 0.25f);
    }

    internal static Image CreateBattlePlayerCursor(RectTransform parent, int playerId)
    {
        var cursor = new GameObject("LocalPlayerCursor", typeof(RectTransform), typeof(Image), typeof(CanvasGroup)).GetComponent<Image>();
        cursor.transform.SetParent(parent, false);
        cursor.rectTransform.sizeDelta = new Vector2(16, 18);
        cursor.color = Color.clear;
        cursor.raycastTarget = false;
        var letter = CreateBattleCursorPart(cursor.transform, "Letter", new Vector2(-3, 3), new Vector2(8, 8));
        letter.sprite = Resources.Load<Sprite>("Sprites/CharacterSelect/Cursor/P");
        CreateBattleCursorPart(cursor.transform, "Number", new Vector2(3, 3), new Vector2(8, 8));
        for (int row = 0; row < 3; row++)
        {
            var arrow = CreateBattleCursorPart(cursor.transform, "Arrow" + row, new Vector2(0, -3 - row), new Vector2(5 - row * 2, 1));
            arrow.color = new Color32(255, 216, 106, 255);
        }
        UpdateBattleCursorIdentity(cursor, playerId);
        return cursor;
    }

    static Image CreateBattleCursorPart(Transform parent, string name, Vector2 position, Vector2 size)
    {
        var part = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Shadow)).GetComponent<Image>();
        part.transform.SetParent(parent, false);
        part.rectTransform.anchoredPosition = position;
        part.rectTransform.sizeDelta = size;
        part.raycastTarget = false;
        part.GetComponent<Shadow>().effectDistance = new Vector2(1, -1);
        return part;
    }

    static void UpdateBattleCursorIdentity(Image cursor, int id)
    {
        var number = cursor.transform.Find("Number").GetComponent<Image>();
        number.sprite = id >= 1 && id <= 6 ? Resources.Load<Sprite>("Sprites/CharacterSelect/Cursor/" + id) : null;
        cursor.GetComponent<CanvasGroup>().alpha = number.sprite != null ? 1f : 0f;
    }

    void Update()
    {
        if (IsBattleModeScene() && IntroRunning) HoldBattlePlayers();
    }

    void HoldBattlePlayers()
    {
        Time.timeScale = 0f;
        RefreshControllers(includeInactive: false);
        foreach (var movement in movementControllers)
            if (movement != null && movement.GetComponent<PlayerIdentity>() != null)
                movement.SetInputLocked(true, true, Vector2.down);
    }

    static TextMeshProUGUI BattleEntranceText(Transform parent, string name, float y)
    {
        var text = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        text.transform.SetParent(parent, false);
        text.rectTransform.sizeDelta = new Vector2(244, 24);
        text.rectTransform.anchoredPosition = new Vector2(0, y);
        text.font = Resources.Load<TMP_FontAsset>("Fonts/Retro Gaming SDF");
        text.fontSize = 8;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        LocalizedTmpFontFallback.Apply(text);
        return text;
    }

    const float CursorTravelSeconds = 0.37f;

    // Over the player the cursor goes up and down by two pixels until the round starts. It never comes down on the head.
    internal static float EntranceCursorSway(float elapsed) =>
        elapsed <= CursorTravelSeconds ? 0f : Mathf.Round(1f - Mathf.Cos((elapsed - CursorTravelSeconds) * 6f));

    // Straight over somebody, without the way from the portrait.
    internal static void PointAt(Image cursor, RectTransform frame, Transform player, float time) => MoveEntranceCursor(cursor, frame, player, default, CursorTravelSeconds + time % 1000f);

    static void MoveEntranceCursor(Image cursor, RectTransform safe, Transform player, Vector2 origin, float elapsed)
    {
        var camera = Camera.main;
        if (player == null || camera == null) return;
        var viewport = PixelPerfectViewport.ResolveFinalPixelRect(camera);
        var point = camera.WorldToViewportPoint(player.position + Vector3.up * 1.25f);
        var screen = new Vector2(viewport.x + point.x * viewport.width, viewport.y + point.y * viewport.height);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(safe, screen, null, out var destination);
        var position = Vector2.Lerp(origin, destination, Mathf.Clamp01(elapsed / CursorTravelSeconds));
        cursor.rectTransform.anchoredPosition = new Vector2(Mathf.Round(position.x), Mathf.Round(position.y) + EntranceCursorSway(elapsed));
    }

    static void PlaceCursorAtPortrait(Image cursor, RectTransform safe, RectTransform portrait)
    {
        var canvas = portrait.GetComponentInParent<Canvas>().rootCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var screen = RectTransformUtility.WorldToScreenPoint(camera, portrait.position);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(safe, screen, null, out var point);
        cursor.rectTransform.anchoredPosition = new Vector2(Mathf.Round(point.x), Mathf.Round(point.y));
    }
}
