using System.Collections.Generic;

// Everything the roguelike mode says, in the four languages of the game. Items speak through content.json.
public static class RogueText
{
    public static string Get(string key) => Get(key, SaveSystem.GetLanguage());

    public static string Get(string key, GameLanguage language)
    {
        if (!texts.TryGetValue(key, out var text)) return key;
        return language switch
        {
            GameLanguage.PortugueseBr => text.pt, GameLanguage.Spanish => text.es, GameLanguage.Japanese => text.ja, _ => text.en
        };
    }

    public static string Get(string key, params object[] values) => string.Format(Get(key), values);
    public static IEnumerable<string> Keys => texts.Keys;

    // How many times something counts: 2x, 2,5x.
    public static string Times(float value)
    {
        string number = value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        return (SaveSystem.GetLanguage() is GameLanguage.PortugueseBr or GameLanguage.Spanish ? number.Replace('.', ',') : number) + "x";
    }

    public static string World(int world) => Get("World" + world);
    public static string Bomb(RogueBombs.Kind kind) => Get("BombName", Get("Bomb" + kind));
    // Two whole names do not fit in one line.
    public static string Fused(RogueBombs.Kind one, RogueBombs.Kind two) => Get("BombName", Get("Bomb" + one) + " + " + Get("Bomb" + two));

    // "Beat 3 elites (1/3)"
    public static string Unlock(string unlock, RogueTally tally)
    {
        var (counter, goal) = RogueProfile.Goal(unlock);
        if (goal <= 0) return Get("Free");
        return Get("To_" + counter, goal) + $"  ({UnityEngine.Mathf.Min(goal, tally.Get(counter))}/{goal})";
    }

    public static string BombDetail(RogueBombs.Kind kind, int level, bool fused = false) => kind switch
    {
        RogueBombs.Kind.Power => Get("DetailPower", RogueBombs.PowerReach(level)),
        RogueBombs.Kind.Pierce => fused ? Get("DetailPierceFused") : Get("DetailPierce", RogueBombs.PierceBlocks(level)),
        RogueBombs.Kind.Control => Get("DetailControl", RogueBombs.ControlDelay(level).ToString("0.##")),
        RogueBombs.Kind.Rubber => Get(fused ? "DetailRubberFused" : "DetailRubber", UnityEngine.Mathf.RoundToInt(RogueBombs.RubberShare(level) * 100f)),
        RogueBombs.Kind.Magnet => Get("DetailMagnet", RogueBombs.MagnetReach(level)),
        RogueBombs.Kind.Cherry => Get("DetailCherry", RogueBombs.CherrySeconds(level).ToString("0.##")),
        _ => Get("DetailSearch", RogueBombs.SearchReach(level), RogueBombs.SearchTiles(level, fused).ToString("0.##"))
    };

