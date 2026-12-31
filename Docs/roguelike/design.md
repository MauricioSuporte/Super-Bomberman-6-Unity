# Modo Roguelike: design e contrato de dados

Fonte de verdade do modo. O código lê os dados de `Assets/Resources/Roguelike/`.
Referências: Hades 1/2 (portas mostram a recompensa, maldições como trato, morte que avança),
Vampire Survivors (evolução e fusão, recompensa constante), Spelunky (salas desenhadas à mão, variadas por regras),
Slay the Spire (escolhas com custo, elites opcionais em poder).

## A run

- 3 mundos de 6 salas: Floresta, Fogo e Gelo. Sala 3 = elite + ajudantes. Sala 6 = chefe (um bomber da IA com modificadores). Elite: 1 modificador no mundo 1 e 2 depois. Chefe: um por mundo. Quem já venceu 2 e 4 runs encontra mais um de cada vez, até 4.
- Ciclo: entra, limpa, pega a recompensa (ou recusa), escolhe a porta que mostra o próximo prêmio, entra. Sem tela intermediária.
- Depois da sala 5 há uma sala calma antes do chefe (`RogueStop`). Uma porta leva à loja, as outras a um item de graça. Sobre a porta: loja ou item, seta e o ícone do chefe. A sala calma não conta como sala, não tem inimigos nem blocos, toca a música do salão e já abre as portas do chefe, com o prêmio que ele promete.
- Moedas (`RoguePlayer.gold`): inimigos vencidos soltam pelo custo, elite e chefe soltam um saco, e 8% dos blocos quebrados escondem algumas. Encostar pega; ao vencer a sala elas voam até o jogador. Uma moeda vale para todos, mas cada um paga da própria bolsa. Só existem dentro da partida; as faíscas continuam na oficina e no resultado.
- Loja: 6 itens com o preço embaixo (mais um por jogador extra). Pisar compra na hora se houver moedas e o item servir; senão, só toca o som de recusa. O fogo não destrói a mercadoria.
- Sala 1: duas escolhas seguidas. Primeiro 1 de até 3 bombas especiais já abertas, sem portas; depois que todos pegam (ou 20 s após o primeiro), as portas abrem com bomba, fogo, velocidade e 2 habilidades que falte a alguém do grupo, e cada um leva uma ou nada. `State.prize` diz em qual das duas a sala está. Depois das salas 6 e 12: o prêmio prometido na porta do chefe e, em seguida, 1 de 3 maldições (vantagem + desvantagem). O que alguém do grupo já pegou, dos dois lados, não volta na mesma partida (`RogueRun.FreshSides`).
- Começa com 1 fogo, 1 bomba e velocidade base. 1 vida. Corações somam. Co-op até 4: a run termina quando todos caem;
  quem caiu volta na sala seguinte se alguém a venceu.
