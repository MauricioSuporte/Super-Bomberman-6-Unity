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

    public static string BombDetail(RogueBombs.Kind kind, int level) => kind switch
    {
        RogueBombs.Kind.Power => Get("DetailPower", RogueBombs.PowerReach(level)),
        RogueBombs.Kind.Pierce => Get("DetailPierce", RogueBombs.PierceBlocks(level)),
        RogueBombs.Kind.Control => Get("DetailControl", RogueBombs.ControlDelay(level).ToString("0.##")),
        RogueBombs.Kind.Rubber => Get("DetailRubber", RogueBombs.RubberBounces(level)),
        RogueBombs.Kind.Magnet => Get("DetailMagnet", RogueBombs.MagnetReach(level)),
        _ => Get("DetailSearch", RogueBombs.SearchReach(level), UnityEngine.Mathf.RoundToInt(RogueBombs.SearchSpeed(level) * 100f))
    };

    static readonly Dictionary<string, (string en, string pt, string es, string ja)> texts = new()
    {
        ["Title"] = ("ROGUELIKE", "ROGUELIKE", "ROGUELIKE", "ローグライク"),
        ["Play"] = ("START RUN", "INICIAR PARTIDA", "INICIAR PARTIDA", "スタート"),
        ["Again"] = ("PLAY AGAIN", "JOGAR DE NOVO", "JUGAR DE NUEVO", "もういちど"),
        ["Characters"] = ("CHARACTERS", "PERSONAGENS", "PERSONAJES", "キャラクター"),
        ["Workshop"] = ("WORKSHOP", "OFICINA", "TALLER", "こうぼう"),
        ["Collection"] = ("COLLECTION", "COLEÇÃO", "COLECCIÓN", "コレクション"),
        ["Relics"] = ("RELICS", "ARTEFATOS", "RELIQUIAS", "レリック"),
        ["Curses"] = ("CURSES", "MALDIÇÕES", "MALDICIONES", "のろい"),
        ["Fusions"] = ("FUSIONS", "FUSÕES", "FUSIONES", "ごうせい"),
        ["Records"] = ("RECORDS", "RECORDES", "RÉCORDS", "きろく"),
        ["Players"] = ("PLAYERS: {0}", "JOGADORES: {0}", "JUGADORES: {0}", "プレイヤー: {0}"),
        ["Player"] = ("PLAYER {0}", "JOGADOR {0}", "JUGADOR {0}", "プレイヤー{0}"),
        ["Back"] = ("BACK", "VOLTAR", "VOLVER", "もどる"),
        ["Leave"] = ("LEAVE", "SAIR", "SALIR", "やめる"),
        ["LeaveRun"] = ("END THIS RUN", "ENCERRAR A PARTIDA", "TERMINAR LA PARTIDA", "ランを おわる"),
        ["LeaveRunAsk"] = ("END THIS RUN?", "ENCERRAR A PARTIDA?", "¿TERMINAR LA PARTIDA?", "ランを おわりますか？"),
        ["AboutRelics"] = ("Unlocked ones appear as prizes in every run.", "Os desbloqueados aparecem como prêmio nas partidas.", "Los desbloqueados aparecen como premio en cada partida.", "かいほう すると ランの しょうひんに でる。"),
        ["AboutCurses"] = ("After worlds 1 and 2: one good and one bad effect.", "Depois dos mundos 1 e 2: um efeito bom e um ruim.", "Tras los mundos 1 y 2: un efecto bueno y uno malo.", "ワールド1と2の あと、よい こうかと わるい こうか。"),
        ["Fused"] = ("FUSED", "FUNDIDA", "FUSIÓN", "ごうせい"),
        ["World1"] = ("FOREST", "FLORESTA", "BOSQUE", "もり"),
        ["World2"] = ("FIRE", "FOGO", "FUEGO", "ほのお"),
        ["World3"] = ("ICE", "GELO", "HIELO", "こおり"),
        ["Room"] = ("ROOM {0}", "SALA {0}", "SALA {0}", "へや {0}"),
        ["Elite"] = ("ELITE", "ELITE", "ÉLITE", "エリート"),
        ["Boss"] = ("BOSS: {0}", "CHEFE: {0}", "JEFE: {0}", "ボス: {0}"),
        ["Danger"] = ("DANGER! Harder room, better prize.", "PERIGO! Sala mais difícil, prêmio melhor.", "¡PELIGRO! Sala más difícil, mejor premio.", "きけん! むずかしいが ほうびも すごい。"),
        ["AheadElite"] = ("ELITE ROOM!", "SALA DE ELITE!", "¡SALA DE ÉLITE!", "エリートの へや!"),
        ["AheadBoss"] = ("WORLD BOSS!", "CHEFE DO MUNDO!", "¡JEFE DEL MUNDO!", "ワールドの ボス!"),
        ["Lost"] = ("END OF THE RUN", "FIM DA PARTIDA", "FIN DE LA PARTIDA", "ランしゅうりょう"),
        ["Won"] = ("YOU DID IT!", "VOCÊ CONSEGUIU!", "¡LO LOGRASTE!", "クリア!"),
        ["Reached"] = ("Room {0} of {1}", "Sala {0} de {1}", "Sala {0} de {1}", "へや {0}/{1}"),
        ["Record"] = ("NEW RECORD!", "NOVO RECORDE!", "¡NUEVO RÉCORD!", "しんきろく!"),
        ["Best"] = ("Best: {0}", "Melhor: {0}", "Mejor: {0}", "ベスト: {0}"),
        ["Kills"] = ("Enemies {0}", "Inimigos {0}", "Enemigos {0}", "てき {0}"),
        ["Unlocked"] = ("UNLOCKED", "DESBLOQUEADO", "DESBLOQUEADO", "かいほう"),
        ["Next"] = ("ALMOST THERE", "QUASE LÁ", "CASI LISTO", "もうすこし"),
        ["Locked"] = ("LOCKED", "BLOQUEADO", "BLOQUEADO", "ロック"),
        ["Unknown"] = ("Not found yet.", "Ainda não encontrado.", "Aún no encontrado.", "まだ みつけていない。"),
        ["Free"] = ("Yours from the start.", "Seu desde o início.", "Tuyo desde el inicio.", "さいしょから つかえる。"),
        ["Waiting"] = ("Waiting for the room owner...", "Esperando o dono da sala...", "Esperando al dueño de la sala...", "ホストを まっています..."),
        ["Passive"] = ("PASSIVE", "PASSIVA", "PASIVA", "のうりょく"),
        ["NoPassive"] = ("No passive.", "Sem passiva.", "Sin pasiva.", "のうりょく なし。"),
        ["Power"] = ("DAMAGE {0}", "DANO {0}", "DAÑO {0}", "ダメージ {0}"),
        ["PowerText"] = ("What one explosion takes. Gunpowder: {0} (+{1}%).", "O que cada explosão tira. Pólvora: {0} (+{1}%).", "Lo que quita cada explosión. Pólvora: {0} (+{1}%).", "ばくはつ 1かいの ダメージ。かやく: {0} (+{1}%)"),
        ["FusedText"] = ("Every bomb has both powers in full.", "Toda bomba tem os dois poderes completos.", "Cada bomba tiene los dos poderes completos.", "すべての ボムに りょうほうの ちから。"),
        ["Buy"] = ("{0} sparks", "{0} faíscas", "{0} chispas", "ひばな {0}"),
        ["Maxed"] = ("COMPLETE", "COMPLETO", "COMPLETO", "さいだい"),
        ["Poor"] = ("Not enough sparks. Every run earns more.", "Faltam faíscas. Toda partida rende mais.", "Faltan chispas. Cada partida da más.", "ひばなが たりない。ランで あつめよう。"),
        ["Choose"] = ("Take one prize, then choose a door.", "Pegue um prêmio e escolha uma porta.", "Toma un premio y elige una puerta.", "ほうびを 1つ えらび ドアへ。"),
        ["ChooseDoor"] = ("Choose a door. It shows the next prize.", "Escolha uma porta. Ela mostra o próximo prêmio.", "Elige una puerta. Muestra el próximo premio.", "ドアを えらぼう。つぎの ほうびが みえる。"),
        ["ChooseCurse"] = ("Take one curse to go on. It also helps you.", "Pegue uma maldição para seguir. Ela também ajuda.", "Toma una maldición para seguir. También ayuda.", "のろいを 1つ えらぼう。よい こうかも ある。"),
        ["Reroll"] = ("NEW DOORS", "NOVAS PORTAS", "NUEVAS PUERTAS", "ドアを かえる"),
        ["RerollText"] = ("Step here to change the doors.", "Pise aqui para trocar as portas.", "Pisa aquí para cambiar las puertas.", "ふむと ドアが かわる。"),
        ["Hidden"] = ("The curse hides this prize.", "A maldição esconde este prêmio.", "La maldición oculta este premio.", "のろいで みえない。"),
        ["NextPrize"] = ("Next prize: {0}", "Próximo prêmio: {0}", "Próximo premio: {0}", "つぎ: {0}"),
        ["Leaving"] = ("Leaving in {0}...", "Saindo em {0}...", "Saliendo en {0}...", "あと {0}..."),
        ["Fusion"] = ("FUSION! {0}", "FUSÃO! {0}", "¡FUSIÓN! {0}", "ごうせい! {0}"),
        ["Evolved"] = ("{0} is now level {1}", "{0} subiu para o nível {1}", "{0} subió al nivel {1}", "{0} レベル{1}"),
        ["EliteBonus"] = ("ELITE DEFEATED: +1 LEVEL", "ELITE DERROTADA: +1 NÍVEL", "ÉLITE DERROTADA: +1 NIVEL", "エリート げきは: レベル+1"),
        ["BossBonus"] = ("RIVAL DEFEATED: +1 LEVEL", "RIVAL DERROTADO: +1 NÍVEL", "RIVAL DERROTADO: +1 NIVEL", "ライバル げきは: レベル+1"),
        ["Level"] = ("Lv {0}", "Nv {0}", "Nv {0}", "Lv {0}"),
        ["Double"] = ("Counts twice.", "Vale por dois.", "Vale por dos.", "2ばい。"),
        ["Full"] = ("Your two bombs are complete.", "Suas duas bombas estão completas.", "Tus dos bombas están completas.", "ボムは かんせい している。"),
        ["Weakest"] = ("You already hold two bombs. The weaker one levels up.", "Você já tem duas bombas. A mais fraca sobe de nível.", "Ya tienes dos bombas. La más débil sube de nivel.", "2しゅるい もっている。よわい ほうが せいちょう。"),
        ["BombName"] = ("{0} Bomb", "Bomba {0}", "Bomba {0}", "{0} ボム"),
        ["BombPower"] = ("Power", "Poderosa", "Poderosa", "パワー"),
        ["BombPierce"] = ("Pierce", "Perfurante", "Perforante", "かんつう"),
        ["BombControl"] = ("Control", "Remota", "Remota", "リモコン"),
        ["BombRubber"] = ("Rubber", "de Borracha", "de Goma", "ゴム"),
        ["BombMagnet"] = ("Magnet", "Magnética", "Magnética", "マグネット"),
        ["BombSearch"] = ("Search", "Perseguidora", "Rastreadora", "サーチ"),
        ["DetailPower"] = ("Reaches {0} tiles.", "Alcança {0} casas.", "Alcanza {0} casillas.", "{0}マス とどく。"),
        ["DetailPierce"] = ("Fire goes through {0} block(s).", "O fogo atravessa {0} bloco(s).", "El fuego atraviesa {0} bloque(s).", "ひが ブロックを {0}こ つらぬく。"),
        ["DetailControl"] = ("You choose when. Goes off {0} s after the button.", "Você decide quando. Explode {0} s após o botão.", "Tú decides cuándo. Explota {0} s tras el botón.", "ボタンから {0}びょうで ばくはつ。"),
        ["DetailRubber"] = ("Bounces {0} time(s) when punched or thrown.", "Quica {0} vez(es) ao ser socada ou lançada.", "Rebota {0} vez/veces al golpearla o lanzarla.", "パンチすると {0}かい はねる。"),
        ["DetailMagnet"] = ("Slides to enemies up to {0} tiles away.", "Desliza até inimigos a {0} casas.", "Se desliza hacia enemigos a {0} casillas.", "{0}マス いないの てきに すいよる。"),
        ["DetailSearch"] = ("Hunts enemies up to {0} tiles away. Speed: {1}%.", "Persegue inimigos a até {0} casas. Velocidade: {1}%.", "Persigue enemigos a {0} casillas. Velocidad: {1}%.", "{0}マス いないの てきを おう。はやさ: {1}%"),
        ["PrizeBasics"] = ("Bomb, Fire or Speed", "Bomba, Fogo ou Velocidade", "Bomba, Fuego o Velocidad", "ボム・ファイヤー・スピード"),
        ["PrizeBomb"] = ("Extra Bomb", "Bomba Extra", "Bomba Extra", "ボムアップ"),
        ["PrizeFire"] = ("Fire Up", "Mais Fogo", "Más Fuego", "ファイヤーアップ"),
        ["PrizeSpeed"] = ("Speed Up", "Velocidade", "Velocidad", "スピードアップ"),
        ["PrizeDamage"] = ("Gunpowder", "Pólvora", "Pólvora", "かやく"),
        ["PrizeHeart"] = ("Heart", "Coração", "Corazón", "ハート"),
        ["PrizeEgg"] = ("Louie Egg", "Ovo de Louie", "Huevo de Louie", "ルーイのたまご"),
        ["PrizeRelic"] = ("Relic", "Artefato", "Reliquia", "レリック"),
        ["PrizeSpecial"] = ("Special Bomb", "Bomba Especial", "Bomba Especial", "とくしゅボム"),
        ["PrizeSkill"] = ("Skill", "Habilidade", "Habilidad", "スキル"),
        ["PrizeSparks"] = ("Sparks", "Faíscas", "Chispas", "ひばな"),
        ["PrizeCurse"] = ("Curse", "Maldição", "Maldición", "のろい"),
        ["AboutBomb"] = ("One more bomb at a time.", "Mais uma bomba por vez.", "Una bomba más a la vez.", "ボムを 1こ おおく おける。"),
        ["AboutFire"] = ("Your fire reaches one more tile.", "Seu fogo alcança mais uma casa.", "Tu fuego alcanza una casilla más.", "ひが 1マス のびる。"),
        ["AboutSpeed"] = ("You walk faster.", "Você anda mais rápido.", "Caminas más rápido.", "あしが はやくなる。"),
        ["AboutDamage"] = ("Your explosions hurt {0}% more.", "Suas explosões causam {0}% mais dano.", "Tus explosiones hacen {0}% más daño.", "ばくはつの ダメージ +{0}%。"),
        ["AboutHeart"] = ("Survive one more hit.", "Aguente mais um golpe.", "Resiste un golpe más.", "1かい おおく たえられる。"),
        ["AboutEgg"] = ("A random Louie to ride.", "Um Louie sorteado para montar.", "Un Louie al azar para montar.", "ランダムな ルーイに のれる。"),
        ["AboutRelic"] = ("Choose 1 passive for this run.", "Escolha 1 passiva para esta partida.", "Elige 1 pasiva para esta partida.", "このランの パッシブを 1つ えらぶ。"),
        ["AboutSpecial"] = ("A new bomb type, or a level for one you have.", "Um novo tipo de bomba ou mais um nível.", "Un nuevo tipo de bomba o un nivel más.", "あたらしい ボムか レベルアップ。"),
        ["AboutSkill"] = ("Kick, punch, throw and other tricks.", "Chute, soco, luva e outros truques.", "Patada, golpe, guante y otros trucos.", "キックや パンチなどの わざ。"),
        ["AboutSparks"] = ("Pay for upgrades in the workshop.", "Pagam melhorias na oficina.", "Pagan mejoras en el taller.", "こうぼうの きょうかに つかう。"),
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
        ["To_critKills"] = ("Beat {0} enemies with double damage", "Derrote {0} inimigos com dano dobrado", "Derrota {0} enemigos con daño doble", "2ばいダメージで {0}たい"),
        ["To_coopRooms"] = ("Clear {0} rooms with friends", "Vença {0} salas com amigos", "Supera {0} salas con amigos", "なかまと {0}へや クリア"),
    };
}
