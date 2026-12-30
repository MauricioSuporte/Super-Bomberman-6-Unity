public static partial class GameTextDatabase
{
    public static TitleScreenText Title => GetTitleScreenText(SaveSystem.GetLanguage());
    public static ControlsMenuText Controls => GetControlsMenuText(SaveSystem.GetLanguage());
    public static UnlockText Unlocks => GetUnlockText(SaveSystem.GetLanguage());
    public static CommonMenuText Common => GetCommonMenuText(SaveSystem.GetLanguage());
    public static PauseMenuText Pause => GetPauseMenuText(SaveSystem.GetLanguage());
    public static SaveFileMenuText SaveFile => GetSaveFileMenuText(SaveSystem.GetLanguage());
    public static AchievementMenuText AchievementsMenu => GetAchievementMenuText(SaveSystem.GetLanguage());
    public static CreditsText Credits => GetCreditsText(SaveSystem.GetLanguage());
    public static WorldMapText WorldMap => GetWorldMapText(SaveSystem.GetLanguage());
    public static BossRushMenuText BossRushMenu => GetBossRushMenuText(SaveSystem.GetLanguage());
    public static BattleModeMenuText BattleModeMenu => GetBattleModeMenuText(SaveSystem.GetLanguage());

    public static TitleScreenText GetTitleScreenText(GameLanguage language)
    {
        return language switch
        {
            GameLanguage.Japanese => JapaneseTitle,
            GameLanguage.Spanish => SpanishTitle,
            GameLanguage.PortugueseBr => PortugueseBrTitle,
            _ => EnglishTitle
        };
    }

    public static ControlsMenuText GetControlsMenuText(GameLanguage language)
    {
        return language switch
        {
            GameLanguage.Japanese => JapaneseControls,
            GameLanguage.Spanish => SpanishControls,
            GameLanguage.PortugueseBr => PortugueseBrControls,
            _ => EnglishControls
        };
    }

    public static UnlockText GetUnlockText(GameLanguage language)
    {
        return language switch
        {
            GameLanguage.Japanese => JapaneseUnlocks,
            GameLanguage.Spanish => SpanishUnlocks,
            GameLanguage.PortugueseBr => PortugueseBrUnlocks,
            _ => EnglishUnlocks
        };
    }

    public static CommonMenuText GetCommonMenuText(GameLanguage language)
    {
        return language switch
        {
            GameLanguage.Japanese => JapaneseCommon,
            GameLanguage.Spanish => SpanishCommon,
            GameLanguage.PortugueseBr => PortugueseBrCommon,
            _ => EnglishCommon
        };
    }

    public static PauseMenuText GetPauseMenuText(GameLanguage language)
    {
        return language switch
        {
            GameLanguage.Japanese => JapanesePause,
            GameLanguage.Spanish => SpanishPause,
            GameLanguage.PortugueseBr => PortugueseBrPause,
            _ => EnglishPause
        };
    }

    public static SaveFileMenuText GetSaveFileMenuText(GameLanguage language)
    {
        return language switch
        {
            GameLanguage.Japanese => JapaneseSaveFile,
            GameLanguage.Spanish => SpanishSaveFile,
            GameLanguage.PortugueseBr => PortugueseBrSaveFile,
            _ => EnglishSaveFile
        };
    }

    public static AchievementMenuText GetAchievementMenuText(GameLanguage language)
    {
        return language switch
        {
            GameLanguage.Japanese => JapaneseAchievementMenu,
            GameLanguage.Spanish => SpanishAchievementMenu,
            GameLanguage.PortugueseBr => PortugueseBrAchievementMenu,
            _ => EnglishAchievementMenu
        };
    }

    public static CreditsText GetCreditsText(GameLanguage language)
    {
        return language switch
        {
            GameLanguage.Japanese => JapaneseCredits,
            GameLanguage.Spanish => SpanishCredits,
            GameLanguage.PortugueseBr => PortugueseBrCredits,
            _ => EnglishCredits
        };
    }

    public static WorldMapText GetWorldMapText(GameLanguage language)
    {
        return language switch
        {
            GameLanguage.Japanese => JapaneseWorldMap,
            GameLanguage.Spanish => SpanishWorldMap,
            GameLanguage.PortugueseBr => PortugueseBrWorldMap,
            _ => EnglishWorldMap
        };
    }

    public static BossRushMenuText GetBossRushMenuText(GameLanguage language)
    {
        return language switch
        {
            GameLanguage.Japanese => JapaneseBossRushMenu,
            GameLanguage.Spanish => SpanishBossRushMenu,
            GameLanguage.PortugueseBr => PortugueseBrBossRushMenu,
            _ => EnglishBossRushMenu
        };
    }

    public static BattleModeMenuText GetBattleModeMenuText(GameLanguage language)
    {
        return language switch
        {
            GameLanguage.Japanese => JapaneseBattleModeMenu,
            GameLanguage.Spanish => SpanishBattleModeMenu,
            GameLanguage.PortugueseBr => PortugueseBrBattleModeMenu,
            _ => EnglishBattleModeMenu
        };
    }

    public static string GetLanguageNativeName(GameLanguage language)
    {
        return language switch
        {
            GameLanguage.Japanese => "日本語",
            GameLanguage.Spanish => "Español",
            GameLanguage.PortugueseBr => "Português (BR)",
            _ => "English"
        };
    }

    public static readonly GameLanguage[] SupportedLanguages =
    {
        GameLanguage.English,
        GameLanguage.Japanese,
        GameLanguage.Spanish,
        GameLanguage.PortugueseBr
    };

    private static readonly CommonMenuText EnglishCommon = new()
    {
        Yes = "YES",
        No = "NO",
        On = "ON",
        Off = "OFF",
        Normal = "NORMAL",
        Hard = "HARD",
        Hardcore = "HARDCORE",
        Easy = "EASY",
        Nightmare = "NIGHTMARE",
        Infinite = "INFINITE",
        Random = "RANDOM",
        Min = "MIN",
        Max = "MAX",
        Stage = "STAGE {0}",
        BattleStage = "Battle Stage {0}",
        Locked = "LOCKED",
        Obtained = "OBTAINED",
        Unlocked = "Unlocked",
        Unlocks = "Unlocks"
    };

    private static readonly CommonMenuText JapaneseCommon = new()
    {
        Yes = "はい",
        No = "いいえ",
        On = "オン",
        Off = "オフ",
        Normal = "ノーマル",
        Hard = "ハード",
        Hardcore = "ハードコア",
        Easy = "イージー",
        Nightmare = "ナイトメア",
        Infinite = "無限",
        Random = "ランダム",
        Min = "最小",
        Max = "最大",
        Stage = "ステージ {0}",
        BattleStage = "バトルステージ {0}",
        Locked = "未解放",
        Obtained = "獲得済み",
        Unlocked = "解放済み",
        Unlocks = "解放"
    };

    private static readonly CommonMenuText SpanishCommon = new()
    {
        Yes = "SÍ",
        No = "NO",
        On = "SÍ",
        Off = "NO",
        Normal = "NORMAL",
        Hard = "DIFÍCIL",
        Hardcore = "EXTREMO",
        Easy = "FÁCIL",
        Nightmare = "PESADILLA",
        Infinite = "INFINITO",
        Random = "ALEATORIO",
        Min = "MÍN",
        Max = "MÁX",
        Stage = "FASE {0}",
        BattleStage = "Fase Batalla {0}",
        Locked = "BLOQUEADO",
        Obtained = "OBTENIDO",
        Unlocked = "Desbloqueado",
        Unlocks = "Desbloquea"
    };

    private static readonly CommonMenuText PortugueseBrCommon = new()
    {
        Yes = "SIM",
        No = "NÃO",
        On = "SIM",
        Off = "NÃO",
        Normal = "NORMAL",
        Hard = "DIFÍCIL",
        Hardcore = "EXTREMO",
        Easy = "FÁCIL",
        Nightmare = "PESADELO",
        Infinite = "INFINITO",
        Random = "ALEATÓRIO",
        Min = "MÍN",
        Max = "MÁX",
        Stage = "FASE {0}",
        BattleStage = "Estágio Batalha {0}",
        Locked = "BLOQUEADO",
        Obtained = "OBTIDO",
        Unlocked = "Liberado",
        Unlocks = "Libera"
    };

    private static readonly TitleScreenText EnglishTitle = new()
    {
        GameModes = "GAME MODES",
        Achievements = "ACHIEVEMENTS",
        Options = "OPTIONS",
        Exit = "EXIT",
        NormalGame = "NORMAL GAME",
        BossRush = "BOSS RUSH",
        BattleMode = "BATTLE MODE",
        Controls = "CONTROLS",
        Language = "LANGUAGE",
        Sound = "SOUND",
        Video = "VIDEO",
        TouchButtons = "TOUCH BUTTONS",
        ResetSave = "RESET SAVE",
        Player1 = "1 PLAYER",
        Player2 = "2 PLAYERS",
        Player3 = "3 PLAYERS",
        Player4 = "4 PLAYERS",
        Fullscreen = "FULLSCREEN",
        WindowSize = "WINDOW SIZE",
        DisplayMode = "SCALING",
        VideoBackground = "BACKGROUND",
        ScreenFilter = "FILTER",
        FilterIntensity = "INTENSITY",
        ScreenFilters = new[] { "OFF", "SCANLINES", "CRT LIGHT", "CRT RGB", "LCD" },
        BackgroundImage = "IMAGE",
        DisplayModes = new[] { "PIXEL PERFECT", "PROPORTIONAL", "STRETCHED" },
        VideoBackgrounds = new[] { "BLACK", "BLURRED GAME" },
        MusicVolume = "MUSIC",
        SfxVolume = "SFX",
        Voices = "VOICES",
        On = "ON",
        Off = "OFF",
        ResetWarning = "ERASE ALL SAVE DATA?",
        ResetNormalSaves = "ALL CAMPAIGN SLOTS",
        ResetUnlocks = "UNLOCKED SKINS, MODES AND ARENAS",
        ResetBossRushRecords = "BOSS RUSH RECORDS",
        ResetControls = "RESETS CONTROLS, VIDEO AND BATTLE SETUP",
        ResetAchievementsLanguage = "ACHIEVEMENTS AND LANGUAGE SETTING",
        ResetPermanent = "THIS CANNOT BE UNDONE",
        ResetFailed = "COULD NOT ERASE SAVE",
        Cancel = "CANCEL",
        PushStart = "PUSH START BUTTON",
        BossRushLocked = "UNLOCKED BY CLEARING NORMAL GAME",
        SaveDataErased = "SAVE DATA ERASED"
    };

    private static readonly TitleScreenText JapaneseTitle = new()
    {
        GameModes = "ゲームモード",
        Achievements = "実績",
        Options = "オプション",
        Exit = "終了",
        NormalGame = "ノーマルゲーム",
        BossRush = "ボスラッシュ",
        BattleMode = "バトルモード",
        Controls = "操作設定",
        Language = "言語",
        Video = "ビデオ",
        TouchButtons = "TOUCH BUTTONS",
        ResetSave = "セーブ消去",
        Player1 = "1人プレイ",
        Player2 = "2人プレイ",
        Player3 = "3人プレイ",
        Player4 = "4人プレイ",
        Fullscreen = "フルスクリーン",
        WindowSize = "ウィンドウサイズ",
        DisplayMode = "表示モード",
        VideoBackground = "背景",
        ScreenFilter = "フィルター",
        FilterIntensity = "強さ",
        ScreenFilters = new[] { "オフ", "走査線", "CRT ライト", "CRT RGB", "LCD" },
        BackgroundImage = "画像",
        DisplayModes = new[] { "ピクセルパーフェクト", "縦横比を維持", "引き伸ばし" },
        VideoBackgrounds = new[] { "黒", "ゲームぼかし" },
        On = "オン",
        Off = "オフ",
        ResetWarning = "全セーブデータを消去しますか？",
        ResetNormalSaves = "全スロットのゲーム進行",
        ResetUnlocks = "解放したスキン・モード・ステージ",
        ResetBossRushRecords = "ボスラッシュ記録",
        ResetControls = "操作・画面・バトル設定も初期化",
        ResetAchievementsLanguage = "実績と設定した言語",
        ResetPermanent = "元に戻せません",
        ResetFailed = "セーブを消去できませんでした",
        Cancel = "キャンセル",
        PushStart = "スタートボタンをおしてください",
        BossRushLocked = "ノーマルゲームクリアで解放",
        SaveDataErased = "セーブデータを消去しました"
    };

    private static readonly TitleScreenText SpanishTitle = new()
    {
        GameModes = "MODOS DE JUEGO",
        Achievements = "LOGROS",
        Options = "OPCIONES",
        Exit = "SALIR",
        NormalGame = "JUEGO NORMAL",
        BossRush = "JEFE RUSH",
        BattleMode = "MODO BATALLA",
        Controls = "CONTROLES",
        Language = "IDIOMA",
        Sound = "SONIDO",
        Video = "VIDEO",
        TouchButtons = "BOTONES TOUCH",
        ResetSave = "BORRAR PARTIDA",
        Player1 = "1 JUGADOR",
        Player2 = "2 JUGADORES",
        Player3 = "3 JUGADORES",
        Player4 = "4 JUGADORES",
        Fullscreen = "PANTALLA COMPLETA",
        WindowSize = "TAMAÑO VENTANA",
        DisplayMode = "ESCALA",
        VideoBackground = "FONDO",
        ScreenFilter = "FILTRO",
        FilterIntensity = "INTENSIDAD",
        ScreenFilters = new[] { "NO", "SCANLINES", "CRT SUAVE", "CRT RGB", "LCD" },
        BackgroundImage = "IMAGEN",
        DisplayModes = new[] { "PIXEL PERFECT", "PROPORCIONAL", "ESTIRADO" },
        VideoBackgrounds = new[] { "NEGRO", "JUEGO BORROSO" },
        On = "SÍ",
        Off = "NO",
        ResetWarning = "¿BORRAR TODOS LOS DATOS?",
        ResetNormalSaves = "TODAS LAS PARTIDAS",
        ResetUnlocks = "SKINS, MODOS Y ARENAS DESBLOQUEADOS",
        ResetBossRushRecords = "RÉCORDS DE BOSS RUSH",
        ResetControls = "REINICIA MANDOS, VÍDEO Y BATALLA",
        ResetAchievementsLanguage = "LOGROS E IDIOMA CONFIGURADO",
        ResetPermanent = "ESTO ES IRREVERSIBLE",
        ResetFailed = "NO SE PUDO BORRAR",
        Cancel = "CANCELAR",
        PushStart = "PULSA START",
        BossRushLocked = "SE DESBLOQUEA AL COMPLETAR JUEGO NORMAL",
        SaveDataErased = "DATOS BORRADOS"
    };

    private static readonly TitleScreenText PortugueseBrTitle = new()
    {
        GameModes = "MODOS DE JOGO",
        Achievements = "CONQUISTAS",
        Options = "OPÇÕES",
        Exit = "SAIR",
        NormalGame = "JOGO NORMAL",
        BossRush = "CORRIDA DE CHEFES",
        BattleMode = "MODO BATALHA",
        Controls = "CONTROLES",
        Language = "IDIOMA",
        Sound = "SOM",
        Video = "VIDEO",
        TouchButtons = "BOTÕES TOUCH",
        ResetSave = "APAGAR SAVE",
        Player1 = "1 JOGADOR",
        Player2 = "2 JOGADORES",
        Player3 = "3 JOGADORES",
        Player4 = "4 JOGADORES",
        Fullscreen = "TELA CHEIA",
        WindowSize = "TAMANHO DA JANELA",
        DisplayMode = "ESCALA",
        VideoBackground = "FUNDO",
        ScreenFilter = "FILTRO",
        FilterIntensity = "INTENSIDADE",
        ScreenFilters = new[] { "DESATIVADO", "SCANLINES", "CRT LEVE", "CRT RGB", "LCD" },
        BackgroundImage = "IMAGEM",
        DisplayModes = new[] { "PIXEL PERFECT", "PROPORCIONAL", "ESTICADO" },
        VideoBackgrounds = new[] { "PRETO", "JOGO BORRADO" },
        On = "SIM",
        Off = "NÃO",
        ResetWarning = "APAGAR TODOS OS DADOS?",
        ResetNormalSaves = "TODOS OS SLOTS DA CAMPANHA",
        ResetUnlocks = "SKINS, MODOS E ARENAS LIBERADOS",
        ResetBossRushRecords = "RECORDES DO BOSS RUSH",
        ResetControls = "REDEFINE CONTROLES, VÍDEO E BATALHA",
        ResetAchievementsLanguage = "CONQUISTAS E IDIOMA SELECIONADO",
        ResetPermanent = "ESTA AÇÃO É IRREVERSÍVEL",
        ResetFailed = "FALHA AO APAGAR O SAVE",
        Cancel = "CANCELAR",
        PushStart = "PRESSIONE  START",
        BossRushLocked = "LIBERADO AO COMPLETAR O JOGO NORMAL",
        SaveDataErased = "SAVE APAGADO"
    };

    private static readonly ControlsMenuText EnglishControls = new()
    {
        Title = "CONTROLS",
        ChoosePlayer = "CHOOSE A PLAYER",
        Player = "PLAYER",
        On = "ON",
        Off = "OFF",
        Yes = "YES",
        No = "NO",
        MapControls = "MAP CONTROLS",
        TogglePlayer = "TOGGLE PLAYER",
        RestoreDefaultKeys = "RESTORE DEFAULT KEYS",
        Return = "RETURN",
        Confirm = "CONFIRM",
        Cancel = "CANCEL",
        RestoreDefaultKeysQuestion = "RESTORE DEFAULT KEYS?",
        ConfiguringPlayer = "CONFIGURING PLAYER",
        PressControlsYouWant = "PRESS THE CONTROLS YOU WANT",
        ToUseForThisPlayer = "TO USE FOR THIS PLAYER.",
        PressAnyKeyOrButton = "PRESS ANY KEY OR BUTTON",
        ToStartMapping = "TO START MAPPING",
        EscBToCancel = "ESC / B TO CANCEL",
        EscToCancel = "ESC TO CANCEL",
        HoldBToCancel = "HOLD B TO CANCEL",
        ChooseButtonFor = "CHOOSE A BUTTON FOR:",
        ConfirmPlaceBomb = "CONFIRM / PLACE BOMB",
        ReturnExplodeControlBomb = "RETURN / EXPLODE CONTROL BOMB",
        Abilities = "ABILITIES",
        Pause = "PAUSE",
        Directional = "DIRECTION",
        Emote = "EMOTE",
        Dismount = "DISMOUNT",
        StopKickedBombs = "STOP KICKED BOMBS",
        Riding = "RIDING",
        PlayerActivationUnavailable = "PLAYER ACTIVATION IS UNAVAILABLE.",
        KeyAlreadyInUse = "KEY {0} IS ALREADY IN USE!",
        PleasePressAnotherKey = "PLEASE PRESS ANOTHER KEY.",
        MoveUp = "UP",
        MoveDown = "DOWN",
        MoveLeft = "LEFT",
        MoveRight = "RIGHT",
        Start = "START",
        Select = "SELECT",
        ActionA = "A",
        ActionB = "B",
        ActionC = "C",
        ActionL = "L",
        ActionR = "R"
    };

    private static readonly ControlsMenuText JapaneseControls = new()
    {
        Title = "操作設定",
        ChoosePlayer = "プレイヤーを選択",
        Player = "プレイヤー",
        On = "オン",
        Off = "オフ",
        Yes = "はい",
        No = "いいえ",
        MapControls = "操作を設定",
        TogglePlayer = "プレイヤー切替",
        RestoreDefaultKeys = "初期設定に戻す",
        Return = "戻る",
        Confirm = "決定",
        Cancel = "キャンセル",
        RestoreDefaultKeysQuestion = "初期設定に戻しますか?",
        ConfiguringPlayer = "設定中 プレイヤー",
        PressControlsYouWant = "使いたい操作を押してください",
        ToUseForThisPlayer = "このプレイヤーに使用します。",
        PressAnyKeyOrButton = "キーかボタンを押す",
        ToStartMapping = "割り当てを開始",
        EscBToCancel = "ESC / B でキャンセル",
        EscToCancel = "ESC でキャンセル",
        HoldBToCancel = "B 長押しでキャンセル",
        ChooseButtonFor = "ボタンを選択:",
        ConfirmPlaceBomb = "決定 / 爆弾を置く",
        ReturnExplodeControlBomb = "戻る / リモコン爆弾を爆破",
        Abilities = "特殊能力",
        Pause = "ポーズ",
        Directional = "方向キー",
        Emote = "エモート",
        Dismount = "降りる",
        StopKickedBombs = "蹴った爆弾を止める",
        Riding = "乗車中",
        PlayerActivationUnavailable = "プレイヤー切替は使用できません。",
        KeyAlreadyInUse = "キー {0} は使用中です!",
        PleasePressAnotherKey = "別のキーを押してください。",
        MoveUp = "上",
        MoveDown = "下",
        MoveLeft = "左",
        MoveRight = "右",
        Start = "スタート",
        Select = "セレクト",
        ActionA = "A",
        ActionB = "B",
        ActionC = "C",
        ActionL = "L",
        ActionR = "R"
    };

    private static readonly ControlsMenuText SpanishControls = new()
    {
        Title = "CONTROLES",
        ChoosePlayer = "ELIGE UN JUGADOR",
        Player = "JUGADOR",
        On = "SÍ",
        Off = "NO",
        Yes = "SÍ",
        No = "NO",
        MapControls = "ASIGNAR CONTROLES",
        TogglePlayer = "ACTIVAR JUGADOR",
        RestoreDefaultKeys = "RESTAURAR TECLAS",
        Return = "VOLVER",
        Confirm = "CONFIRMAR",
        Cancel = "CANCELAR",
        RestoreDefaultKeysQuestion = "¿RESTAURAR TECLAS?",
        ConfiguringPlayer = "CONFIGURANDO JUGADOR",
        PressControlsYouWant = "PULSA LOS CONTROLES QUE QUIERAS",
        ToUseForThisPlayer = "USAR CON ESTE JUGADOR.",
        PressAnyKeyOrButton = "PULSA UNA TECLA O BOTÓN",
        ToStartMapping = "PARA EMPEZAR",
        EscBToCancel = "ESC / B PARA CANCELAR",
        EscToCancel = "ESC PARA CANCELAR",
        HoldBToCancel = "MANTÉN B PARA CANCELAR",
        ChooseButtonFor = "ELIGE UN BOTÓN PARA:",
        ConfirmPlaceBomb = "CONFIRMAR / PONER BOMBA",
        ReturnExplodeControlBomb = "VOLVER / EXPLOTAR BOMBA CONTROL",
        Abilities = "HABILIDADES",
        Pause = "PAUSA",
        Directional = "DIRECCIONAL",
        Emote = "EMOTE",
        Dismount = "BAJAR",
        StopKickedBombs = "DETENER BOMBAS PATEADAS",
        Riding = "MONTADO",
        PlayerActivationUnavailable = "NO SE PUEDE ACTIVAR JUGADORES.",
        KeyAlreadyInUse = "¡LA TECLA {0} YA ESTÁ EN USO!",
        PleasePressAnotherKey = "PULSA OTRA TECLA.",
        MoveUp = "ARRIBA",
        MoveDown = "ABAJO",
        MoveLeft = "IZQUIERDA",
        MoveRight = "DERECHA",
        Start = "START",
        Select = "SELECT",
        ActionA = "A",
        ActionB = "B",
        ActionC = "C",
        ActionL = "L",
        ActionR = "R"
    };

    private static readonly ControlsMenuText PortugueseBrControls = new()
    {
        Title = "CONTROLES",
        ChoosePlayer = "ESCOLHA UM JOGADOR",
        Player = "JOGADOR",
        On = "SIM",
        Off = "NÃO",
        Yes = "SIM",
        No = "NÃO",
        MapControls = "MAPEAR CONTROLES",
        TogglePlayer = "ATIVAR JOGADOR",
        RestoreDefaultKeys = "RESTAURAR TECLAS",
        Return = "VOLTAR",
        Confirm = "CONFIRMAR",
        Cancel = "CANCELAR",
        RestoreDefaultKeysQuestion = "RESTAURAR TECLAS?",
        ConfiguringPlayer = "CONFIGURANDO JOGADOR",
        PressControlsYouWant = "APERTE OS CONTROLES QUE DESEJA",
        ToUseForThisPlayer = "USAR COM ESTE JOGADOR.",
        PressAnyKeyOrButton = "APERTE UMA TECLA OU BOTÃO",
        ToStartMapping = "PARA COMEÇAR",
        EscBToCancel = "ESC / B PARA CANCELAR",
        EscToCancel = "ESC PARA CANCELAR",
        HoldBToCancel = "SEGURE B PARA CANCELAR",
        ChooseButtonFor = "ESCOLHA UM BOTÃO PARA:",
        ConfirmPlaceBomb = "CONFIRMAR / COLOCAR BOMBA",
        ReturnExplodeControlBomb = "VOLTAR / EXPLODIR BOMBA CONTROLE",
        Abilities = "HABILIDADES",
        Pause = "PAUSA",
        Directional = "DIRECIONAL",
        Emote = "EMOTE",
        Dismount = "DESCER",
        StopKickedBombs = "PARAR BOMBAS CHUTADAS",
        Riding = "MONTADO",
        PlayerActivationUnavailable = "ATIVAÇÃO DE JOGADOR INDISPONÍVEL.",
        KeyAlreadyInUse = "TECLA {0} JÁ ESTÁ EM USO!",
        PleasePressAnotherKey = "APERTE OUTRA TECLA.",
        MoveUp = "CIMA",
        MoveDown = "BAIXO",
        MoveLeft = "ESQUERDA",
        MoveRight = "DIREITA",
        Start = "START",
        Select = "SELECT",
        ActionA = "A",
        ActionB = "B",
        ActionC = "C",
        ActionL = "L",
        ActionR = "R"
    };

    private static readonly PauseMenuText EnglishPause = new()
    {
        Stage = "STAGE",
        Pause = "PAUSE!",
        Resume = "RESUME",
        RestartRound = "RESTART ROUND",
        ReturnToBossRush = "RETURN TO BOSS RUSH",
        ReturnToWorldMap = "RETURN TO WORLD MAP",
        ReturnToTitle = "RETURN TO TITLE",
        ReturnToStageSelect = "RETURN TO STAGE SELECT",
        ReturnToWorldMapQuestion = "Return to World Map?",
        ReturnToBossRushQuestion = "Return to Boss Rush?",
        ReturnToTitleQuestion = "Return to Title Screen?",
        RestartRoundQuestion = "Restart Round?",
        ReturnToStageSelectQuestion = "Return to Stage Select?"
    };

    private static readonly PauseMenuText JapanesePause = new()
    {
        Stage = "ステージ",
        Pause = "ポーズ!",
        Resume = "再開",
        RestartRound = "ラウンドやり直し",
        ReturnToBossRush = "ボスラッシュへ戻る",
        ReturnToWorldMap = "ワールドマップへ戻る",
        ReturnToTitle = "タイトルへ戻る",
        ReturnToStageSelect = "ステージ選択へ戻る",
        ReturnToWorldMapQuestion = "ワールドマップへ戻りますか?",
        ReturnToBossRushQuestion = "ボスラッシュへ戻りますか?",
        ReturnToTitleQuestion = "タイトル画面へ戻りますか?",
        RestartRoundQuestion = "ラウンドをやり直しますか?",
        ReturnToStageSelectQuestion = "ステージ選択へ戻りますか?"
    };

    private static readonly PauseMenuText SpanishPause = new()
    {
        Stage = "FASE",
        Pause = "PAUSA!",
        Resume = "CONTINUAR",
        RestartRound = "REINICIAR RONDA",
        ReturnToBossRush = "VOLVER A JEFE RUSH",
        ReturnToWorldMap = "VOLVER AL MAPA",
        ReturnToTitle = "VOLVER AL TÍTULO",
        ReturnToStageSelect = "VOLVER A FASES",
        ReturnToWorldMapQuestion = "¿Volver al mapa?",
        ReturnToBossRushQuestion = "¿Volver a Jefe Rush?",
        ReturnToTitleQuestion = "¿Volver a la pantalla de título?",
        RestartRoundQuestion = "¿Reiniciar ronda?",
        ReturnToStageSelectQuestion = "¿Volver a seleccionar fase?"
    };

    private static readonly PauseMenuText PortugueseBrPause = new()
    {
        Stage = "FASE",
        Pause = "PAUSA!",
        Resume = "CONTINUAR",
        RestartRound = "REINICIAR RODADA",
        ReturnToBossRush = "VOLTAR AOS CHEFES",
        ReturnToWorldMap = "VOLTAR AO MAPA",
        ReturnToTitle = "VOLTAR AO TÍTULO",
        ReturnToStageSelect = "VOLTAR ÀS FASES",
        ReturnToWorldMapQuestion = "Voltar para o Mapa?",
        ReturnToBossRushQuestion = "Voltar para a Corrida de Chefes?",
        ReturnToTitleQuestion = "Voltar para a Tela de Título?",
        RestartRoundQuestion = "Reiniciar rodada?",
        ReturnToStageSelectQuestion = "Voltar para a seleção de fase?"
    };

    private static readonly SaveFileMenuText EnglishSaveFile = new()
    {
        MainPrompt = "NORMAL GAME",
        NewGamePrompt = "START WHICH FILE?",
        DifficultyPrompt = "SELECT DIFFICULTY",
        ContinuePrompt = "CONTINUE WHICH FILE?",
        DeletePrompt = "DELETE WHICH FILE?",
        SlotLabelPrefix = "File ",
        EmptySlot = "---",
        NewGame = "New Game",
        Continue = "Continue",
        DeleteFile = "Delete File",
        NoEmptySlot = "NO EMPTY SLOT",
        NoSaveData = "NO SAVE DATA",
        HardcoreLocked = "CLEAR NORMAL GAME ON HARD",
        EasyHint = "• INFINITE LIVES\n• INSTANT RESPAWN",
        NormalHint = "• INFINITE LIVES",
        HardHint = "• STRONGER ENEMIES\n• LIMITED LIVES AND CONTINUES",
        HardcoreHint = "• STRONGER ENEMIES\n• ONLY 1 LIFE"
    };

    private static readonly SaveFileMenuText JapaneseSaveFile = new()
    {
        MainPrompt = "ノーマルゲーム",
        NewGamePrompt = "どのファイルではじめますか?",
        DifficultyPrompt = "難易度を選択",
        ContinuePrompt = "どのファイルを続けますか?",
        DeletePrompt = "どのファイルを消しますか?",
        SlotLabelPrefix = "ファイル ",
        EmptySlot = "---",
        NewGame = "はじめから",
        Continue = "つづきから",
        DeleteFile = "ファイル消去",
        NoEmptySlot = "空きファイルがありません",
        NoSaveData = "セーブデータがありません",
        HardcoreLocked = "ハードでノーマルゲームをクリア",
        EasyHint = "• 残機無限\n• 即リスポーン",
        NormalHint = "• 残機無限",
        HardHint = "• 敵が強くなる\n• 残機制・コンティニューあり",
        HardcoreHint = "• 敵が強くなる\n• 残機は1のみ"
    };

    private static readonly SaveFileMenuText SpanishSaveFile = new()
    {
        MainPrompt = "JUEGO NORMAL",
        NewGamePrompt = "¿QUÉ ARCHIVO INICIAR?",
        DifficultyPrompt = "SELECCIONA DIFICULTAD",
        ContinuePrompt = "¿QUÉ ARCHIVO CONTINUAR?",
        DeletePrompt = "¿QUÉ ARCHIVO BORRAR?",
        SlotLabelPrefix = "Archivo ",
        EmptySlot = "---",
        NewGame = "Nuevo Juego",
        Continue = "Continuar",
        DeleteFile = "Borrar Archivo",
        NoEmptySlot = "NO HAY ARCHIVO VACÍO",
        NoSaveData = "NO HAY DATOS",
        HardcoreLocked = "COMPLETA JUEGO NORMAL EN DIFÍCIL",
        EasyHint = "• VIDAS INFINITAS\n• REAPARICIÓN INSTANTÁNEA",
        NormalHint = "• VIDAS INFINITAS",
        HardHint = "• ENEMIGOS MÁS FUERTES\n• VIDAS LIMITADAS Y CONTINUES",
        HardcoreHint = "• ENEMIGOS MÁS FUERTES\n• SOLO 1 VIDA"
    };

    private static readonly SaveFileMenuText PortugueseBrSaveFile = new()
    {
        MainPrompt = "JOGO NORMAL",
        NewGamePrompt = "COMEÇAR EM QUAL ARQUIVO?",
        DifficultyPrompt = "SELECIONE A DIFICULDADE",
        ContinuePrompt = "CONTINUAR QUAL ARQUIVO?",
        DeletePrompt = "APAGAR QUAL ARQUIVO?",
        SlotLabelPrefix = "Arquivo ",
        EmptySlot = "---",
        NewGame = "Novo Jogo",
        Continue = "Continuar",
        DeleteFile = "Apagar Arquivo",
        NoEmptySlot = "NENHUM ARQUIVO VAZIO",
        NoSaveData = "NENHUM SAVE",
        HardcoreLocked = "TERMINE O JOGO NORMAL NO DIFÍCIL",
        EasyHint = "• VIDAS INFINITAS\n• RESPAWN INSTANTÂNEO",
        NormalHint = "• VIDAS INFINITAS",
        HardHint = "• INIMIGOS MAIS FORTES\n• VIDAS LIMITADAS E CONTINUES",
        HardcoreHint = "• INIMIGOS MAIS FORTES\n• APENAS 1 VIDA"
    };

    private static readonly AchievementMenuText EnglishAchievementMenu = new()
    {
        Title = "ACHIEVEMENTS",
        Progress = "Unlocked: {0} of {1}",
        DetailState = "{0} - {1}",
        RewardLine = "{0}: {1}"
    };

    private static readonly AchievementMenuText JapaneseAchievementMenu = new()
    {
        Title = "実績",
        Progress = "解放済み: {0} / {1}",
        DetailState = "{0} - {1}",
        RewardLine = "{0}: {1}"
    };

    private static readonly AchievementMenuText SpanishAchievementMenu = new()
    {
        Title = "LOGROS",
        Progress = "Desbloqueados: {0} de {1}",
        DetailState = "{0} - {1}",
        RewardLine = "{0}: {1}"
    };

    private static readonly AchievementMenuText PortugueseBrAchievementMenu = new()
    {
        Title = "CONQUISTAS",
        Progress = "Desbloqueadas: {0} de {1}",
        DetailState = "{0} - {1}",
        RewardLine = "{0}: {1}"
    };

    private static readonly CreditsText EnglishCredits = new()
    {
        DemoComplete = "DEMO {0} COMPLETE!",
        OpenSourceProject = "OPEN SOURCE PROJECT",
        PressStart = "PRESS START",
        ReturnToTitle = "TO RETURN TO TITLE SCREEN",
        StageCompletion = "STAGE COMPLETION",
        AchievementsUnlocked = "ACHIEVEMENTS UNLOCKED",
        Of = "OF",
        Tribute = "Tribute to Bomberman",
        Coding = "Coding",
        SpriteContribution = "Sprite Contribution",
        PlaytestingFeedback = "Playtesting/Feedback",
        SoundsMusics = "Sounds/Musics",
        BaseOfTheGame = "Base of the Game"
    };

    private static readonly CreditsText JapaneseCredits = new()
    {
        DemoComplete = "デモ{0} クリア!",
        OpenSourceProject = "オープンソースプロジェクト",
        PressStart = "STARTを押す",
        ReturnToTitle = "タイトル画面へ戻る",
        StageCompletion = "ステージ達成率",
        AchievementsUnlocked = "実績解放",
        Of = "/",
        Tribute = "Bombermanへのトリビュート",
        Coding = "プログラム",
        SpriteContribution = "スプライト協力",
        PlaytestingFeedback = "テストプレイ/フィードバック",
        SoundsMusics = "サウンド/音楽",
        BaseOfTheGame = "ゲームのベース"
    };

    private static readonly CreditsText SpanishCredits = new()
    {
        DemoComplete = "¡DEMO {0} COMPLETA!",
        OpenSourceProject = "PROYECTO DE CÓDIGO ABIERTO",
        PressStart = "PULSA START",
        ReturnToTitle = "PARA VOLVER AL TÍTULO",
        StageCompletion = "PROGRESO DE FASES",
        AchievementsUnlocked = "LOGROS DESBLOQUEADOS",
        Of = "DE",
        Tribute = "Tributo a Bomberman",
        Coding = "Programación",
        SpriteContribution = "Contribución de Sprites",
        PlaytestingFeedback = "Pruebas/Comentarios",
        SoundsMusics = "Sonidos/Músicas",
        BaseOfTheGame = "Base del Juego"
    };

    private static readonly CreditsText PortugueseBrCredits = new()
    {
        DemoComplete = "DEMO {0} COMPLETA!",
        OpenSourceProject = "PROJETO OPEN SOURCE",
        PressStart = "APERTE START",
        ReturnToTitle = "PARA VOLTAR À TELA DE TÍTULO",
        StageCompletion = "PROGRESSO DAS FASES",
        AchievementsUnlocked = "CONQUISTAS LIBERADAS",
        Of = "DE",
        Tribute = "Tributo a Bomberman",
        Coding = "Programação",
        SpriteContribution = "Contribuição de Sprites",
        PlaytestingFeedback = "Testes/Feedback",
        SoundsMusics = "Sons/Músicas",
        BaseOfTheGame = "Base do Jogo"
    };

    private static readonly WorldMapText EnglishWorldMap = new() { WorldPrefix = "WORLD " };
    private static readonly WorldMapText JapaneseWorldMap = new() { WorldPrefix = "ワールド " };
    private static readonly WorldMapText SpanishWorldMap = new() { WorldPrefix = "MUNDO " };
    private static readonly WorldMapText PortugueseBrWorldMap = new() { WorldPrefix = "MUNDO " };

    private static readonly BossRushMenuText EnglishBossRushMenu = new()
    {
        Title = "BOSS RUSH!",
        ChooseDifficulty = "CHOOSE YOUR DIFFICULTY",
        ClassicBosses = "Classic",
        HardBosses = "Hard",
        Target = "TARGET {0}",
        NewRecord = "NEW RECORD!",
        NightmareLocked = "UNLOCKED BY CLEARING HARD",
        HardBossesLocked = "CLEAR THE NORMAL GAME ON HARD"
    };

    private static readonly BossRushMenuText JapaneseBossRushMenu = new()
    {
        Title = "ボスラッシュ!",
        ChooseDifficulty = "難易度を選んでください",
        ClassicBosses = "クラシック",
        HardBosses = "ハード",
        Target = "目標 {0}",
        NewRecord = "新記録!",
        NightmareLocked = "ハードクリアで解放",
        HardBossesLocked = "ノーマルゲームをハードでクリアして解放"
    };

    private static readonly BossRushMenuText SpanishBossRushMenu = new()
    {
        Title = "¡CARRERA DE JEFES!",
        ChooseDifficulty = "ELIGE LA DIFICULTAD",
        ClassicBosses = "Clásico",
        HardBosses = "Difícil",
        Target = "META {0}",
        NewRecord = "¡NUEVO RÉCORD!",
        NightmareLocked = "SE DESBLOQUEA AL COMPLETAR DIFÍCIL",
        HardBossesLocked = "COMPLETA EL JUEGO NORMAL EN DIFÍCIL"
    };

    private static readonly BossRushMenuText PortugueseBrBossRushMenu = new()
    {
        Title = "CORRIDA DE CHEFES!",
        ChooseDifficulty = "ESCOLHA A DIFICULDADE",
        ClassicBosses = "Clássico",
        HardBosses = "Difícil",
        Target = "META {0}",
        NewRecord = "NOVO RECORDE!",
        NightmareLocked = "LIBERADO AO COMPLETAR NO DIFÍCIL",
        HardBossesLocked = "COMPLETE O JOGO NORMAL NO DIFÍCIL"
    };

    private static readonly BattleModeMenuText EnglishBattleModeMenu = new()
    {
        SingleOrTag = "SINGLE OR TAG?",
        BattleMode = "BATTLE MODE",
        SingleMatch = "Single Match",
        TagMatch = "Tag Match",
        PlayerSelect = "PLAYER SELECT",
        CharacterSelect = "CHARACTER SELECT",
        TeamMembers = "TEAM MEMBERS",
        RuleConfig = "RULE CONFIG",
        StageSelect = "STAGE SELECT",
        VariantSelect = "VARIANT SELECT",
        ArenaVariants = new[] { "ORIGINAL", "CENTER", "MAZE", "INNER START", "ALL ITEMS" },
        PowerZoneVariants = new[] { "ORIGINAL", "FORTRESS", "PINBALL", "BARRAGE", "CROSSROADS" },
        VolcanoVariants = new[] { "ORIGINAL", "RIDGE", "TWIN PEAKS", "FAULT LINE", "RING OF FIRE" },
        ReefVariants = new[] { "ORIGINAL", "WHIRLPOOLS", "GEYSER FIELD", "CROSSCURRENTS", "CORAL REEF" },
        ElectricVariants = new[] { "ORIGINAL", "CIRCUIT", "DYNAMO", "MINEFIELD", "HIGH VOLTAGE" },
        IceVariants = new[] { "ORIGINAL", "THIN ICE", "IGLOO VILLAGE", "PENGUIN PATROL", "FROZEN LAKE" },
        CastleVariants = new[] { "ORIGINAL", "BIG BALLOONS", "HAUNTED HALL", "ROYAL GUARD", "CIRCUS" },
        PyramidVariants = new[] { "ORIGINAL", "CAROUSEL", "TWIN TOMBS", "SAND RIVER", "SINKHOLE" },
        BoilerVariants = new[] { "ORIGINAL", "TWIN FLUES", "ZIGZAG", "COUNTERFLOW", "CRUCIBLE" },
        TractorVariants = new[] { "ORIGINAL", "FURROWS", "ORCHARD", "HEDGES", "VALLEY" },
        MazeVariants = new[] { "ORIGINAL", "RINGS", "BARRIERS", "DIAMONDS", "CROSS" },
        GrateVariants = new[] { "ORIGINAL", "SHUTTERS", "TWIN WALLS", "BASTION", "FIRE CROSS" },
        MagnetVariants = new[] { "ORIGINAL", "VORTEX", "FURNACE", "CROSSFIRE", "CHAIN REACTION" },
        BlackoutVariants = new[] { "ORIGINAL", "POLES", "TRIANGLE", "ORBIT", "CONSTELLATION" },
        PortalRailVariants = new[] { "ORIGINAL", "WINGS", "FORK", "JUNCTION", "TWIN SWITCH" },
        MinecartVariants = new[] { "ORIGINAL", "SLALOM", "CASCADE", "SPIRAL", "CROWN" },
        WetlandsVariants = new[] { "ORIGINAL", "ISLETS", "RAPIDS", "MANGROVE", "LAGOON" },
        PortalZoneVariants = new[] { "ORIGINAL", "JUNCTION", "SIDELINES", "ORBIT", "PRISM" },
        ArrowZoneVariants = new[] { "ORIGINAL", "PINBALL", "CROSSFIRE", "MIRRORS", "ROULETTE" },
        ConveyorZoneVariants = new[] { "ORIGINAL", "TWIN ENGINES", "CHICANE", "EXPRESS", "WINDMILL" },
        SpringZoneVariants = new[] { "ORIGINAL", "DIAMOND", "TWIN RINGS", "SLALOM", "STARLIGHT" },
        PowderZoneVariants = new[] { "ORIGINAL", "CROSS", "HOURGLASS", "ZIGZAG", "CASTLE" },
        BombZoneVariants = new[] { "ORIGINAL", "TURBINE", "BUNKERS", "TWIN RUNWAYS", "BULLSEYE" },
        SpecificSettings = "SPECIFIC SETTINGS",
        SelectMusic = "SELECT MUSIC",
        SelectItems = "SELECT ITEMS",
        SelectHandicap = "SELECT HANDICAP",
        SelectLouies = "SELECT LOUIES",
        Items = "Items",
        Handicap = "Handicap",
        Louies = "Louies",
        Music = "Music",
        Start = "Start",
        ComputerLevel = "Computer Level",
        BattlesToWin = "Battles To Win",
        TimeLimit = "Time Limit",
        SuddenDeath = "Sudden Death",
        RevengeBomber = "Revenge Bomber",
        ShufflePlayers = "Shuffle",
        Domino = "Domino",
        ThrowRange = "Throw Range",
        Easy = "Easy",
        Normal = "Normal",
        Hard = "Hard",
        Man = "MAN",
        Com = "COM",
        TeamRed = "Red",
        TeamBlue = "Blue",
        TeamGreen = "Green",
        SkinSelectHints = "←→↑↓: Choose\nA/Start: Select\nC: Random\nB: Back\nL/R: Change Color",
        ChooseChangeBack = "←→↑↓: Choose\nA/C: Change Number\nB: Back\nL/R: Restore ALL to Default",
        RestoreItemsDefaultsQuestion = "RESTORE ALL ITEMS TO DEFAULT VALUES?",
        RestoreLouiesDefaultsQuestion = "RESTORE ALL LOUIES TO DEFAULT VALUES?",
        RestoreHandicapDefaultsQuestion = "RESTORE ALL HANDICAPS TO DEFAULT VALUES?",
        Yes = "YES",
        No = "NO"
    };

    private static readonly BattleModeMenuText JapaneseBattleModeMenu = new()
    {
        SingleOrTag = "シングルかタッグか?",
        BattleMode = "バトルモード",
        SingleMatch = "シングルマッチ",
        TagMatch = "タッグマッチ",
        PlayerSelect = "プレイヤー選択",
        CharacterSelect = "キャラ選択",
        TeamMembers = "チームメンバー",
        RuleConfig = "ルール設定",
        StageSelect = "ステージ選択",
        VariantSelect = "バリエーション選択",
        ArenaVariants = new[] { "オリジナル", "中央", "迷路", "内側", "全てアイテム" },
        PowerZoneVariants = new[] { "オリジナル", "要塞", "ピンボール", "集中砲火", "交差ゲート" },
        VolcanoVariants = new[] { "オリジナル", "尾根", "双子山", "断層", "火の輪" },
        ReefVariants = new[] { "オリジナル", "うずしお", "間欠泉", "潮の道", "サンゴ礁" },
        ElectricVariants = new[] { "オリジナル", "回路", "発電機", "地雷原", "高電圧" },
        IceVariants = new[] { "オリジナル", "薄氷", "イグルー村", "ペンギン隊", "氷の湖" },
        CastleVariants = new[] { "オリジナル", "ビッグバルーン", "幽霊の間", "王の衛兵", "サーカス" },
        PyramidVariants = new[] { "オリジナル", "回転木馬", "双子の墓", "砂の川", "流砂の穴" },
        BoilerVariants = new[] { "オリジナル", "双子の炉", "ジグザグ", "逆流", "るつぼ" },
        TractorVariants = new[] { "オリジナル", "うね", "果樹園", "生け垣", "谷" },
        MazeVariants = new[] { "オリジナル", "リング", "バリケード", "ひし形", "十字" },
        GrateVariants = new[] { "オリジナル", "シャッター", "二重壁", "砦", "炎の十字" },
        MagnetVariants = new[] { "オリジナル", "うずしお", "溶鉱炉", "十字砲火", "連鎖反応" },
        BlackoutVariants = new[] { "オリジナル", "両極", "三角形", "軌道", "星座" },
        PortalRailVariants = new[] { "オリジナル", "翼", "分岐", "交差点", "二重分岐" },
        MinecartVariants = new[] { "オリジナル", "スラローム", "滝", "らせん", "王冠" },
        WetlandsVariants = new[] { "オリジナル", "小島", "急流", "マングローブ", "入り江" },
        PortalZoneVariants = new[] { "オリジナル", "交差点", "サイドライン", "軌道", "プリズム" },
        ArrowZoneVariants = new[] { "オリジナル", "ピンボール", "十字砲火", "鏡", "ルーレット" },
        ConveyorZoneVariants = new[] { "オリジナル", "双発", "シケイン", "急行", "風車" },
        SpringZoneVariants = new[] { "オリジナル", "ダイヤ", "二重リング", "スラローム", "星座" },
        PowderZoneVariants = new[] { "オリジナル", "十字", "砂時計", "ジグザグ", "城" },
        BombZoneVariants = new[] { "オリジナル", "タービン", "トーチカ", "滑走路", "まと" },
        SpecificSettings = "詳細設定",
        SelectMusic = "音楽選択",
        SelectItems = "アイテム選択",
        SelectHandicap = "ハンデ選択",
        SelectLouies = "ルーイ選択",
        Items = "アイテム",
        Handicap = "ハンデ",
        Louies = "ルーイ",
        Music = "音楽",
        Start = "スタート",
        ComputerLevel = "CPUレベル",
        BattlesToWin = "勝利数",
        TimeLimit = "制限時間",
        SuddenDeath = "サドンデス",
        RevengeBomber = "リベンジボンバー",
        ShufflePlayers = "シャッフル",
        Domino = "ドミノ",
        ThrowRange = "投げる距離",
        Easy = "イージー",
        Normal = "ノーマル",
        Hard = "ハード",
        Man = "人間",
        Com = "CPU",
        SkinSelectHints = "←→↑↓: 選択\nA/Start: 決定\nC: ランダム\nB: 戻る\nL/R: 色を変更",
        TeamRed = "赤",
        TeamBlue = "青",
        TeamGreen = "緑",
        ChooseChangeBack = "←→↑↓: 選択\nA/C: 数を変更\nB: 戻る\nL/R: すべて初期設定に戻す",
        RestoreItemsDefaultsQuestion = "すべてのアイテムを初期設定に戻しますか?",
        RestoreLouiesDefaultsQuestion = "すべてのルーイを初期設定に戻しますか?",
        RestoreHandicapDefaultsQuestion = "すべてのハンデを初期設定に戻しますか?",
        Yes = "はい",
        No = "いいえ"
    };

    private static readonly BattleModeMenuText SpanishBattleModeMenu = new()
    {
        SingleOrTag = "¿INDIVIDUAL O EQUIPOS?",
        BattleMode = "MODO BATALLA",
        SingleMatch = "Combate Individual",
        TagMatch = "Combate por Equipos",
        PlayerSelect = "SELECCIÓN DE JUGADOR",
        CharacterSelect = "SELECCIÓN DE PERSONAJE",
        TeamMembers = "MIEMBROS DEL EQUIPO",
        RuleConfig = "CONFIGURAR REGLAS",
        StageSelect = "SELECCIÓN DE FASE",
        VariantSelect = "SELECCIÓN DE VARIANTE",
        ArenaVariants = new[] { "ORIGINAL", "CENTRO", "LABERINTO", "INTERIOR", "SOLO OBJETOS" },
        PowerZoneVariants = new[] { "ORIGINAL", "FORTALEZA", "PINBALL", "BOMBARDEO", "CRUCE" },
        VolcanoVariants = new[] { "ORIGINAL", "CRESTA", "DOS PICOS", "FALLA", "ANILLO DE FUEGO" },
        ReefVariants = new[] { "ORIGINAL", "REMOLINOS", "GÉISERES", "CORRIENTES", "ARRECIFE" },
        ElectricVariants = new[] { "ORIGINAL", "CIRCUITO", "DÍNAMO", "CAMPO MINADO", "ALTA TENSIÓN" },
        IceVariants = new[] { "ORIGINAL", "HIELO FINO", "ALDEA DE IGLÚS", "PATRULLA PINGÜINO", "LAGO HELADO" },
        CastleVariants = new[] { "ORIGINAL", "GLOBOS GIGANTES", "SALÓN EMBRUJADO", "GUARDIA REAL", "CIRCO" },
        PyramidVariants = new[] { "ORIGINAL", "CARRUSEL", "TUMBAS GEMELAS", "RIO DE ARENA", "SUMIDERO" },
        BoilerVariants = new[] { "ORIGINAL", "GEMELAS", "ZIGZAG", "CONTRAFLUJO", "CRISOL" },
        TractorVariants = new[] { "ORIGINAL", "SURCOS", "HUERTO", "SETOS", "VALLE" },
        MazeVariants = new[] { "ORIGINAL", "ANILLOS", "BARRERAS", "ROMBOS", "CRUZ" },
        GrateVariants = new[] { "ORIGINAL", "PERSIANAS", "DOBLE MURO", "BASTIÓN", "CRUZ DE FUEGO" },
        MagnetVariants = new[] { "ORIGINAL", "VÓRTICE", "HORNO", "FUEGO CRUZADO", "REACCIÓN" },
        BlackoutVariants = new[] { "ORIGINAL", "POLOS", "TRIÁNGULO", "ÓRBITA", "CONSTELACIÓN" },
        PortalRailVariants = new[] { "ORIGINAL", "ALAS", "BIFURCACIÓN", "CRUCE", "DOBLE DESVÍO" },
        MinecartVariants = new[] { "ORIGINAL", "ZIGZAG", "CASCADA", "ESPIRAL", "CORONA" },
        WetlandsVariants = new[] { "ORIGINAL", "ISLOTES", "RÁPIDOS", "MANGLAR", "LAGUNA" },
        PortalZoneVariants = new[] { "ORIGINAL", "CRUCE", "LATERALES", "ÓRBITA", "PRISMA" },
        ArrowZoneVariants = new[] { "ORIGINAL", "PINBALL", "FUEGO CRUZADO", "ESPEJOS", "RULETA" },
        ConveyorZoneVariants = new[] { "ORIGINAL", "DOS MOTORES", "CHICANA", "EXPRESO", "MOLINO" },
        SpringZoneVariants = new[] { "ORIGINAL", "DIAMANTE", "DOS AROS", "ESLALON", "CONSTELACIÓN" },
        PowderZoneVariants = new[] { "ORIGINAL", "CRUZ", "RELOJ DE ARENA", "ZIGZAG", "CASTILLO" },
        BombZoneVariants = new[] { "ORIGINAL", "TURBINA", "BÚNKERES", "DOBLE PISTA", "DIANA" },
        SpecificSettings = "AJUSTES ESPECÍFICOS",
        SelectMusic = "SELECCIONAR MÚSICA",
        SelectItems = "SELECCIONAR OBJETOS",
        SelectHandicap = "SELECCIONAR VENTAJA",
        SelectLouies = "SELECCIONAR LOUIES",
        Items = "Objetos",
        Handicap = "Ventaja",
        Louies = "Louies",
        Music = "Música",
        Start = "Iniciar",
        ComputerLevel = "Nivel CPU",
        BattlesToWin = "Victorias Necesarias",
        TimeLimit = "Límite de Tiempo",
        SuddenDeath = "Muerte Súbita",
        RevengeBomber = "Bomber Vengador",
        ShufflePlayers = "Mezclar",
        Domino = "Dominó",
        ThrowRange = "Alcance de Lanzamiento",
        Easy = "Fácil",
        Normal = "Normal",
        Hard = "Difícil",
        Man = "JUG",
        Com = "CPU",
        SkinSelectHints = "←→↑↓: Elegir\nA/Start: Seleccionar\nC: Aleatorio\nB: Volver\nL/R: Cambiar color",
        TeamRed = "Rojo",
        TeamBlue = "Azul",
        TeamGreen = "Verde",
        ChooseChangeBack = "←→↑↓: Elegir\nA/C: Cambiar número\nB: Volver\nL/R: Restaurar TODO por defecto",
        RestoreItemsDefaultsQuestion = "¿RESTAURAR TODOS LOS OBJETOS A SUS VALORES POR DEFECTO?",
        RestoreLouiesDefaultsQuestion = "¿RESTAURAR TODOS LOS LOUIES A SUS VALORES POR DEFECTO?",
        RestoreHandicapDefaultsQuestion = "¿RESTAURAR TODAS LAS VENTAJAS A SUS VALORES POR DEFECTO?",
        Yes = "SÍ",
        No = "NO"
    };

    private static readonly BattleModeMenuText PortugueseBrBattleModeMenu = new()
    {
        SingleOrTag = "SOLO OU EM TIMES?",
        BattleMode = "MODO BATALHA",
        SingleMatch = "Partida Solo",
        TagMatch = "Partida em Times",
        PlayerSelect = "SELEÇÃO DE JOGADOR",
        CharacterSelect = "SELEÇÃO DE PERSONAGEM",
        TeamMembers = "MEMBROS DO TIME",
        RuleConfig = "CONFIGURAR REGRAS",
        StageSelect = "SELEÇÃO DE FASE",
        VariantSelect = "SELEÇÃO DE VARIANTE",
        ArenaVariants = new[] { "ORIGINAL", "CENTRO", "LABIRINTO", "INTERIOR", "SÓ ITENS" },
        PowerZoneVariants = new[] { "ORIGINAL", "FORTALEZA", "FLIPERAMA", "BOMBARDEIO", "CRUZAMENTO" },
        VolcanoVariants = new[] { "ORIGINAL", "CRISTA", "DOIS PICOS", "FALHA", "ANEL DE FOGO" },
        ReefVariants = new[] { "ORIGINAL", "REDEMOINHOS", "GÊISERES", "CORRENTEZAS", "RECIFE DE CORAL" },
        ElectricVariants = new[] { "ORIGINAL", "CIRCUITO", "DÍNAMO", "CAMPO MINADO", "ALTA TENSÃO" },
        IceVariants = new[] { "ORIGINAL", "GELO FINO", "VILA DE IGLUS", "PATRULHA PINGUIM", "LAGO CONGELADO" },
        CastleVariants = new[] { "ORIGINAL", "BALÕES GIGANTES", "SALÃO ASSOMBRADO", "GUARDA REAL", "CIRCO" },
        PyramidVariants = new[] { "ORIGINAL", "CARROSSEL", "TUMBAS GÊMEAS", "RIO DE AREIA", "SUMIDOURO" },
        BoilerVariants = new[] { "ORIGINAL", "GÊMEAS", "ZIGUE-ZAGUE", "CONTRAFLUXO", "CADINHO" },
        TractorVariants = new[] { "ORIGINAL", "SULCOS", "POMAR", "CERCAS", "VALE" },
        MazeVariants = new[] { "ORIGINAL", "ANÉIS", "BARREIRAS", "LOSANGOS", "CRUZ" },
        GrateVariants = new[] { "ORIGINAL", "PERSIANAS", "MURO DUPLO", "BASTIÃO", "CRUZ DE FOGO" },
        MagnetVariants = new[] { "ORIGINAL", "VÓRTICE", "FORNALHA", "FOGO CRUZADO", "REAÇÃO EM CADEIA" },
        BlackoutVariants = new[] { "ORIGINAL", "POLOS", "TRIÂNGULO", "ÓRBITA", "CONSTELAÇÃO" },
        PortalRailVariants = new[] { "ORIGINAL", "ASAS", "BIFURCAÇÃO", "ENTRONCAMENTO", "DESVIO DUPLO" },
        MinecartVariants = new[] { "ORIGINAL", "ZIGUE-ZAGUE", "CASCATA", "ESPIRAL", "COROA" },
        WetlandsVariants = new[] { "ORIGINAL", "ILHOTAS", "CORREDEIRAS", "MANGUE", "LAGOA" },
        PortalZoneVariants = new[] { "ORIGINAL", "ENTRONCAMENTO", "LATERAIS", "ÓRBITA", "PRISMA" },
        ArrowZoneVariants = new[] { "ORIGINAL", "PINBALL", "FOGO CRUZADO", "ESPELHOS", "ROLETA" },
        ConveyorZoneVariants = new[] { "ORIGINAL", "DOIS MOTORES", "CHICANE", "EXPRESSO", "MOINHO" },
        SpringZoneVariants = new[] { "ORIGINAL", "DIAMANTE", "DOIS AROS", "SLALOM", "CONSTELAÇÃO" },
        PowderZoneVariants = new[] { "ORIGINAL", "CRUZ", "AMPULHETA", "ZIGUE-ZAGUE", "CASTELO" },
        BombZoneVariants = new[] { "ORIGINAL", "TURBINA", "BUNKERS", "PISTA DUPLA", "ALVO" },
        SpecificSettings = "CONFIGURAÇÕES ESPECÍFICAS",
        SelectMusic = "SELECIONAR MÚSICA",
        SelectItems = "SELECIONAR ITENS",
        SelectHandicap = "SELECIONAR DESVANTAGENS",
        SelectLouies = "SELECIONAR LOUIES",
        Items = "Itens",
        Handicap = "Vantagens",
        Louies = "Louies",
        Music = "Música",
        Start = "Iniciar",
        ComputerLevel = "Nível do CPU",
        BattlesToWin = "Vitórias",
        TimeLimit = "Tempo Limite",
        SuddenDeath = "Morte Súbita",
        RevengeBomber = "Bomber Vingança",
        ShufflePlayers = "Embaralhar",
        Domino = "Dominó",
        ThrowRange = "Alcance de Arremesso",
        Easy = "Fácil",
        Normal = "Normal",
        Hard = "Difícil",
        Man = "JOG",
        Com = "CPU",
        SkinSelectHints = "←→↑↓: Escolher\nA/Start: Selecionar\nC: Aleatório\nB: Voltar\nL/R: Trocar cor",
        TeamRed = "Vermelho",
        TeamBlue = "Azul",
        TeamGreen = "Verde",
        ChooseChangeBack = "←→↑↓: Escolher\nA/C: Mudar número\nB: Voltar\nL/R: Restaurar TUDO para o padrão",
        RestoreItemsDefaultsQuestion = "RESTAURAR TODOS OS ITENS PARA OS VALORES PADRÃO?",
        RestoreLouiesDefaultsQuestion = "RESTAURAR TODOS OS LOUIES PARA OS VALORES PADRÃO?",
        RestoreHandicapDefaultsQuestion = "RESTAURAR TODAS AS VANTAGENS PARA OS VALORES PADRÃO?",
        Yes = "SIM",
        No = "NÃO"
    };

    private static readonly UnlockText EnglishUnlocks = new()
    {
        AchievementBossRush = "BOSS RUSH",
        AchievementBossRushNightmare = "BOSS RUSH NIGHTMARE",
        AchievementHardcore = "HARDCORE",
        AchievementBattleStage = "BATTLE STAGE {0}",
        AchievementGolden = "GOLDEN",
        HintCheatKode = "UNLOCKED BY A CHEAT \"KODE\"",
        HintStage16Hard = "CLEAR STAGE 1-6 ON HARD",
        HintClearNormalAny = "CLEAR NORMAL GAME ON ANY DIFFICULTY",
        HintClearNormalNormal = "CLEAR NORMAL GAME ON NORMAL DIFFICULTY",
        HintClearNormalHard = "CLEAR NORMAL GAME ON HARD DIFFICULTY",
        HintClearNormalHardcore = "CLEAR NORMAL GAME ON HARDCORE DIFFICULTY",
        HintClearBossRushEasy = "CLEAR BOSS RUSH ON EASY",
        HintEndlessRound30 = "WIN ROUND 30 OF THE ENDLESS MODE",
        HintClearBossRushNormal = "CLEAR BOSS RUSH ON NORMAL",
        HintClearBossRushHard = "CLEAR BOSS RUSH ON HARD",
        HintClearBossRushEasyUnder8 = "CLEAR BOSS RUSH ON EASY UNDER 8:00",
        HintClearBossRushNormalUnder8 = "CLEAR BOSS RUSH ON NORMAL UNDER 8:00",
        HintClearBossRushHardUnder10 = "CLEAR BOSS RUSH ON HARD UNDER 10:00",
        HintClearBossRushNightmare = "CLEAR BOSS RUSH ON NIGHTMARE",
        HintWinBattleStage10 = "WIN STAGE 10 IN BATTLE MODE",
        HintWinBattleStages7And9 = "WIN STAGES 7 AND 9 IN BATTLE MODE",
        HintWinAnyBattleStage = "WIN ANY STAGE IN BATTLE MODE",
        HintClearCampaignStage = "CLEAR STAGE {0} OF THE NORMAL GAME",
        HintWinBattleStages = "WIN {0} DIFFERENT STAGES IN BATTLE MODE",
        AchievementBossRushHard = "BOSS RUSH HARD BOSSES",
        RewardBossRushHard = "Hard Bosses in the Boss Rush",
        ToastBossRushHardTitle = "They Want a Rematch!",
        ToastBossRushHardSubtitle = "Hard Bosses Unlocked in the Boss Rush",
        HintUnlockAllOtherAchievements = "UNLOCK ALL OTHER ACHIEVEMENTS",
        RewardBossRush = "Boss Rush Mode",
        RewardBossRushNightmare = "Boss Rush Nightmare Difficulty",
        RewardHardcore = "Hardcore Difficulty",
        RewardBattleStage = "Battle Mode Stage {0}",
        RewardSkin = "{0} Bomber",
        ToastNewCharacter = "New Character",
        ToastSkinUnlocked = "{0} Unlocked",
        ToastBossRushTitle = "It’s Time To Duel!",
        ToastBossRushSubtitle = "Boss Rush Unlocked",
        ToastNightmareTitle = "Are You Good Enough?",
        ToastNightmareSubtitle = "Nightmare Difficulty Unlocked",
        ToastHardcoreTitle = "No More Second Chances",
        ToastHardcoreSubtitle = "Hardcore Difficulty Unlocked",
        ToastBattleStageTitle = "New Stage",
        ToastBattleStageSubtitle = "Battle Mode Stage {0} Unlocked"
    };

    private static readonly UnlockText JapaneseUnlocks = new()
    {
        AchievementBossRush = "ボスラッシュ",
        AchievementBossRushNightmare = "ボスラッシュ ナイトメア",
        AchievementHardcore = "ハードコア",
        AchievementBattleStage = "バトルステージ {0}",
        AchievementGolden = "ゴールデン",
        HintCheatKode = "チート「KODE」で解放",
        HintStage16Hard = "ハードでステージ1-6をクリア",
        HintClearNormalAny = "いずれかの難易度でノーマルゲームをクリア",
        HintClearNormalNormal = "ノーマル難易度でノーマルゲームをクリア",
        HintClearNormalHard = "ハード難易度でノーマルゲームをクリア",
        HintClearNormalHardcore = "ハードコア難易度でノーマルゲームをクリア",
        HintClearBossRushEasy = "イージーでボスラッシュをクリア",
        HintEndlessRound30 = "エンドレスモードのラウンド30をクリア",
        HintClearBossRushNormal = "ノーマルでボスラッシュをクリア",
        HintClearBossRushHard = "ハードでボスラッシュをクリア",
        HintClearBossRushEasyUnder8 = "イージーのボスラッシュを8:00以内にクリア",
        HintClearBossRushNormalUnder8 = "ノーマルのボスラッシュを8:00以内にクリア",
        HintClearBossRushHardUnder10 = "ハードのボスラッシュを10:00以内にクリア",
        HintClearBossRushNightmare = "ナイトメアでボスラッシュをクリア",
        HintWinBattleStage10 = "バトルモードのステージ10で勝利",
        HintWinBattleStages7And9 = "バトルモードのステージ7と9で勝利",
        HintWinAnyBattleStage = "バトルモードの任意のステージで勝利",
        HintClearCampaignStage = "ノーマルゲームのステージ{0}をクリア",
        HintWinBattleStages = "バトルモードで{0}種類のステージに勝利",
        AchievementBossRushHard = "ボスラッシュ ハードボス",
        RewardBossRushHard = "ボスラッシュのハードボス",
        ToastBossRushHardTitle = "ボスたちのリベンジ!",
        ToastBossRushHardSubtitle = "ボスラッシュのハードボス解放",
        HintUnlockAllOtherAchievements = "他の全実績を解放",
        RewardBossRush = "ボスラッシュモード",
        RewardBossRushNightmare = "ボスラッシュ ナイトメア難易度",
        RewardHardcore = "ハードコア難易度",
        RewardBattleStage = "バトルモード ステージ {0}",
        RewardSkin = "{0} ボンバー",
        ToastNewCharacter = "新キャラクター",
        ToastSkinUnlocked = "{0} 解放",
        ToastBossRushTitle = "決闘の時間だ!",
        ToastBossRushSubtitle = "ボスラッシュ解放",
        ToastNightmareTitle = "君にできるか?",
        ToastNightmareSubtitle = "ナイトメア難易度解放",
        ToastHardcoreTitle = "もう後戻りはできない",
        ToastHardcoreSubtitle = "ハードコア難易度解放",
        ToastBattleStageTitle = "新ステージ",
        ToastBattleStageSubtitle = "バトルモード ステージ {0} 解放"
    };

    private static readonly UnlockText SpanishUnlocks = new()
    {
        AchievementBossRush = "JEFE RUSH",
        AchievementBossRushNightmare = "JEFE RUSH PESADILLA",
        AchievementHardcore = "EXTREMO",
        AchievementBattleStage = "ESCENARIO BATALLA {0}",
        AchievementGolden = "DORADO",
        HintCheatKode = "DESBLOQUEADO CON EL TRUCO \"KODE\"",
        HintStage16Hard = "SUPERA LA FASE 1-6 EN DIFÍCIL",
        HintClearNormalAny = "COMPLETA EL JUEGO NORMAL EN CUALQUIER DIFICULTAD",
        HintClearNormalNormal = "COMPLETA EL JUEGO NORMAL EN NORMAL",
        HintClearNormalHard = "COMPLETA EL JUEGO NORMAL EN DIFÍCIL",
        HintClearNormalHardcore = "COMPLETA EL JUEGO NORMAL EN EXTREMO",
        HintClearBossRushEasy = "COMPLETA JEFE RUSH EN FÁCIL",
        HintEndlessRound30 = "GANA LA RONDA 30 DEL MODO INFINITO",
        HintClearBossRushNormal = "COMPLETA JEFE RUSH EN NORMAL",
        HintClearBossRushHard = "COMPLETA JEFE RUSH EN DIFÍCIL",
        HintClearBossRushEasyUnder8 = "COMPLETA JEFE RUSH FÁCIL EN MENOS DE 8:00",
        HintClearBossRushNormalUnder8 = "COMPLETA JEFE RUSH NORMAL EN MENOS DE 8:00",
        HintClearBossRushHardUnder10 = "COMPLETA JEFE RUSH DIFÍCIL EN MENOS DE 10:00",
        HintClearBossRushNightmare = "COMPLETA JEFE RUSH EN PESADILLA",
        HintWinBattleStage10 = "GANA EL ESCENARIO 10 EN MODO BATALLA",
        HintWinBattleStages7And9 = "GANA LOS ESCENARIOS 7 Y 9 EN MODO BATALLA",
        HintWinAnyBattleStage = "GANA CUALQUIER ESCENARIO EN MODO BATALLA",
        HintClearCampaignStage = "SUPERA LA FASE {0} DEL JUEGO NORMAL",
        HintWinBattleStages = "GANA {0} ESCENARIOS DIFERENTES EN MODO BATALLA",
        AchievementBossRushHard = "JEFE RUSH: JEFES DIFÍCILES",
        RewardBossRushHard = "Jefes difíciles en Jefe Rush",
        ToastBossRushHardTitle = "¡Quieren la revancha!",
        ToastBossRushHardSubtitle = "Jefes difíciles liberados en Jefe Rush",
        HintUnlockAllOtherAchievements = "DESBLOQUEA TODOS LOS DEMÁS LOGROS",
        RewardBossRush = "Modo Jefe Rush",
        RewardBossRushNightmare = "Dificultad Pesadilla de Jefe Rush",
        RewardHardcore = "Dificultad Extrema",
        RewardBattleStage = "Escenario {0} de Modo Batalla",
        RewardSkin = "Bomber {0}",
        ToastNewCharacter = "Nuevo personaje",
        ToastSkinUnlocked = "{0} desbloqueado",
        ToastBossRushTitle = "¡Hora del duelo!",
        ToastBossRushSubtitle = "Jefe Rush desbloqueado",
        ToastNightmareTitle = "¿Eres lo bastante bueno?",
        ToastNightmareSubtitle = "Dificultad Pesadilla desbloqueada",
        ToastHardcoreTitle = "No hay segundas oportunidades",
        ToastHardcoreSubtitle = "Dificultad Extrema desbloqueada",
        ToastBattleStageTitle = "Nuevo escenario",
        ToastBattleStageSubtitle = "Escenario {0} de Modo Batalla desbloqueado"
    };

    private static readonly UnlockText PortugueseBrUnlocks = new()
    {
        AchievementBossRush = "CORRIDA DE CHEFES",
        AchievementBossRushNightmare = "CORRIDA DE CHEFES PESADELO",
        AchievementHardcore = "EXTREMO",
        AchievementBattleStage = "ESTÁGIO BATALHA {0}",
        AchievementGolden = "DOURADO",
        HintCheatKode = "LIBERADO POR UM \"KODIGO\"",
        HintStage16Hard = "PASSE DA FASE 1-6 NO DIFÍCIL",
        HintClearNormalAny = "COMPLETE O JOGO NORMAL EM QUALQUER DIFICULDADE",
        HintClearNormalNormal = "COMPLETE O JOGO NORMAL NO NORMAL",
        HintClearNormalHard = "COMPLETE O JOGO NORMAL NO DIFÍCIL",
        HintClearNormalHardcore = "COMPLETE O JOGO NORMAL NO EXTREMO",
        HintClearBossRushEasy = "COMPLETE A CORRIDA DE CHEFES NO FÁCIL",
        HintEndlessRound30 = "VENÇA A RODADA 30 DO MODO INFINITO",
        HintClearBossRushNormal = "COMPLETE A CORRIDA DE CHEFES NO NORMAL",
        HintClearBossRushHard = "COMPLETE A CORRIDA DE CHEFES NO DIFÍCIL",
        HintClearBossRushEasyUnder8 = "COMPLETE A CORRIDA DE CHEFES FÁCIL EM MENOS DE 8:00",
        HintClearBossRushNormalUnder8 = "COMPLETE A CORRIDA DE CHEFES NORMAL EM MENOS DE 8:00",
        HintClearBossRushHardUnder10 = "COMPLETE A CORRIDA DE CHEFES DIFÍCIL EM MENOS DE 10:00",
        HintClearBossRushNightmare = "COMPLETE A CORRIDA DE CHEFES NO PESADELO",
        HintWinBattleStage10 = "VENÇA O ESTÁGIO 10 NO MODO BATALHA",
        HintWinBattleStages7And9 = "VENÇA OS ESTÁGIOS 7 E 9 NO MODO BATALHA",
        HintWinAnyBattleStage = "VENÇA QUALQUER ESTÁGIO NO MODO BATALHA",
        HintClearCampaignStage = "PASSE DA FASE {0} DO JOGO NORMAL",
        HintWinBattleStages = "VENÇA {0} ESTÁGIOS DIFERENTES NO MODO BATALHA",
        AchievementBossRushHard = "CORRIDA DE CHEFES: DIFÍCEIS",
        RewardBossRushHard = "Chefes do Difícil na Corrida de Chefes",
        ToastBossRushHardTitle = "Eles querem revanche!",
        ToastBossRushHardSubtitle = "Chefes do Difícil na Corrida de Chefes",
        HintUnlockAllOtherAchievements = "LIBERE TODAS AS OUTRAS CONQUISTAS",
        RewardBossRush = "Modo Corrida de Chefes",
        RewardBossRushNightmare = "Dificuldade Pesadelo da Corrida de Chefes",
        RewardHardcore = "Dificuldade Extremo",
        RewardBattleStage = "Estágio {0} do Modo Batalha",
        RewardSkin = "Bomber {0}",
        ToastNewCharacter = "Novo personagem",
        ToastSkinUnlocked = "{0} liberado",
        ToastBossRushTitle = "Hora do duelo!",
        ToastBossRushSubtitle = "Corrida de Chefes liberada",
        ToastNightmareTitle = "Você é bom o bastante?",
        ToastNightmareSubtitle = "Dificuldade Pesadelo liberada",
        ToastHardcoreTitle = "Sem segundas chances",
        ToastHardcoreSubtitle = "Dificuldade Extremo liberada",
        ToastBattleStageTitle = "Novo estágio",
        ToastBattleStageSubtitle = "Estágio {0} do Modo Batalha liberado"
    };
}