- Dano em pontos: a explosão base tira 10. Inimigos têm vida, os blindados têm armadura (barra amarela) antes da vida.
- Músicas: `Song` no salão, `SongWorld1` a `3` nas salas e `SongBoss` contra os chefes. A loja e a sala do item usam `Song`. Sons próprios no tom da música: portas, entrar na porta, fanfarra de artefato, bomba que sobe de nível, armadura, elite, fusão, fim da run. Vencer a sala não toca música.
- Sons de coleta, decididos no servidor (`RogueDirector.Sound`): artefato = coleta + fanfarra própria; bomba especial e saco de moedas = coleta + "Special"; pólvora = só a coleta; maldição = os dois sons da Skull do Battle Mode; o que já é item do jogo usa os sons dele.
- Ar dos mundos: calor em todo o Fogo e neve em todo o Gelo. Na luta contra o chefe passam tratores (mundo 1) e há vento (mundo 3; 2 s antes, cinco setas amarelas de contorno escuro, com pouco mais de uma casa, piscam e andam para o lado do empurrão, atrás dos personagens e das bombas). O chefe do mundo 2 não traz perigo extra; o terremoto (`QuakeAlarm`) continua no criador de fases. O chefe usa paleta verde, vermelha/quente ou fria, conforme o mundo.
- Elites perseguem o jogador mais perto pelo caminho mais curto. O faraó (`Faroh`) é a exceção: para a 3 casas, em linha, recua de quem chega perto e solta as chamas parado, virado para o jogador (`KeepAway`). Quem não é chefe morre com a fumaça e o som dos mundos 1 e 2 do Normal Game.
- Barra de vida: acima do sprite mais alto do dono, sem arredondar a posição; uma camada = 40 pontos. Com menos de 40 de vida total a barra é mais curta na mesma proporção, então o mesmo comprimento é sempre a mesma vida. Camadas da última à primeira: vermelho, laranja, verde-limão, verde-água, azul, anil, violeta.
- Bombas: 2 tipos no máximo, 3 níveis cada. Antes da fusão cada bomba tem um poder só. O tipo que vale para uma bomba por vez (Power, Magnet, Search) vai sempre primeiro, e todas as outras são do tipo que vale para todas (Control, Pierce, Rubber, Cherry: `FillsAll`). Dois tipos de uma bomba só seguem a ordem em que foram achados, e as demais são comuns. O visual é sempre o do poder que a bomba tem. Com as duas no nível 3, vencer elite ou chefe funde: toda bomba passa a ter os dois poderes. Vencer elite ou chefe também sobe um nível da bomba mais fraca. Se a porta prometia bomba especial e o jogador não tem bomba para subir, a que ele pega já vem no nível 2 (`RoguePlayer.spare`). O ícone da bomba com "LEVEL UP!" ou "BOMBAS FUNDIDAS!" sobe do jogador até sumir, como um 1UP; não há texto explicativo. Search e Magnet perseguem o bomber chefe. A Search refaz a cada casa o caminho mais curto até onde o inimigo está agora, escolhe o mais perto a pé e só dá meia-volta se seguir em frente for mais longo; teias e tiros não são alvo nem obstáculo. No modo batalha ela continua seguindo os passos do alvo. Porta de bomba especial com elite ou rival: quem chega com uma bomba no nível 3 e outra no 2 funde as duas ao vencer, e a bomba prometida é gasta ali, sem item no chão (`RogueBombs.Complete`).
- Espaços das bombas, na barra e na pausa: enquanto um espaço está livre, mostra só uma bomba com interrogação (`RogueArt.Mystery`), sem dica nem texto. Depois da fusão fica só a bomba fundida.
- Bombas bloqueadas: Power e Rubber começam livres, então sempre há um par para fundir. As outras abrem por metas em `content.json` (`bombs`), cada uma com a sua, sem ordem obrigatória; só a dificuldade cresce: Pierce, Control, Magnet, Search e Cherry. Prêmio, loja, porta e bomba inicial só sorteiam as abertas (`RogueBombs.Offered`). No cooperativo valem as do dono da sala, somadas ao que a partida já rendeu. Quem já carrega uma bomba continua a melhorá-la.
- Coleção: artefatos (48) e maldições (44) fecham 4 linhas cada. Artefatos vão por raridade; das maldições, as 22 vantagens ocupam as 2 primeiras linhas e as 22 desvantagens as 2 últimas (`RogueProfile.BySide`). Dentro de cada grupo, o que abre primeiro vem antes.
- Lista de fusões (coleção): tabela de entrada dupla, bombas na primeira linha e na primeira coluna, na ordem em que costumam abrir (`RogueProfile.BombsByEffort`), a fundida no cruzamento e um lugar escuro, sem cadeado, na mesma bomba. Fusão que ainda não foi achada aparece como bomba com interrogação (`RogueArt.Mystery`), sem descrição, e o foco acende as duas bombas do par.
- Soma das bombas: na barra de baixo da pausa, junto do personagem e dos itens, e no cartão de uma bomba no chão, `A + B = C`. O resultado é uma bomba com interrogação até o jogador fundir esse par uma vez (`RogueBombs.Sum`). A coleção guarda a linha da fusão, então fusões de tipos novos entram no fim da folha.
- Prêmios surgem a pelo menos 5 casas dos jogadores quando há lugar (`RogueDirector.ItemGap`), e no primeiro segundo ninguém os pega por passar em cima.
- Bomba fundida com Control: ao ser acionada mantém o próprio desenho e fica avermelhada até explodir (`RogueBombs.Blush`), como o Tank ao usar a habilidade.
- Reviver: o jogador cai com a animação de morte inteira, estrelas se juntam sobre o corpo, uma luz abre e ele levanta com 1 de vida, 3 s de imunidade e tudo que tinha (menos a montaria). Quem cai de vez só volta na sala depois do chefe do mundo, e se alguém da equipe estiver de pé (`QuickDirector.WhoStaysOut`, `RogueState.fallen`). Sem música de morte, e a run não acaba enquanto alguém está para levantar (`RogueCombat.Rises`, `RogueDirector.Raise`).
- Truques de guarda: sumir de alcance (escudo que vai e volta, teleporte) aparece no máximo uma vez por guarda, e nunca no Mageko, que já voa. No ar nenhum truque começa. O teleporte cai perto da presa.
- As portas guardam distância entre si (mais de 3 casas na vertical, ou mais de 2 na horizontal) e não cobrem prêmio nem as setas: o desenho de cada uma ocupa as duas casas acima dela.
- Entrar numa porta faz o mesmo que no fim de uma fase do Normal Game (`EndStage.SendPlayersOff`): dança e comandos travados, sem a música de fim de fase. A espera é curta, 0,25 s: com os 3 s do Normal Game o ritmo ficava lento.
- Portas: um item especial qualquer é a caixa com estrela. A sala de elite mostra uma máscara, a do chefe do mundo mostra um bomber coroado, e a perigosa mostra a caveira do modo batalha. Atrás da caveira cada jogador leva 2 prêmios, em vez de 1 que valia por dois (`RogueRun.PrizesEach`, `Pair` e `Mark`): um prêmio só aparece duas vezes, e de uma escolha de 3 saem 2. A loja é um carrinho de compras, para não ser confundida com a bolsa de moedas. Os prêmios aparecem a 3 casas ou mais de quem está em pé, se houver lugar. O que mesmo assim surgir sob alguém só é pego depois que a pessoa sair e voltar.
- Ritmo dos inimigos (`EnemyTemper`): todos andam 50% mais rápido, como no Hard do Normal Game. No mundo 2 viram em toda bifurcação. No mundo 3 também perseguem quem está a até 4 casas. O elite é a exceção: como persegue o tempo todo, fica na velocidade própria (1 a 2 casas por segundo, contra 3,5 do jogador inicial), e as investidas são as do Normal Game.
- Chefes dos mundos 1 e 2: usam a IA Easy, que percebe bombas tarde e por isso é fácil de acertar, com agressividade própria (`MakeDuelist`). O intervalo entre decisões está em `duelPause`: 0,2 s no mundo 1 e 0,36 s no mundo 2. Em toda luta de chefe um bloco sorteado esconde 1 item. O chefe também pode pegá-lo. Nada mais aparece sozinho.
- Perigo marcado no chão sempre mostra o que vai cair e tem som: foguete para o fogo e gelo para o frio. O aviso dura 1,2 s ou mais; a chuva de foguetes do chefe avisa 3 s antes, como o vulcão. A bomba da trilha dos elites é igual a uma bomba do jogo: mesmo pavio, animação, fogo e som, e outra explosão a detona.
- Portas abrem a 4 casas ou mais de quem está em pé (3 se faltar lugar), nunca sob a copa de um arbusto, sobre um item, outro prêmio ou a estrela. O lugar do desenho vale quando cumpre isso (`RogueDirector.PlaceDoors`).
- Começo de cada luta: 2,5 s de imunidade para todos. Depois de um golpe (também no escudo e na montaria): 140 quadros, 2,33 s (`CharacterHealth.PlayerHitSeconds`, igual em todos os modos). No fim da partida (e do Endless), inimigos e mecanismos param (`QuickRooms.Rest`).
- Bomba de Borracha: quica como nos outros modos em todos os níveis. O que cresce é o dano de cada quicada em quem está embaixo: 50%, 75% e 100% de uma explosão (`RogueBombs.RubberShare`). O mesmo inimigo só conta de novo após 0,4 s, e o chefe após 1,2 s; no mesmo intervalo a quicada também o atordoa por 0,5 s e tira um item dele (`RogueFoeBody.Staggers`). Fundida, deixa uma bomba nova a cada quicada, também na que vem de um chute.
- Quem está em cima de uma bomba parada não leva dano de um inimigo comum da casa ao lado (`MovementController.Shelters`), nos dois modos e no online.
- Começo de cada sala: a seta do Battle Mode pula sobre o jogador desta tela enquanto dura a imunidade inicial (`SafeSeconds`: 2,5 s, e 3 s no Endless), também para quem joga sozinho (online só o próprio; no mesmo sofá, todos) (`QuickMarker`). Vale também no Endless.
- Molas: só o trampolim da fase 2-3 (`J`), que pula para o lado segurado: 4 casas na horizontal, 5 na vertical. A mola de destino aleatório (`s`) não entra em sala do Roguelike.
- Quem atravessa blocos não tem a pressa de 1,5 em nenhum mundo: `Fly`, `GreenWing` e morcegos andam a 1, e a moeda `Curansee` a 0,8 (`EnemyTemper.PaceOf`). O `Zippo`, que corre 3 vezes mais ao ser atingido, aqui corre no máximo 1,5.
- Dicas: a imagem fala primeiro. Só artefato, maldição, bomba especial e habilidade abrem cartão; portas, itens básicos e moedas não. Na loja tudo abre cartão, porque quem paga quer saber o que leva; a pólvora diz o dano de agora e o novo. A explicação completa fica na pausa, onde o dano da explosão aparece sobre o ícone da pólvora.
- Barra de cima: no lugar do tipo da bomba aparece o ícone da pólvora com o dano de uma explosão (`RogueCombat.Power`), o mesmo número da pausa.
- Pausa: ao lado do dano, um só clarão (`RogueArt.Crit`) com as duas informações do crítico, como "15%  2,5x": a chance (`RogueCombat.CritChance`, também quando é 0%) e quantas vezes o dano ele causa (`RogueCombat.CritDamage`). São os mesmos valores do sorteio e do golpe. O crítico começa em 2x; `critDamage` dos artefatos soma ou tira, nunca abaixo de 1x. O texto é sempre "crítico", nunca "dano dobrado".
- Trocar portas: o desenho no chão são duas setas em círculo, no sentido horário (`RogueArt.Mark.Renew`), e a troca tem som próprio (`Reroll`), ouvido por todos.
- Os prêmios de uma sala são colocados juntos (`RogueDirector.PrizeCells`): cada jogador alcança todos sem pisar em outro, e nenhum fecha a saída de onde alguém está. As portas vêm depois e seguem a mesma regra, mesmo nas casas `D` do desenho (`RogueDirector.Gates`, `Freedom`): nenhuma fica entre um jogador e um prêmio ou outra porta. As setas também não. Atrás de blocos vale o caminho que existe depois de quebrá-los. Quem está cercado por blocos encontra todos do lado de fora, nunca um dentro e outro fora.
- Efeitos da arena (`RogueArt.Effect`): estouro, fogo que pula, gelo, inimigo que levanta, crítico, jogador que revive, escudo e porta que abre. São quadros prontos de `RogueEffects.png`, desenhados por `Tools/Roguelike/make_effects.py`: 16 pixels por casa, paleta curta, contorno escuro, sem meia transparência. No jogo só o quadro muda; nunca escale, esmaeça ou tinja um efeito. Todo golpe crítico mostra o seu (`RogueCombat.Flash`).
- Bombas em linha (Line Bomb e Purple Louie) explodem juntas, mas contam como cadeia para artefatos, maldições e desbloqueios: a mais próxima do jogador na hora da explosão é a primeira, a mais distante é a última e leva o maior bônus (`BombController.CountLine`). Se outra bomba acendeu a linha, a conta continua dela.
- As setas têm lugar próprio em `RogueState.reroll`, escolhido por quem decide a partida (`RogueDirector.PlaceStar`): a 5 casas ou mais de todos os jogadores, longe do caminho até portas e prêmios quando a sala permite. Só perto de tudo fechado a distância cai. Trocar as portas não muda o lugar das setas.
- Versões de HML e Editor: L+R fora da arena libera tudo o que se conquista, em todos os modos (`DebugMenu.OpenAll`), e avisa na tela. Os contadores e recordes ficam como estão. Dentro da arena L+R segue abrindo o menu de itens.
- Prêmios: nenhum fica encostado em outro nem no caminho do outro (`RogueDirector.OpenCell` com `apart`), porque encostar já é escolher.
- Personagens: abrem só pelas metas deste modo (`RogueProfile.Has`), sem relação com as conquistas. A escolha de cada lugar fica em `RogueProfile` e não muda a dos outros modos (`PlayerPersistentStats.RestoreSelections`). Online vai uma máscara própria, `rogueUnlocks`. Lady Bomber não tem posição nela, então fica livre nas salas online, como nos outros modos. L e R trocam a roupa, e a tela mostra os itens iniciais com ícones.
- Coleção na pausa: R abre artefatos, maldições, fusões, personagens, oficina e recordes, só para leitura e em cada tela por si (`RogueShelves`, `RogueHud.Reading`). A oficina mostra os níveis que valem nesta partida. Eles são gravados em `RogueState.owner` quando ela começa; faíscas gastas depois só contam na próxima, e o salão avisa quando há partida salva.
- Pausa: esquerda e direita percorrem tudo o que o jogador carrega, com a descrição de cada item, o nível atual da bomba e o seguinte. É local em cada peer.
- Sair e continuar (`RogueSave`): "Salvar e sair" na pausa, ou fechar o jogo, guarda o momento exato: vida, itens, montaria, imunidade que resta, inimigos com vida e armadura, blocos, itens e moedas no chão, bombas com o pavio que falta, prêmios e portas. O salão oferece Continuar ou Nova partida, e a partida volta em pausa.
  - Contra abuso: há um só momento guardado. Ele é regravado a cada 3 s, na pausa e no instante em que alguém perde vida, e some quando ninguém está de pé. Sair várias vezes não paga duas vezes (`RogueProfile.counted`).
  - Online quem guarda é a máquina do dono da sala. A sala online abre o mesmo salão do offline para todos: cada um troca de personagem e usa a oficina e a coleção, e o dono começa ou continua (`ServerOpenRogueLobby`). A nova sala precisa do mesmo número de jogadores.
  - Não voltam: o passo e o golpe que um inimigo estava dando (ele recomeça na casa em que estava), chamas já acesas, bombas de um chefe que acabou de cair e o tempo interno de alguns mecanismos da arena.
