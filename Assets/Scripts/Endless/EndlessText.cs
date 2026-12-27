using System.Collections.Generic;

// The words of the endless mode in English, Portuguese, Spanish and Japanese.
public static class EndlessText
{
    static readonly Dictionary<string, (string en, string pt, string es, string ja)> all = new()
    {
        ["Title"] = ("ENDLESS", "INFINITO", "INFINITO", "エンドレス"),
        ["About"] = ("Rounds that never end. How far can you get?", "Rodadas sem fim. Até onde você chega?", "Rondas sin fin. ¿Hasta dónde llegas?", "おわりの ない ラウンド。どこまで いける?"),
        ["Play"] = ("PLAY", "JOGAR", "JUGAR", "スタート"),
        ["Players"] = ("PLAYERS: {0}", "JOGADORES: {0}", "JUGADORES: {0}", "プレイヤー: {0}"),
        ["Solo"] = ("SOLO RECORD", "RECORDE SOLO", "RÉCORD SOLO", "ソロ きろく"),
        ["Team"] = ("TEAM RECORD", "RECORDE EM GRUPO", "RÉCORD EN GRUPO", "チーム きろく"),
        ["Rounds"] = ("{0} ROUNDS", "{0} RODADAS", "{0} RONDAS", "{0} ラウンド"),
        ["Runs"] = ("GAMES PLAYED", "PARTIDAS JOGADAS", "PARTIDAS JUGADAS", "プレイ かいすう"),
        ["Kills"] = ("ENEMIES DEFEATED", "INIMIGOS DERROTADOS", "ENEMIGOS DERROTADOS", "たおした てき"),
        ["Round"] = ("ROUND {0}", "RODADA {0}", "RONDA {0}", "ラウンド {0}"),
        ["Record"] = ("RECORD {0}", "RECORDE {0}", "RÉCORD {0}", "きろく {0}"),
        ["Boss"] = ("RIVAL: {0}!", "RIVAL: {0}!", "¡RIVAL: {0}!", "ライバル: {0}!"),
        ["Clear"] = ("ROUND CLEAR!", "RODADA VENCIDA!", "¡RONDA SUPERADA!", "ラウンド クリア!"),
        ["Exit"] = ("Portal open: leave when you want", "Portal aberto: saia quando quiser", "Portal abierto: sal cuando quieras", "ポータルが ひらいた。すきな ときに でよう"),
        ["Passed"] = ("NEW RECORD!", "NOVO RECORDE!", "¡NUEVO RÉCORD!", "しんきろく!"),
        ["Over"] = ("GAME OVER", "FIM DE JOGO", "FIN DEL JUEGO", "ゲームオーバー"),
        ["Reached"] = ("ROUNDS CLEARED", "RODADAS VENCIDAS", "RONDAS SUPERADAS", "クリアした ラウンド"),
        ["Time"] = ("TIME", "TEMPO", "TIEMPO", "タイム"),
        ["Again"] = ("PLAY AGAIN", "JOGAR DE NOVO", "JUGAR DE NUEVO", "もういちど"),
        ["Leave"] = ("LEAVE", "SAIR", "SALIR", "やめる"),
        ["Waiting"] = ("The host of the room is choosing...", "O dono da sala está escolhendo...", "El anfitrión está eligiendo...", "ホストが えらんでいます..."),
        ["LeaveRun"] = ("END THE GAME", "ENCERRAR PARTIDA", "TERMINAR PARTIDA", "ゲームを おわる"),
        ["LeaveRunAsk"] = ("End this game?", "Encerrar esta partida?", "¿Terminar esta partida?", "この ゲームを おわりますか?"),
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