public sealed class TitleScreenText
{
    public string GameModes;
    public string Achievements;
    public string Options;
    public string Exit;
    public string NormalGame;
    public string BossRush;
    public string BattleMode;
    public string Controls;
    public string Language;
    public string Sound;
    public string Video;
    public string TouchButtons;
    public string ResetSave;
    public string Player1;
    public string Player2;
    public string Player3;
    public string Player4;
    public string Fullscreen;
    public string WindowSize;
    public string DisplayMode;
    public string VideoBackground;
    public string ScreenFilter;
    public string FilterIntensity;
    public string[] ScreenFilters;
    public string BackgroundImage;
    public string[] DisplayModes;
    public string[] VideoBackgrounds;
    public string MusicVolume;
    public string SfxVolume;
    public string Voices;
    public string On;
    public string Off;
    public string ResetWarning;
    public string ResetNormalSaves;
    public string ResetUnlocks;
    public string ResetBossRushRecords;
    public string ResetControls;
    public string ResetAchievementsLanguage;
    public string ResetPermanent;
    public string ResetFailed;
    public string Cancel;
    public string PushStart;
    public string BossRushLocked;
    public string SaveDataErased;
}

public sealed class ControlsMenuText
{
    public string Title;
    public string ChoosePlayer;
    public string Player;
    public string On;
    public string Off;
    public string Yes;
    public string No;
    public string MapControls;
    public string TogglePlayer;
    public string RestoreDefaultKeys;
    public string Return;
    public string Confirm;
    public string Cancel;
    public string RestoreDefaultKeysQuestion;
    public string ConfiguringPlayer;
    public string PressControlsYouWant;
    public string ToUseForThisPlayer;
    public string PressAnyKeyOrButton;
    public string ToStartMapping;
    public string EscBToCancel;
    public string EscToCancel;
    public string HoldBToCancel;
    public string ChooseButtonFor;
    public string ConfirmPlaceBomb;
    public string ReturnExplodeControlBomb;
    public string Abilities;
    public string Pause;
    public string Directional;
    public string Emote;
    public string Dismount;
    public string StopKickedBombs;
    public string Riding;
    public string PlayerActivationUnavailable;
    public string KeyAlreadyInUse;
    public string PleasePressAnotherKey;
    public string MoveUp;
    public string MoveDown;
    public string MoveLeft;
    public string MoveRight;
    public string Start;
    public string Select;
    public string ActionA;
    public string ActionB;
    public string ActionC;
    public string ActionL;
    public string ActionR;
}