- Chão frágil: o visível quebra na segunda passagem e volta; o escondido (`z`) quebra uma vez e fica quebrado. Salas de gelo podem ter bolas de neve (`o`), que ficam acima da primeira linha, só com a ponta à vista, e rolam quando o bloco da segunda linha abaixo delas é destruído.

| Bomba | Nv 1 | Nv 2 | Nv 3 |
|---|---|---|---|
| Power | alcance 5 | 10 | 15 |
| Pierce | atravessa 1 bloco | 2 | 3 (dano não cai ao atravessar inimigos; fundida: sem limite) |
| Control | atraso 1,0 s | 0,75 s | 0,5 s |
| Rubber | quicada tira 50% | 75% | 100% (fundida: cada quicada livre deixa uma cópia, também no chute comum e no da Yellow Louie) |
| Magnet | puxa de 3 casas | 5 | 8 (fundida com Search: puxa quem está em linha e, sem ninguém em linha, persegue andando) |
| Search | persegue por 2 casas, a 25% da velocidade | 3, a 50% | 4, a 75% (100% só fundida) |
| Cherry | a explosão dura 0,9 s | 1,2 s | 1,5 s |

## Alvo de progressão

Um jogador médio chega na sala 3 na run 1, na 6 na run 2 e avança cerca de 3 salas por run. A média vem de aprendizado,
desbloqueios e oficina somados. Um jogador ótimo pode passar disso; ninguém é barrado por um muro artificial.
Toda morte mostra: sala alcançada, recorde, faíscas ganhas, o que foi desbloqueado e o próximo desbloqueio mais perto.

