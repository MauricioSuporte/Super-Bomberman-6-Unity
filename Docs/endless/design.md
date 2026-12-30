# Modo infinito (Endless)

Rodadas sem fim: o objetivo é chegar o mais longe possível. É um modo separado do Roguelike, com cena própria (`EndlessHub`), estado, HUD e recorde próprios. Funciona offline com 1 a 4 jogadores e online como sala cooperativa (`OnlineRoomMode.Endless`).

## Regras

- Valem as regras do Normal Game: uma explosão tira uma vida, os blocos escondem itens e o que foi coletado fica para a rodada seguinte.
- O jogo começa com o básico e uma vida. Quem cai volta na rodada seguinte com o que tinha ao entrar. A partida acaba quando todos caem.
- O último inimigo cai sem aviso e sem som: o som do portal basta. O portal abre no centro da arena (ou na casa livre mais perto, longe de quem está em pé). O jogador recolhe os itens com calma e entra quando quiser. Entrar no portal faz o mesmo que no fim de uma fase do Normal Game: todos dançam, ninguém controla mais nada e a tela apaga em 0,6 s (`EndlessRun.LeaveSeconds`). Só a música de fim de fase não toca. A próxima rodada já começa jogando. Em grupo, o primeiro a entrar leva todos. Quem entra fica preso no centro do portal, como no jogo normal.
- Depois de sofrer dano o jogador fica 140 quadros (2,33 s) sem poder ser atingido (`CharacterHealth.PlayerHitSeconds`, igual em todos os modos).
- Cada rodada começa com 3 s de proteção: um inimigo rápido na mesma linha derrubava o jogador antes de ele olhar a sala.
- O tempo corre até alguém entrar no portal, porque coletar itens também fortalece.
- Morrer depois de vencer a rodada encerra a partida, mas a rodada conta.
- A cada 10 rodadas há um bomber rival. A cada 3 muda o cenário: 16 biomas em ordem sorteada pela semente (`EndlessRooms.BiomeOf`), sem repetir antes de todos passarem. A dificuldade não depende do bioma. A rodada 8 de cada dezena é no escuro, quando o desenho da sala permite.

- Um coração a cada 10 rodadas, numa delas ao acaso (`HasHeart`).
- No escuro, todo inimigo mostra os olhos (`EnemyEyes`, `StageEditor/Eyes.json`).

## Salvar e continuar

"Salvar e sair" na pausa, ou fechar o jogo, guarda o momento exato, com o mesmo sistema do Roguelike (`QuickDirector`, `RogueSave`): vida, itens, montaria, inimigos, blocos e o que eles ainda escondem, itens no chão, bombas, tempo e o portal, quando já abriu. O salão mostra Continuar e Nova partida. Ao voltar, o jogo espera na pausa.

- Há uma partida guardada só, em `endless-run.dat`. Uma vida perdida é gravada na hora, e a partida some quando todos caem.
- Continuar é a mesma partida: o recorde conta uma partida e só os inimigos novos (`EndlessRecord.counted`).
- Online quem guarda é a máquina do dono da sala (`endless-run-online.dat`). A sala abre o salão para todos, e o dono começa ou continua (`RogueRunAsked`, `RogueRunAnswer`). O grupo precisa ter o mesmo tamanho. O servidor confere tudo o que recebe.

## Quem cai

Com dois jogadores ou mais, o salão oferece Modo Normal e Modo Fácil (`EndlessState.easy`). No Fácil quem cai volta na rodada seguinte. No Normal volta depois de um rival, a cada 10 rodadas, se alguém estiver de pé.

## Música

O salão, as quatro músicas das rodadas e a do rival são próprias (`Tools/Roguelike/make_endless_songs.py`). No automático mudam a cada 3 rodadas. No menu de pausa o jogador escolhe outra; online quem escolhe é o servidor, e a escolha viaja em `EndlessState.song`.

## Dificuldade (`EndlessRooms`, `EndlessRun`)

| O quê | Como cresce |
| --- | --- |
| Orçamento de inimigos | 4 + 0,55 por rodada, mais 45% por amigo |
| Quantidade | 4 + 1 a cada 6 rodadas, mais 1 por amigo, até 12 |
| Tipos | 3 por rodada; os caros e os de outros mundos entram aos poucos |
| Velocidade | +2% por rodada, até +75% |
| Comportamento (`EnemyTemper`) | rodada 17: viram em toda bifurcação; rodada 33: perseguem quem está a até 4 casas |
| Vida | +1 a cada 40 rodadas, até +3 |
| Rival | níveis Easy (rodadas 10 e 20), Normal (30 e 40) e Hard (50 em diante), com 3 vidas e mais uma a cada dois rivais |

Os desenhos vêm de `rooms.txt`, do Roguelike, com `RogueRooms.Raise`. A semente define tudo.

## Pântano

Inimigos comuns morrem com a mesma fumaça e o mesmo som do Roguelike (`RogueFoeBody.DiesInSmoke`). Os que se dividem mantêm a própria morte.

No chão da fase 3-3 (tema 20) a rodada fica debaixo da água: azul que vai e volta, bolhas e cardume (`Effect.Underwater | Effect.Fish`).

## Dano e montaria

Todo dano tira primeiro a montaria e só depois um coração (`CharacterHealth.TakeDamage`, `PlayerMountCompanion.TakesHit`), venha de fogo, contato ou máquina.

## Inimigos que atiram

Param 0,5 s antes do disparo (`EnemyMovementController.TakeAim`, `AimSeconds`). Um golpe ou um atordoamento nesse tempo cancela o tiro. Vale em todos os modos.

No chão da arena 8 (`QuickRooms.Swamp`), nos dois modos, jogadores, montarias, bombas e inimigos ficam com água até o joelho. É o mesmo efeito da fase 3-1; a altura está em `QuickRooms.Knees`.

## Recorde

`EndlessRecord`, no perfil pessoal, guarda separadamente o melhor resultado sozinho e em grupo: rodadas vencidas e, no empate, o menor tempo. Online, cada jogador grava no próprio perfil.

Vencer a rodada 30 libera o Bonsaber Bomber para todos da partida (`PersonalAchievementEvent.EndlessRoundWin`). Um recorde antigo de 30 rodadas ou mais já conta.

## Online

`EndlessRun.State` viaja em `CoopSessionState.endless` e só o servidor escreve nele. O dono da sala escolhe entre jogar de novo e sair, com a mesma mensagem do Roguelike (`RogueChoice`).

Online os mecanismos da arena rodam só no servidor. Desenho, chão e som chegam prontos aos clientes (`IsCoopStage`); as mensagens que os mecanismos trocam no Battle Mode são ignoradas aqui, menos o tremor da câmera e o clarão da caldeira.

## Validar

`RoguePlayCheck -rogueMode endless -roguePlayers N` joga rodadas iniciais, com rival e tardias. `python Tools/Roguelike/smoke_online.py --mode Endless` usa um servidor e dois clientes. `EndlessEditModeTests` cobre 40 rodadas por semente.