public sealed class CommonMenuText
{
    public string Yes;
    public string No;
    public string On;
    public string Off;
    public string Normal;
    public string Hard;
    public string Hardcore;
    public string Easy;
    public string Nightmare;
    public string Infinite;
    public string Random;
    public string Min;
    public string Max;
    public string Stage;
    public string BattleStage;
    public string Locked;
    public string Obtained;
    public string Unlocked;
    public string Unlocks;
}

public sealed class PauseMenuText
{
    public string Stage;
    public string Pause;
    public string Resume;
    public string RestartRound;
    public string ReturnToBossRush;
    public string ReturnToWorldMap;
    public string ReturnToTitle;
    public string ReturnToStageSelect;
    public string ReturnToWorldMapQuestion;
    public string ReturnToBossRushQuestion;
    public string ReturnToTitleQuestion;
    public string RestartRoundQuestion;
    public string ReturnToStageSelectQuestion;
}

public sealed class SaveFileMenuText
{
    public string MainPrompt;
    public string NewGamePrompt;
    public string DifficultyPrompt;
    public string ContinuePrompt;
    public string DeletePrompt;
    public string SlotLabelPrefix;
    public string EmptySlot;
    public string NewGame;
    public string Continue;
    public string DeleteFile;
    public string NoEmptySlot;
    public string NoSaveData;
    public string HardcoreLocked;
    public string EasyHint;
    public string NormalHint;
    public string HardHint;
    public string HardcoreHint;
}