## Contrato: `content.json`

```json
{ "characters":[...], "bombs":[...], "relics":[...], "curses":[...], "upgrades":[...], "modifiers":[...] }
```

Todo item: `id`, `name` e `desc` com 4 textos na ordem **en, pt, es, ja**; `effects` (string); `unlock` (string, vazia = livre desde o início).
Textos curtos: nome até 18 caracteres, descrição até 80 (japonês até 40).

- characters: `id` = nome da pasta (Bomberman, BigBomber, BonsaberBomber, Bookworm, CossackBomber, GrampaBomber, KamikazeBomber,
  LadyBomber, MechaBomber, MinerBomber, TinyBomber). Bomberman: sem efeitos e único livre no começo.
- bombs: `id` = nome em `RogueBombs.Kind`. Só `unlock` conta; os efeitos estão no código. Exatamente Power e Rubber têm `unlock` vazio.
- relics: também `rarity` 1..3. Artefatos e maldições têm `icon` "coluna,linha", preenchido por `make_art.py`, que exige um desenho próprio para cada um. O fundo diz a raridade ou o lado da maldição. A raridade também aparece em 1 a 3 estrelas sobre o artefato, na cor do nome e na palavra Comum, Raro ou Lendário. Nenhuma livre no começo.
- curses: também `drawback` (string de efeitos ruins, sorteada em separado). O jogo junta um `effects` e um `drawback`:
  então `curses` é uma lista com `kind` "boon" ou "bane", cada uma com um só lado.
