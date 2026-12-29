using System.Collections.Generic;

// The words of the endless mode in English, Portuguese, Spanish and Japanese.
public static class EndlessText
{
    static readonly Dictionary<string, (string en, string pt, string es, string ja)> all = new()
    {
        ["Title"] = ("ENDLESS", "INFINITO", "INFINITO", "エンドレス"),
        ["About"] = ("Rounds that never end. How far can you get?", "Rodadas sem fim. Até onde você chega?", "Rondas sin fin. ¿Hasta dónde llegas?", "おわりの ない ラウンド。どこまで いける?"),
        ["Play"] = ("PLAY", "JOGAR", "JUGAR", "スタート"),
        ["Continue"] = ("CONTINUE", "CONTINUAR", "CONTINUAR", "つづきから"),
        ["NewGame"] = ("NEW GAME", "NOVA PARTIDA", "NUEVA PARTIDA", "あたらしく はじめる"),
        ["KeptRun"] = ("SAVED GAME", "PARTIDA SALVA", "PARTIDA GUARDADA", "セーブした ゲーム"),
        ["LoseKept"] = ("The saved game will be lost. Its result stays in your record.", "A partida salva será perdida. O resultado dela fica no seu recorde.", "La partida guardada se perderá. Su resultado queda en tu récord.", "セーブした ゲームは なくなります。けっかは きろくに のこります。"),
        ["Back"] = ("BACK", "VOLTAR", "VOLVER", "もどる"),
        ["Players"] = ("PLAYERS: {0}", "JOGADORES: {0}", "JUGADORES: {0}", "プレイヤー: {0}"),
        ["Easy"] = ("MODE: EASY", "MODO: FÁCIL", "MODO: FÁCIL", "モード: かんたん"),
        ["Normal"] = ("MODE: NORMAL", "MODO: NORMAL", "MODO: NORMAL", "モード: ふつう"),
        ["EasyText"] = ("Who falls comes back in the next round.", "Quem cair volta na próxima rodada.", "Quien caiga vuelve en la próxima ronda.", "たおれても つぎの ラウンドで もどる。"),
        ["NormalText"] = ("Who falls only comes back after a rival.", "Quem cair só volta depois de um rival.", "Quien caiga solo vuelve tras un rival.", "たおれたら ライバルを たおすまで もどれない。"),
        ["LeaveRoom"] = ("LEAVE ROOM", "SAIR DA SALA", "SALIR DE LA SALA", "ルームを でる"),
        ["LeaveRoomAsk"] = ("Leave this online room?", "Sair desta sala online?", "¿Salir de esta sala en línea?", "この ルームを でますか?"),
        ["Solo"] = ("SOLO RECORD", "RECORDE SOLO", "RÉCORD SOLO", "ソロ きろく"),
        ["Team"] = ("TEAM RECORD", "RECORDE EM GRUPO", "RÉCORD EN GRUPO", "チーム きろく"),
        ["Rounds"] = ("{0} ROUNDS", "{0} RODADAS", "{0} RONDAS", "{0} ラウンド"),
        ["Runs"] = ("GAMES PLAYED", "PARTIDAS JOGADAS", "PARTIDAS JUGADAS", "プレイ かいすう"),
        ["Kills"] = ("ENEMIES DEFEATED", "INIMIGOS DERROTADOS", "ENEMIGOS DERROTADOS", "たおした てき"),
        ["Round"] = ("ROUND {0}", "RODADA {0}", "RONDA {0}", "ラウンド {0}"),
        ["Record"] = ("RECORD {0}", "RECORDE {0}", "RÉCORD {0}", "きろく {0}"),
        ["Boss"] = ("RIVAL: {0}!", "RIVAL: {0}!", "¡RIVAL: {0}!", "ライバル: {0}!"),
        ["Passed"] = ("NEW RECORD!", "NOVO RECORDE!", "¡NUEVO RÉCORD!", "しんきろく!"),
        ["Over"] = ("GAME OVER", "FIM DE JOGO", "FIN DEL JUEGO", "ゲームオーバー"),
        ["Reached"] = ("ROUNDS CLEARED", "RODADAS VENCIDAS", "RONDAS SUPERADAS", "クリアした ラウンド"),
        ["Time"] = ("TIME", "TEMPO", "TIEMPO", "タイム"),
        ["Again"] = ("PLAY AGAIN", "JOGAR DE NOVO", "JUGAR DE NUEVO", "もういちど"),
        ["Leave"] = ("LEAVE", "SAIR", "SALIR", "やめる"),
        ["Waiting"] = ("The host of the room is choosing...", "O dono da sala está escolhendo...", "El anfitrión está eligiendo...", "ホストが えらんでいます..."),
        ["Song"] = ("MUSIC: {0}", "MÚSICA: {0}", "MÚSICA: {0}", "おんがく: {0}"),
        ["Song0"] = ("AUTOMATIC", "AUTOMÁTICA", "AUTOMÁTICA", "オート"),
        ["Song1"] = ("NEON RUN", "CORRIDA NEON", "CARRERA NEÓN", "ネオンラン"),
        ["Song2"] = ("NIGHT TIDE", "MARÉ DA NOITE", "MAREA NOCTURNA", "よるの しお"),
        ["Song3"] = ("DUST CARAVAN", "CARAVANA DE PÓ", "CARAVANA DE POLVO", "すなの キャラバン"),
        ["Song4"] = ("CLOCKWORK", "ENGRENAGENS", "ENGRANAJES", "はぐるま"),
        ["Song5"] = ("RIVAL", "RIVAL", "RIVAL", "ライバル"),
        ["LeaveRun"] = ("SAVE AND LEAVE", "SALVAR E SAIR", "GUARDAR Y SALIR", "セーブして やめる"),
        ["LeaveRunAsk"] = ("SAVE AND LEAVE?", "SALVAR E SAIR?", "¿GUARDAR Y SALIR?", "セーブして やめますか？"),
    };

    public static IEnumerable<string> Keys => all.Keys;

    public static string Get(string key) => Get(key, SaveSystem.GetLanguage());
    public static string Get(string key, object value) => string.Format(Get(key), value);
    public static string Get(string key, GameLanguage language)
    {
        var text = all[key];
        return language switch { GameLanguage.PortugueseBr => text.pt, GameLanguage.Spanish => text.es, GameLanguage.Japanese => text.ja, _ => text.en };
    }
}