public sealed class AchievementMenuText
{
    public string Title;
    public string Progress;
    public string DetailState;
    public string RewardLine;
}

public sealed class CreditsText
{
    public string DemoComplete;
    public string OpenSourceProject;
    public string PressStart;
    public string ReturnToTitle;
    public string StageCompletion;
    public string AchievementsUnlocked;
    public string Of;
    public string Tribute;
    public string Coding;
    public string SpriteContribution;
    public string PlaytestingFeedback;
    public string SoundsMusics;
    public string BaseOfTheGame;
}

public sealed class WorldMapText
{
    public string WorldPrefix;
}

public sealed class BossRushMenuText
{
    public string Title;
    public string ChooseDifficulty;
    public string ClassicBosses;
    public string HardBosses;
    public string Target;
    public string NewRecord;
    public string NightmareLocked;
    public string HardBossesLocked;
}

public sealed class BattleModeMenuText
{
    public string BattleMode;
    public string SingleOrTag;
    public string SingleMatch;
    public string TagMatch;
    public string PlayerSelect;
    public string CharacterSelect;
    public string TeamMembers;
    public string RuleConfig;
    public string StageSelect;
    public string VariantSelect;
    public string[] ArenaVariants;
    public string[] BombZoneVariants;
    public string[] PowderZoneVariants;
    public string[] SpringZoneVariants;
    public string[] ConveyorZoneVariants;
    public string[] ArrowZoneVariants;
    public string[] PowerZoneVariants;
    public string[] VolcanoVariants;
    public string[] ReefVariants;
    public string[] PyramidVariants;
    public string[] IceVariants;
    public string[] CastleVariants;
    public string[] ElectricVariants;
    public string[] BoilerVariants;
    public string[] TractorVariants;
    public string[] MazeVariants;
    public string[] GrateVariants;
    public string[] MagnetVariants;
    public string[] BlackoutVariants;
    public string[] PortalRailVariants;
    public string[] MinecartVariants;
    public string[] WetlandsVariants;
    public string[] PortalZoneVariants;
    public string SpecificSettings;
    public string SelectMusic;
    public string SelectItems;
    public string SelectHandicap;
    public string SelectLouies;
    public string Items;
    public string Handicap;
    public string Louies;
    public string Music;
    public string Start;
    public string ComputerLevel;
    public string BattlesToWin;
    public string TimeLimit;
    public string SuddenDeath;
    public string RevengeBomber;
    public string ShufflePlayers;
    public string Domino;
    public string ThrowRange;
    public string Easy;
    public string Normal;
    public string Hard;
    public string Man;
    public string Com;
    public string TeamRed;
    public string TeamBlue;
    public string TeamGreen;
    public string ChooseChangeBack;
    public string SkinSelectHints;
    public string RestoreItemsDefaultsQuestion;
    public string RestoreLouiesDefaultsQuestion;
    public string RestoreHandicapDefaultsQuestion;
    public string Yes;
    public string No;
}