- upgrades (oficina, compradas com faíscas): também `costs` (lista de inteiros, um por nível, no máximo 6). `effects` vale por nível. Bomba, fogo e velocidade têm só 2 níveis.
- modifiers (elites e chefes): também `boss` true/false (pode em chefe), `tier` 1..3 (mundo mínimo).

### Efeitos: `"chave:valor;chave:valor"`, somados

Jogador:
`damage` % de dano · `fire` · `bombs` · `speed` (passos) · `hearts` · `fuse` % do pavio (negativo = mais rápido) ·
`armorBreak` % contra armadura · `eliteDamage` % · `bossDamage` % · `chain` % por bomba anterior na reação ·
`crit` % de chance de crítico · `critDamage` pontos % no dano do crítico, sobre 200 · `opener` % contra vida cheia · `lastStand` % com 1 coração ou menos ·
`close` % a até 1 casa do centro · `far` % por casa de distância · `burn` dano por segundo durante 3 s ·
`chill` % de chance de atordoar por 1 s · `moved` % se a bomba foi chutada/socada/lançada · `solo` % se era a única bomba em campo ·
`mounted` % montado · `shield` golpes absorvidos por sala · `revive` por run · `healRooms` ganha 1 coração a cada N salas limpas ·
`luck` % de prêmio raro · `rerolls` por run · `choices` opções a mais em relíquias · `sparks` % de faíscas ·
`gold` % de moedas · `startGold` moedas no começo · `interest` moedas por sala vencida · `discount` % na loja (negativo = mais caro) ·
`thorns` dano em quem encosta em você · `startBomb` 1 = começa com uma bomba especial sorteada · `startRelic` · `startEgg` ·
`pop` dano nos vizinhos (1,6 casa) quando o inimigo cai · `wealth` % por moeda na bolsa (até 50) · `rush` % nos primeiros 15 s da sala ·
`streak` % por inimigo derrubado em até 4 s do anterior (até 5) · `feast` 1 coração a cada N inimigos · `coinPull` casas de alcance do ímã de moedas ·
`cull` % de vida abaixo da qual o inimigo cai na hora (não vale para rivais) · `lumber` % por bloco quebrado na sala (até 15) · `shatter` % em atordoados ·
`wail` segundos em que todos os inimigos ficam atordoados quando você é atingido (metade nos rivais) · `trophy` % por elite ou chefe vencido na run ·
`bulwark` 1 = quebrar armadura dá 1 escudo a quem não tem · `payback` % por 6 s depois de ser atingido · `harvest` % a cada 5 inimigos da run ·
`poise` % por sala da run sem dano · `swift` % por ponto de velocidade acima da inicial (até 8) · `plague` 1 = o fogo de `burn` passa aos vizinhos de quem cai · `spill` moedas que caem da bolsa a cada golpe ·
`kick` `punch` `glove` `line` `blockPass` `bombPass` `fullFire` = 1 liga a habilidade.