    static readonly Dictionary<string, (string en, string pt, string es, string ja)> texts = new()
    {
        ["Title"] = ("ROGUELIKE", "ROGUELIKE", "ROGUELIKE", "ローグライク"),
        ["Play"] = ("START RUN", "INICIAR PARTIDA", "INICIAR PARTIDA", "スタート"),
        ["Again"] = ("PLAY AGAIN", "JOGAR DE NOVO", "JUGAR DE NUEVO", "もういちど"),
        ["Characters"] = ("CHARACTERS", "PERSONAGENS", "PERSONAJES", "キャラクター"),
        ["Workshop"] = ("WORKSHOP", "OFICINA", "TALLER", "こうぼう"),
        ["Collection"] = ("COLLECTION", "COLEÇÃO", "COLECCIÓN", "コレクション"),
        ["LookShelves"] = ("R: COLLECTION AND WORKSHOP", "R: COLEÇÃO E OFICINA", "R: COLECCIÓN Y TALLER", "R: コレクションと こうぼう"),
        ["NextRunOnly"] = ("ONLY FOR THE NEXT RUN", "SÓ PARA A PRÓXIMA PARTIDA", "SOLO PARA LA PRÓXIMA", "つぎの ランから"),
        ["WorkshopInRun"] = ("What this run began with. Sparks spent later count in the next run.", "O que valia no início desta partida. O que comprar depois só vale na próxima.", "Lo que valía al empezar esta partida. Lo que compres después vale en la próxima.", "この ランの はじめの こうぼう。あとで かった ものは つぎの ランから。"),
        ["InThisRun"] = ("In this run: {0}/{1}", "Nesta partida: {0}/{1}", "En esta partida: {0}/{1}", "この ラン: {0}/{1}"),
        ["NotInThisRun"] = ("Not in this run.", "Fora desta partida.", "No está en esta partida.", "この ランには ない。"),
        ["Relics"] = ("RELICS", "ARTEFATOS", "RELIQUIAS", "レリック"),
        ["Curses"] = ("CURSES", "MALDIÇÕES", "MALDICIONES", "のろい"),
        ["Fusions"] = ("FUSIONS", "FUSÕES", "FUSIONES", "ごうせい"),
        ["Records"] = ("RECORDS", "RECORDES", "RÉCORDS", "きろく"),
        ["Players"] = ("PLAYERS: {0}", "JOGADORES: {0}", "JUGADORES: {0}", "プレイヤー: {0}"),
        ["Player"] = ("PLAYER {0}", "JOGADOR {0}", "JUGADOR {0}", "プレイヤー{0}"),
        ["Back"] = ("BACK", "VOLTAR", "VOLVER", "もどる"),
        ["Leave"] = ("LEAVE", "SAIR", "SALIR", "やめる"),
        ["LeaveRoom"] = ("LEAVE ROOM", "SAIR DA SALA", "SALIR DE LA SALA", "ルームを でる"),
        ["LeaveRoomAsk"] = ("Leave this online room?", "Sair desta sala online?", "¿Salir de esta sala en línea?", "この ルームを でますか?"),
        ["LeaveRun"] = ("SAVE AND LEAVE", "SALVAR E SAIR", "GUARDAR Y SALIR", "セーブして やめる"),
        ["LeaveRunAsk"] = ("SAVE AND LEAVE?", "SALVAR E SAIR?", "¿GUARDAR Y SALIR?", "セーブして やめますか？"),
        ["Continue"] = ("CONTINUE", "CONTINUAR", "CONTINUAR", "つづきから"),
        ["NewRun"] = ("NEW RUN", "NOVA PARTIDA", "NUEVA PARTIDA", "はじめから"),
        ["KeptRun"] = ("SAVED RUN", "PARTIDA SALVA", "PARTIDA GUARDADA", "セーブした ラン"),
        ["KeptText"] = ("It goes on from the exact moment you left.", "Continua do momento exato em que parou.", "Sigue desde el momento exacto en que paraste.", "やめた ところから そのまま つづく。"),
        ["LoseKept"] = ("The saved run will be lost. What it earned stays with you.", "A partida salva será perdida. O que ela rendeu continua com você.", "La partida guardada se perderá. Lo que ganó sigue siendo tuyo.", "セーブした ランは きえます。かせいだ ひばなは のこります。"),
        ["AboutRelics"] = ("Unlocked ones appear as prizes in every run.", "Os desbloqueados aparecem como prêmio nas partidas.", "Los desbloqueados aparecen como premio en cada partida.", "かいほう すると ランの しょうひんに でる。"),
        ["AboutCurses"] = ("After worlds 1 and 2: one good and one bad effect.", "Depois dos mundos 1 e 2: um efeito bom e um ruim.", "Tras los mundos 1 y 2: un efecto bueno y uno malo.", "ワールド1と2の あと、よい こうかと わるい こうか。"),
        ["Fused"] = ("FUSED", "FUNDIDA", "FUSIÓN", "ごうせい"),
        ["World1"] = ("FOREST", "FLORESTA", "BOSQUE", "もり"),
        ["World2"] = ("FIRE", "FOGO", "FUEGO", "ほのお"),
        ["World3"] = ("ICE", "GELO", "HIELO", "こおり"),
        ["Room"] = ("ROOM {0}", "SALA {0}", "SALA {0}", "へや {0}"),
        ["Elite"] = ("ELITE", "ELITE", "ÉLITE", "エリート"),
        ["Boss"] = ("BOSS: {0}", "CHEFE: {0}", "JEFE: {0}", "ボス: {0}"),
        ["Lost"] = ("END OF THE RUN", "FIM DA PARTIDA", "FIN DE LA PARTIDA", "ランしゅうりょう"),
        ["Won"] = ("YOU DID IT!", "VOCÊ CONSEGUIU!", "¡LO LOGRASTE!", "クリア!"),
        ["Reached"] = ("Room {0} of {1}", "Sala {0} de {1}", "Sala {0} de {1}", "へや {0}/{1}"),
        ["Record"] = ("NEW RECORD!", "NOVO RECORDE!", "¡NUEVO RÉCORD!", "しんきろく!"),
        ["Best"] = ("Best: {0}", "Melhor: {0}", "Mejor: {0}", "ベスト: {0}"),
        ["Kills"] = ("Enemies {0}", "Inimigos {0}", "Enemigos {0}", "てき {0}"),
        ["Unlocked"] = ("UNLOCKED", "DESBLOQUEADO", "DESBLOQUEADO", "かいほう"),
        ["Next"] = ("ALMOST THERE", "QUASE LÁ", "CASI LISTO", "もうすこし"),
        ["Locked"] = ("LOCKED", "BLOQUEADO", "BLOQUEADO", "ロック"),
        ["AboutFusions"] = ("Two bombs at level 3 fuse after an elite or a boss.", "Duas bombas no nível 3 se fundem após um elite ou chefe.", "Dos bombas de nivel 3 se fusionan tras un élite o jefe.", "レベル3の ボム2つは エリートか ボスの あとで ごうせい。"),
        ["Unknown"] = ("Not found yet.", "Ainda não encontrado.", "Aún no encontrado.", "まだ みつけていない。"),
        ["Free"] = ("Yours from the start.", "Seu desde o início.", "Tuyo desde el inicio.", "さいしょから つかえる。"),
        ["Waiting"] = ("Waiting for the room owner...", "Esperando o dono da sala...", "Esperando al dueño de la sala...", "ホストを まっています..."),
        ["Passive"] = ("PASSIVE", "PASSIVA", "PASIVA", "のうりょく"),
        ["NoPassive"] = ("No passive.", "Sem passiva.", "Sin pasiva.", "のうりょく なし。"),
        ["Power"] = ("DAMAGE {0}", "DANO {0}", "DAÑO {0}", "ダメージ {0}"),
        ["Crit"] = ("CRITICAL {0}%  -  DAMAGE {1}", "CRÍTICO {0}%  -  DANO {1}", "CRÍTICO {0}%  -  DAÑO {1}", "クリティカル {0}%  -  ダメージ {1}"),
        ["CritText"] = ("Each explosion has a {0}% chance to be critical. A critical hit deals {1} the damage.", "Cada explosão tem {0}% de chance de ser crítica. O golpe crítico causa {1} o dano.", "Cada explosión tiene un {0}% de probabilidad de ser crítica. El golpe crítico causa {1} el daño.", "ばくはつ 1かいごとに {0}%の確率で クリティカル。ダメージは {1}。"),
        ["PowerText"] = ("What one explosion takes. Gunpowder: {0} (+{1}%).", "O que cada explosão tira. Pólvora: {0} (+{1}%).", "Lo que quita cada explosión. Pólvora: {0} (+{1}%).", "ばくはつ 1かいの ダメージ。かやく: {0} (+{1}%)"),
        ["FusedText"] = ("Every bomb has both powers in full.", "Toda bomba tem os dois poderes completos.", "Cada bomba tiene los dos poderes completos.", "すべての ボムに りょうほうの ちから。"),
        ["Buy"] = ("{0} sparks", "{0} faíscas", "{0} chispas", "ひばな {0}"),
        ["Maxed"] = ("COMPLETE", "COMPLETO", "COMPLETO", "さいだい"),
        ["Poor"] = ("Not enough sparks. Every run earns more.", "Faltam faíscas. Toda partida rende mais.", "Faltan chispas. Cada partida da más.", "ひばなが たりない。ランで あつめよう。"),
        ["TakeTwo"] = ("Take two items", "Pegue dois itens", "Toma dos objetos", "ふたつ とろう"),
        ["ChooseCurse"] = ("Choose a curse", "Escolha uma maldição", "Elige una maldición", "のろいを えらぼう"),
        ["Reroll"] = ("NEW DOORS", "NOVAS PORTAS", "NUEVAS PUERTAS", "ドアを かえる"),
        ["LevelUp"] = ("LEVEL UP!", "LEVEL UP!", "LEVEL UP!", "レベルアップ!"),
        ["BombsFused"] = ("BOMBS FUSED!", "BOMBAS FUNDIDAS!", "¡BOMBAS FUSIONADAS!", "ボム ごうせい!"),
        ["Shop"] = ("SHOP", "LOJA", "TIENDA", "ショップ"),
        ["Rarity1"] = ("Common", "Comum", "Común", "コモン"),
        ["Rarity2"] = ("Rare", "Raro", "Raro", "レア"),
        ["Rarity3"] = ("Legendary", "Lendário", "Legendario", "レジェンド"),
        ["Leaving"] = ("Leaving in {0}...", "Saindo em {0}...", "Saliendo en {0}...", "あと {0}..."),
        ["Level"] = ("Lv {0}", "Nv {0}", "Nv {0}", "Lv {0}"),
        ["Full"] = ("Your two bombs are complete.", "Suas duas bombas estão completas.", "Tus dos bombas están completas.", "ボムは かんせい している。"),
        ["BombName"] = ("{0} Bomb", "Bomba {0}", "Bomba {0}", "{0} ボム"),
        ["BombPower"] = ("Power", "Poderosa", "Poderosa", "パワー"),
        ["BombPierce"] = ("Pierce", "Perfurante", "Perforante", "かんつう"),
        ["BombControl"] = ("Control", "Remota", "Remota", "リモコン"),
        ["BombRubber"] = ("Rubber", "de Borracha", "de Goma", "ゴム"),
        ["BombMagnet"] = ("Magnet", "Magnética", "Magnética", "マグネット"),
        ["BombSearch"] = ("Search", "Perseguidora", "Rastreadora", "サーチ"),
        ["BombCherry"] = ("Cherry", "Cereja", "Cereza", "チェリー"),
        ["DetailCherry"] = ("The explosion lasts {0} s.", "A explosão dura {0} s.", "La explosión dura {0} s.", "ばくはつが {0}びょう つづく。"),
        ["DetailPower"] = ("Reaches {0} tiles. Kicked, it stuns whom it hits.", "Alcança {0} casas. Chutada, atordoa quem acertar.", "Alcanza {0} casillas. Pateada, aturde a quien golpea.", "{0}マス とどく。けって あてると 気ぜつさせる。"),
        ["DetailPierceFused"] = ("Fire goes through every block.", "O fogo atravessa todos os blocos.", "El fuego atraviesa todos los bloques.", "ひが すべての ブロックを つらぬく。"),
        ["DetailPierce"] = ("Fire goes through {0} block(s).", "O fogo atravessa {0} bloco(s).", "El fuego atraviesa {0} bloque(s).", "ひが ブロックを {0}こ つらぬく。"),
        ["DetailControl"] = ("You choose when. Goes off {0} s after the button.", "Você decide quando. Explode {0} s após o botão.", "Tú decides cuándo. Explota {0} s tras el botón.", "ボタンから {0}びょうで ばくはつ。"),
        ["DetailRubber"] = ("Bounces when kicked or thrown. Each bounce deals {0}% damage.", "Quica ao ser chutada ou arremessada. Cada quicada dá {0}% do dano.", "Rebota al patearla o lanzarla. Cada rebote hace {0}% del daño.", "けったり なげたりすると はねる。はねるたびに {0}%の ダメージ。"),
        ["DetailRubberFused"] = ("Each bounce deals {0}% damage and leaves a bomb.", "Cada quicada dá {0}% do dano e deixa uma bomba.", "Cada rebote hace {0}% del daño y deja una bomba.", "はねるたびに {0}%の ダメージと あたらしい ボム。"),
        ["DetailMagnet"] = ("Slides to enemies up to {0} tiles away.", "Desliza até inimigos a {0} casas.", "Se desliza hacia enemigos a {0} casillas.", "{0}マス いないの てきに すいよる。"),
        ["DetailSearch"] = ("Hunts enemies up to {0} tiles away, at {1} tiles/s.", "Persegue inimigos a até {0} casas, a {1} casas/s.", "Persigue enemigos a {0} casillas, a {1} casillas/s.", "{0}マス いないの てきを おう。はやさ {1}マス/びょう。"),
        ["GoodsDamage"] = ("Gunpowder", "Pólvora", "Pólvora", "かやく"),
        ["GoodsDamageText"] = ("Your explosions deal more damage: from {0} to {1}.", "Suas explosões causam mais dano: de {0} para {1}.", "Tus explosiones hacen más daño: de {0} a {1}.", "ばくはつの ダメージが {0}から {1}に あがる。"),
        ["GoodsHeart"] = ("Heart", "Coração", "Corazón", "ハート"),
        ["GoodsHeartText"] = ("One more life: you take one more hit.", "Mais uma vida: você aguenta mais um golpe.", "Una vida más: aguantas un golpe más.", "ライフが 1つ ふえる。"),
        ["GoodsBomb"] = ("Bomb", "Bomba", "Bomba", "ボムアップ"),
        ["GoodsBombText"] = ("Lay one more bomb at the same time.", "Ponha mais uma bomba ao mesmo tempo.", "Pon una bomba más a la vez.", "どうじに おける ボムが 1つ ふえる。"),
        ["GoodsFire"] = ("Fire", "Fogo", "Fuego", "ファイアアップ"),
        ["GoodsFireText"] = ("Your explosions reach one tile further.", "Suas explosões alcançam uma casa a mais.", "Tus explosiones llegan una casilla más lejos.", "ほのおが 1マス とおくまで とどく。"),
        ["GoodsSpeed"] = ("Skates", "Patins", "Patines", "スケート"),
        ["GoodsSpeedText"] = ("You walk faster.", "Você anda mais rápido.", "Caminas más rápido.", "あるくのが はやくなる。"),
        ["GoodsEgg"] = ("Louie Egg", "Ovo de Louie", "Huevo de Louie", "ルーイの タマゴ"),
        ["GoodsEggText"] = ("A Louie to ride. If you already have one, the egg follows you.", "Um Louie para montar. Se você já tem um, o ovo te segue.", "Un Louie para montar. Si ya tienes uno, el huevo te sigue.", "ルーイに のれる。もう いるときは タマゴが ついてくる。"),
        ["Skill0"] = ("Bomb Kick", "Chute", "Patada", "キック"),
        ["Skill1"] = ("Punch", "Soco", "Golpe", "パンチ"),
        ["Skill2"] = ("Power Glove", "Luva", "Guante", "グローブ"),
        ["Skill3"] = ("Line Bomb", "Bombas em Linha", "Bombas en Línea", "ラインボム"),
        ["Skill4"] = ("Block Pass", "Atravessa Blocos", "Atraviesa Bloques", "かべすりぬけ"),
        ["Skill5"] = ("Bomb Pass", "Atravessa Bombas", "Atraviesa Bombas", "ボムすりぬけ"),
        ["SkillText0"] = ("Walk into a bomb to send it sliding.", "Ande contra uma bomba para chutá-la.", "Camina contra una bomba para patearla.", "ボムに ぶつかって けりとばす。"),
        ["SkillText1"] = ("Punch a bomb over walls.", "Soque uma bomba por cima das paredes.", "Golpea una bomba por encima de los muros.", "ボムを なぐって かべごしに とばす。"),
        ["SkillText2"] = ("Pick up a bomb and throw it.", "Pegue uma bomba e lance.", "Levanta una bomba y lánzala.", "ボムを もちあげて なげる。"),
        ["SkillText3"] = ("Lay all your bombs in a line.", "Põe todas as suas bombas em linha.", "Pon todas tus bombas en línea.", "ボムを いちれつに おく。"),
        ["SkillText4"] = ("Walk through the blocks.", "Ande por dentro dos blocos.", "Camina a través de los bloques.", "ブロックを すりぬける。"),
        ["SkillText5"] = ("Walk over your bombs.", "Ande por cima das bombas.", "Camina sobre las bombas.", "ボムを すりぬける。"),
        ["Runs"] = ("Runs", "Partidas", "Partidas", "ラン"),
        ["Wins"] = ("Wins", "Vitórias", "Victorias", "クリア"),
        ["Deepest"] = ("Deepest room", "Sala mais longe", "Sala más lejana", "さいこう とうたつ"),
        ["Defeated"] = ("Enemies", "Inimigos", "Enemigos", "たおした てき"),
        ["Elites"] = ("Elites", "Elites", "Élites", "エリート"),
        ["Bosses"] = ("Bosses", "Chefes", "Jefes", "ボス"),
        ["LongestChain"] = ("Longest chain", "Maior reação", "Mayor reacción", "さいだい れんさ"),
        ["FastestWin"] = ("Fastest win", "Vitória mais rápida", "Victoria más rápida", "さいそく クリア"),
        ["Earned"] = ("Sparks earned", "Faíscas ganhas", "Chispas ganadas", "あつめた ひばな"),
        ["To_runs"] = ("Play {0} runs", "Jogue {0} partidas", "Juega {0} partidas", "ランを {0}かい"),
        ["To_deaths"] = ("Fall in {0} run(s)", "Caia em {0} partida(s)", "Cae en {0} partida(s)", "{0}かい やられる"),
        ["To_wins"] = ("Win {0} run(s)", "Vença {0} partida(s)", "Gana {0} partida(s)", "{0}かい クリア"),
        ["To_rooms"] = ("Clear {0} rooms", "Vença {0} salas", "Supera {0} salas", "へやを {0}こ クリア"),
        ["To_best"] = ("Reach room {0}", "Chegue à sala {0}", "Llega a la sala {0}", "へや {0} に とうたつ"),
        ["To_kills"] = ("Beat {0} enemies", "Derrote {0} inimigos", "Derrota {0} enemigos", "てきを {0}たい たおす"),
        ["To_elites"] = ("Beat {0} elite(s)", "Derrote {0} elite(s)", "Derrota {0} élite(s)", "エリートを {0}たい たおす"),
        ["To_bosses"] = ("Beat {0} boss(es)", "Derrote {0} chefe(s)", "Derrota {0} jefe(s)", "ボスを {0}たい たおす"),
        ["To_armorBreaks"] = ("Break {0} armors", "Quebre {0} armaduras", "Rompe {0} armaduras", "よろいを {0}かい こわす"),
        ["To_fusions"] = ("Fuse bombs {0} time(s)", "Funda bombas {0} vez(es)", "Fusiona bombas {0} vez/veces", "ボムを {0}かい ごうせい"),
        ["To_maxLevel"] = ("Bring {0} bomb type(s) to level 3", "Leve {0} tipo(s) de bomba ao nível 3", "Lleva {0} tipo(s) de bomba al nivel 3", "ボムを {0}こ レベル3に"),
        ["To_chain"] = ("Blow up {0} bombs in one chain", "Exploda {0} bombas em uma reação", "Explota {0} bombas en una reacción", "{0}れんさ する"),
        ["To_flawless"] = ("Clear {0} rooms without a hit", "Vença {0} salas sem levar dano", "Supera {0} salas sin daño", "ノーダメージで {0}へや"),
        ["To_curses"] = ("Accept {0} curse(s)", "Aceite {0} maldição(ões)", "Acepta {0} maldición(es)", "のろいを {0}こ うける"),
        ["To_relics"] = ("Take {0} relics", "Pegue {0} artefatos", "Toma {0} reliquias", "レリックを {0}こ とる"),
        ["To_hearts"] = ("Take {0} heart(s)", "Pegue {0} coração(ões)", "Toma {0} corazón(es)", "ハートを {0}こ とる"),
        ["To_refused"] = ("Refuse {0} prize(s)", "Recuse {0} prêmio(s)", "Rechaza {0} premio(s)", "ほうびを {0}かい ことわる"),
        ["To_sparks"] = ("Earn {0} sparks", "Ganhe {0} faíscas", "Gana {0} chispas", "ひばなを {0}こ あつめる"),
        ["To_movedKills"] = ("Beat {0} enemies with moved bombs", "Derrote {0} inimigos com bombas movidas", "Derrota {0} enemigos con bombas movidas", "うごかした ボムで {0}たい"),
        ["To_critKills"] = ("Beat {0} enemies with critical hits", "Derrote {0} inimigos com golpes críticos", "Derrota {0} enemigos con golpes críticos", "クリティカルで {0}たい"),
        ["To_coopRooms"] = ("Clear {0} rooms with friends", "Vença {0} salas com amigos", "Supera {0} salas con amigos", "なかまと {0}へや クリア"),
    };
}