public sealed class UnlockText
{
    public string AchievementBossRush;
    public string AchievementBossRushNightmare;
    public string AchievementHardcore;
    public string AchievementBattleStage;
    public string AchievementGolden;
    public string HintCheatKode;
    public string HintStage16Hard;
    public string HintClearNormalAny;
    public string HintClearNormalNormal;
    public string HintClearNormalHard;
    public string HintClearNormalHardcore;
    public string HintClearBossRushEasy;
    public string HintEndlessRound30;
    public string HintClearBossRushNormal;
    public string HintClearBossRushHard;
    public string HintClearBossRushEasyUnder8;
    public string HintClearBossRushNormalUnder8;
    public string HintClearBossRushHardUnder10;
    public string HintClearBossRushNightmare;
    public string HintWinBattleStage10;
    public string HintWinBattleStages7And9;
    public string HintWinAnyBattleStage;
    public string HintClearCampaignStage;
    public string HintWinBattleStages;
    public string AchievementBossRushHard;
    public string RewardBossRushHard;
    public string ToastBossRushHardTitle;
    public string ToastBossRushHardSubtitle;
    public string HintUnlockAllOtherAchievements;
    public string RewardBossRush;
    public string RewardBossRushNightmare;
    public string RewardHardcore;
    public string RewardBattleStage;
    public string RewardSkin;
    public string ToastNewCharacter;
    public string ToastSkinUnlocked;
    public string ToastBossRushTitle;
    public string ToastBossRushSubtitle;
    public string ToastNightmareTitle;
    public string ToastNightmareSubtitle;
    public string ToastHardcoreTitle;
    public string ToastHardcoreSubtitle;
    public string ToastBattleStageTitle;
    public string ToastBattleStageSubtitle;
}