Mundo (maldições/oficina): `enemyHp` % · `enemySpeed` % · `enemyCount` a mais por sala · `enemyArmor` pontos de armadura em todos ·
`hiddenDoors` 1 = portas sem ícone · `noHearts` 1 = corações não aparecem · `dark` 1 = salas escuras ·
`grudge` % de inimigos que deixam uma bomba acesa ao cair · `skyfall` 1 = foguetes avisados a cada 10 s depois de 40 s de luta ·
`vendetta` % de velocidade para os que sobram a cada queda (até 4) · `undying` % de inimigos comuns que se levantam uma vez com metade da vida.

Modificadores (elite/chefe): `hp` % · `armor` pontos · `speed` % · `regen` pontos/s (só elites, nunca chefes) · `split` N menores ao morrer ·
`bombTrail` 1 = solta bombas periodicamente · `summon` segundos entre reforços · `shieldPhase` segundos entre escudos de 2 s ·
`rage` % de velocidade abaixo de metade da vida · `blink` segundos entre teleportes · `meteor` segundos entre explosões avisadas no chão ·
`frost` 1 = golpe... congela o jogador próximo por 0,6 s a cada 6 s, com aviso.

### Desbloqueios: `"contador:valor"`

Contadores do perfil: `runs` `deaths` `wins` `rooms` `best` (sala mais longe, 1..18) `kills` `elites` `bosses` `armorBreaks`
`fusions` `maxLevel` (bombas levadas ao nv 3) `chain` (maior reação) `flawless` (salas sem dano) `curses` `relics` (pegas)
`hearts` `refused` (prêmios recusados) `sparks` (ganhas no total) `movedKills` `critKills` `coopRooms`.

## Contrato: `rooms.txt`

Cada sala tem 11 linhas de 13 caracteres, depois `~` e outras 11 linhas de mecanismos (ou nada, se não tiver).

```
@ id=forest_crossing kind=normal worlds=1 min=1 max=2 size=6 effects=Rain note="o que a sala ensina"
.............
.#.#.a.a.#.#.
...
~
.............
```

`kind`: normal, elite, boss, e as calmas shop e gift (sem inimigos, blocos nem mecanismos; na loja a fila da mercadoria ocupa a linha do `R`). `worlds`: lista (1, 2, 3 ou `1,2,3`). `min`/`max`: salas em que pode aparecer. `size`: quantos inimigos cabem bem.
`effects` opcional: Rain, Snow, Heat, Darkness, Night, Thunder, Wind, Fish (separados por +).

Layout: `.` chão · `#` parede · `x` bloco quebrável fixo (raro, o jogo espalha os outros) · `+` casa que fica sempre livre ·
`1`..`4` início dos jogadores · `e` posição de inimigo comum · `h` posição de inimigo pesado/atirador · `E` elite · `B` chefe ·
`R` centro da recompensa · `D` porta (3 por sala). Tudo que não é parede ou bloco é chão andável.
Mecanismos: `.` ou um símbolo de `StageGimmick.cs` (as peças `large` ocupam uma área maior; veja `CustomLayout.cs`).
O gerador espelha a sala na horizontal e/ou vertical, girando os mecanismos direcionais.

### Regras obrigatórias (verificadas por `Tools/Roguelike/check_rooms.py` e pelo teste do Unity)

1. Todos os inícios, inimigos, recompensa e portas são alcançáveis SEM quebrar bloco e sem passar por mecanismo sólido.
2. Todo início tem fuga da própria bomba: a pelo menos 2 casas há uma esquina livre.
3. Inimigo a 5 ou mais passos de qualquer início. Inícios juntos (co-op entra pela mesma porta).
4. `R` tem 1 casa livre de cada lado na horizontal (3 pedestais). Portas longe entre si (3+) e longe dos inícios.
5. Os blocos são sorteados pela semente: 35% das casas livres, metade do padrão do modo batalha, sem itens. O caminho até portas, prêmio e elite fica aberto.
   A grade de 30 pilares é a base: no máximo 4 podem faltar, e nenhum corredor passa de 3 casas sem saída lateral.
6. Nenhum corredor sem saída com mais de 2 casas, exceto quando é a armadilha que a nota descreve.
