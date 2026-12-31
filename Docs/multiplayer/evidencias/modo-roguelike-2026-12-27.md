# Modo Roguelike, 27/12/2026

Regras e dados: [../../roguelike/design.md](../../roguelike/design.md). Protocolo 94 no cliente e no supervisor (a primeira entrega usou o 93).

## O que viaja

- `RogueRun.State` é o único estado do modo na rede. O servidor escreve, os clientes leem. Cada mudança sobe `revision`.
- A sala nasce da semente. Prêmios, portas e avisos são sprites comuns, copiados pela captura do co-op.
- Cada peer grava a run uma vez no próprio perfil. O dono da sala empresta o progresso dele para a run.
- Predição e rollback não mudaram. A velocidade mínima cai dois passos só durante uma run, igual em todos os peers.

## Execuções

Windows 11, Unity 6000.7.1f1, árvore de trabalho sobre `aa379c568`, tudo em loopback.

| Papel | O que foi feito | Resultado |
| --- | --- | --- |
| Offline, 1 jogador | `RoguePlayCheck` atravessou as 18 salas com três sementes: 3 elites, 3 chefes, maldições, fusão, vitória, menu | Atendido, zero erros |
| Offline, 4 jogadores | Mesma travessia com quatro bombers, votos de porta, pausa com as builds | Atendido, zero erros |
| Offline | `-rogueMode bombs`: alcance 5/10/12 (a raia tem 13 casas), 2/3/4 blocos destruídos, demora 1/0,75/0,5 s, quiques, ordem Power e Pierce, cópias da fundida em casas distintas | Atendido |
| Offline | `-rogueMode title`: do título até o modo, com teclas | Atendido |
| Offline, robôs | Um e dois robôs lutando de verdade, até o primeiro chefe | Salas terminam; o robô é fraco e não mede dificuldade |
| Online | Servidor dedicado e dois clientes, 12 salas: elite, chefe, maldições, derrota, "jogar de novo", saída (`smoke_online.py`) | Atendido em loopback, com 12 salas, duas runs e zero diferenças entre os clientes |
| Testes | EditMode: 1829 aprovados, 0 falhas. `Tools/RoomDirectory` 39, `Tools/Ci` 249, `check_rooms.py` e `simulate.py --check` | Atendido |

## Defeitos achados e corrigidos na validação

- Um portal de aventura e um relógio podiam nascer escondidos nos blocos.
- O chefe voltava a 1 de vida logo depois de entrar, porque o bomber relê a vida salva.
- Aberto direto pela cena do modo, só o primeiro de quatro jogadores aparecia.
- Todo chefe era o Bomberman, por causa do filtro de personagens bloqueados das fases criadas.
- Um inimigo empurrado para fora da arena deixava a sala sem fim. Agora ele volta em 6 s.

## Segunda rodada: salas, sons, chefes e inimigos

Árvore de trabalho sobre `aed44c0e0`, protocolo 94.

| Papel | O que foi feito | Resultado |
| --- | --- | --- |
| Offline, 1, 2 e 4 jogadores | `RoguePlayCheck -rogueMode tour` com várias sementes, todas as salas vistas em imagem | Sem erro do jogo. O único erro contado é uma exceção da busca do próprio Editor (`SearchDatabase`) |
| Offline, chefes | Tratores no mundo 1, terremoto no 2 e vento no 3, esperados e vistos na luta | Atendido |
| Offline, inimigos | Elites chegam perto do jogador; ninguém nasce andando para dentro de um bloco, fora os que voam ou atravessam blocos; todos somem em fumaça | Atendido |
| Online, 12 salas | Servidor dedicado e dois clientes: elites, chefes, maldições, derrota, "jogar de novo", saída | Atendido em loopback, zero diferenças entre os clientes |
| Online, 18 salas | A mesma dupla até a tela de vitória, com neve no mundo 3 | As 18 salas foram atendidas. A sonda acaba com erro porque espera um prêmio depois do último chefe, que não existe; o que vem depois da vitória não foi exercitado |
| Testes | EditMode: 1833 aprovados, 0 falhas. `check_rooms.py`, `simulate.py --check`, `Tools/RoomDirectory` e `Tools/Ci` | Atendido |

Online, os tratores foram vistos na tela de um cliente. O terremoto e a rajada de vento não: o chefe cai antes deles na sonda. Os dois usam as mensagens que as fases criadas já usavam.

## Terceira rodada: duelo, cantos, água e toque

Árvore de trabalho sobre `e97672602`, protocolo 95.

| Papel | O que foi feito | Resultado |
| --- | --- | --- |
| Offline, 4 jogadores | `RoguePlayCheck -rogueMode tour`, 18 salas com os quatro nos cantos | Atendido |
| Offline, 1 jogador | `-rogueMode extras`: menu de debug, montaria, primeiro chefe (11 a 13 bombas em 45 s), 2 itens na luta, Search atrás do chefe | Atendido |
| Offline, toque | `-rogueMode touch`: toques sintéticos no direcional e no botão A desenhados na tela, nos menus do Roguelike e do infinito | Atendido no Editor. Antes os menus não tinham `EventSystem` e nenhum botão respondia no Android |
| Offline | `-rogueMode title`: o menu com sete modos | Atendido |
| Online | Servidor dedicado e dois clientes, 12 salas, elite, chefe, derrota, nova run, saída | Atendido em loopback |
| Testes | EditMode completo: 3326 testes, 3296 aprovados. Três falhas vinham de um teste que não conhecia o campo novo do chefe e foram corrigidas. `OldSaveKeepsPixelPerfectFullscreenAndBlackBars` já falhava antes, fora deste trabalho. `Tools/RoomDirectory` 39, `Tools/Ci` 249, `check_rooms.py` e `simulate.py --check` | Atendido, com a falha anterior anotada |

O menu de debug online só é aceito por um servidor de homologação. Não foi exercitado num servidor de homologação real.

## Quarta rodada: uma bomba, um poder

Árvore de trabalho sobre `6abbcd013`, protocolo 96.

| Papel | O que foi feito | Resultado |
| --- | --- | --- |
| Offline | `RoguePlayCheck -rogueMode bombs`: Search primeiro e Control depois; o botão só detona a segunda; a primeira estoura no próprio pavio; fusões | Atendido |
| Offline | `-rogueMode seats`: personagem aberto só neste modo, escolha guardada à parte, roupas com L e R | Atendido |
| Offline | `-rogueMode extras` com controle e teclado virtuais: menu de debug abre e fecha com L+R, muda valores e fecha com B | Atendido. Antes só o toque funcionava: a leitura das teclas parava enquanto o próprio menu estava aberto |
| Offline | `-rogueMode tour`: 18 salas, pausa, cartão de nível, decorações do gelo, telas nos quatro idiomas | Atendido |
| Online | Servidor dedicado e dois clientes, 12 salas, elite, chefe, derrota, nova run | Atendido em loopback, 13 salas |
| Testes | EditMode completo: 3333 testes, 3306 aprovados. `OldSaveKeepsPixelPerfectFullscreenAndBlackBars` já falhava antes. `Tools/RoomDirectory` 39, `Tools/Ci` 249, `check_rooms.py` e `simulate.py --check` | Atendido, com a falha anterior anotada |

O cartão do Discord não foi visto no cliente real: as seis imagens novas de `Docs/discord` precisam ser enviadas ao portal do Discord com o nome do arquivo como chave.

## Quinta rodada: moedas, loja e sala do item

Árvore de trabalho sobre `15f02880d`, protocolo 97. Viajam a mais em `RogueState`: a parada (loja ou item), o preço de cada oferta e as moedas de cada jogador. A compra é decidida pela autoridade; o cliente só mostra.

| Papel | O que foi feito | Resultado |
| --- | --- | --- |
| Offline | `-rogueMode tour -rogueFrom 4 -rogueTo 6`: porta da loja, sala calma, sem moedas não compra, fogo não toca nas ofertas, compra na hora, acordos depois do prêmio do chefe | Atendido |
| Offline | `-rogueMode bombs`: ordem das bombas, Search que só persegue, fusões | Atendido |
| Offline | `-rogueMode corners`: curvas ao lado de pilares nas velocidades 3, 1, 0 e -1 | Atendido, 28 de 28 em cada velocidade. Antes da correção: 27 de 28 na 0 e 18 de 28 na -1 |
| Offline | `-rogueMode tour -rogueFrom 10 -rogueTo 11`, com um e com quatro jogadores: sala do item grátis e chefe | Atendido. Antes da correção as duas voltas paravam |
| Online | Servidor dedicado e dois clientes, 13 salas, loja no mundo 1 e item grátis no mundo 2 | Atendido em loopback, mesmas ofertas e moedas nos dois clientes |
| Testes | EditMode dos modos Roguelike, infinito, sala online e catálogo: 1185 aprovados. `Tools/RoomDirectory` 39, `Tools/Ci` 249, `check_rooms.py` e `simulate.py --check` | Atendido. O EditMode completo não foi repetido nesta rodada |

Defeitos achados nesta rodada:

- Abaixo da velocidade base nem todo passo anda um pixel inteiro. Nesses passos vazios o assistente de curvas era abandonado e a centralização puxava o jogador de volta ao pilar. A correção fica em `MovementController`, o mesmo código da previsão do cliente e do servidor; curvas com essa velocidade não foram medidas online.
- Quem pisava num prêmio no mesmo quadro em que outro jogador coletava o seu precisava sair e voltar. A surpresa agora conta a oferta, e não o lugar.
- O painel nunca mostrava menos que 1 de velocidade, então a maldição de -2 parecia não fazer nada.
- O elite recebia a pressa dos inimigos comuns (50%) além de perseguir o tempo todo, e chegava a 3,6 casas por segundo contra 3,5 do jogador inicial.

## Ajustes de 28/12/2026

Mesma árvore, protocolo 97. O estado enviado aos clientes não mudou. `StageHazards` ganhou o aviso `Spring`, para o trampolim se mexer em quem não decide o jogo.

| Papel | O que foi feito | Resultado |
| --- | --- | --- |
| Offline | `-rogueMode polish -rogueRooms forest_springs`: faíscas no salão, L/R na coleção, 2,5 s de imunidade, trampolim (4 casas ao lado, 5 acima), dano por quicada, teia branca, cartão da bomba, 29 sorteios de portas, item único do duelo, inimigos parados no fim | Atendido |
| Online | Servidor dedicado e dois clientes: 13 salas, depois duas vezes 3 salas com derrota e nova partida | As duas de 3 salas: OK. Na de 13 salas, a primeira amostra da sala 1 (0,5 s após carregar, primeira carga depois do build) veio antes dos desenhos nos dois clientes; as outras 12 salas corretas |
| Testes | EditMode Roguelike, infinito, sala online, catálogo e editor de fases: 1332 aprovados. `Tools/Ci` 249, `Tools/RoomDirectory` 39, `check_rooms.py`, `simulate.py --check` | Atendido. EditMode completo só na pipeline |

Sem medição online: pulo do trampolim, dano por quicada e parada dos mecanismos no fim da partida.

## Ajustes de 28/12/2026, segunda rodada

Mesmo protocolo 97: nenhuma mensagem nem SyncVar mudou. O retorno usa `ServerFinishRevengeReturn(forceRespawn: true)`, o mesmo do Easy.

| Papel | O que foi feito | Resultado |
| --- | --- | --- |
| Offline | `-rogueMode hunts`: Search contra inimigo que anda de um lado ao outro, com e sem teia ao lado; nove teleportes e voos do Mageko; queda com vida extra, volta, passo, queda final | Atendido: 0,7 s até o alvo sem voltar, nenhum quadro dentro de parede, 25% do tempo no ar, volta em 2,7 s com bombas e fogo |
| Online | Servidor dedicado e dois clientes, 13 salas; na sala 2 cada jogador cai uma vez com vida extra e volta, visto pelos dois clientes | Atendido em loopback |
| Testes | EditMode Roguelike, infinito, sala online, catálogo e editor de fases: 1336 aprovados. `Tools/Ci` 249, `Tools/RoomDirectory` 39, `check_rooms.py`, `simulate.py --check` | Atendido. EditMode completo só na pipeline |

Sem medição online: caminho da Search com atraso de rede e o Mageko. Quem cai em buraco não tem animação própria de volta: levanta na casa livre mais perto.

## Ajustes de 28/12/2026, terceira rodada

Protocolo 98: mensagens para guardar e continuar uma partida, e máscara de personagens de 16 bits.

| Papel | O que foi feito | Resultado |
| --- | --- | --- |
| Offline | `-rogueMode resume`: sair e continuar no meio da luta, duas vezes seguidas, com prêmios no chão, contra o elite, contra o rival e depois dele; queda final apaga o que foi guardado | Atendido |
| Offline | `tour` (loja: cada item mostra o que faz), `menus` (conquistas), `endless` (Bonsaber só na rodada 30), `faroh` (elite a 3 casas, chamas alcançam o jogador, recua 6 de 6 vezes), `polish` (portas sem cobrir outra porta, prêmio ou setas) | Atendido |
| Online | Servidor dedicado e dois clientes, 13 salas: na sala 2 a sala é guardada, os dois veem a pergunta, só o dono responde, a partida volta em pausa no mesmo momento e o que foi guardado some na derrota | Atendido em loopback |
| Online | Modo infinito, 11 rodadas: o prêmio da rodada 30, pago pelo servidor, chega aos dois clientes e o da 29 não | Atendido em loopback. O prêmio foi disparado pela checagem, sem jogar 30 rodadas |

Entrar na porta ou no portal do modo infinito agora começa a dança de fim de fase, com comandos travados e sem a música nem o som "Stage Clear" do portal (`tour`, `endless`). A espera voltou a 0,25 s no Roguelike e 0,6 s no modo infinito: os 3 s do Normal Game deixaram o ritmo lento na versão de HML. Medido: 0,28 s da porta à sala seguinte (`tour`) e 0,7 s do portal à luta seguinte (`endless`). Fusão ao vencer o rival de uma porta de bomba especial: `fusion`, offline; online ela segue no mesmo estado enviado pelo servidor, sem partida própria. Depois de um golpe o jogador fica 140 quadros sem ser atingido, em todos os modos: 2,33 s medidos em `faroh`; fora do Roguelike coberto só por EditMode. O aviso de conquista segue a escala da tela nos três tipos (`toast`).

Sem medição online: som da troca de portas, elite faraó e textos da loja. O som e os textos saem do estado que cada cliente já recebe; o faraó e as chamas são decididos no servidor, como antes.

O que não volta exato ao continuar: o ataque em andamento de um inimigo recomeça, os relógios dos mecanismos da arena e o fogo já aceso não são guardados. A partida online fica na máquina do dono da sala e pede o mesmo número de jogadores.

## Ajustes de 28/12/2026, quinta rodada

Protocolo 100: a sala abre o salão do modo para todos (`RogueRunAsked.kept`, `RogueRunAnswer` com dificuldade e oficina, `RogueFaceWanted`), estado com quem caiu (`fallen`).

| Papel | O que foi feito | Resultado |
| --- | --- | --- |
| Offline | `-rogueMode bombs`: níveis das bombas, quicadas normais, chute da fundida deixa bombas novas, acionada só fica avermelhada; `slots`: interrogações | Atendido |
| Online | Servidor dedicado e dois clientes desenhados, 7 salas: salão, continuar, nova partida, visual repetido trocado, jogador 1 fora das salas 3 a 6 e de volta depois do chefe, seta só no próprio jogador, tratores sem parada nem salto | Atendido em loopback |
| Online | Modo infinito, 10 rodadas, salão e seleção de personagens | Atendido em loopback |
| Online | `smoke_online.py --mode Endless --gimmicks`: trilha de pólvora acesa, vulcão com três sons, bloco no buraco, foguete e pinguim, com fotos dos clientes | Atendido em loopback |

Causa dos mecanismos quebrados: o cliente recebia o desenho do servidor e também acordava a própria cópia, desligada, que ficava parada na tela.

Sem execução nesta rodada: inimigo contra jogador sobre a bomba com atraso real de rede (a regra tem teste automático), caldeira e terremoto no online, WAN, Android, PortMaster, Linux e macOS.

## Desbloqueios e builds novas de 29/12/2026

Protocolo 102: `RogueState.reroll` e `RoguePlayer.feed` entram no estado da partida. Bombas por metas, oficina com mais níveis, 12 artefatos, 10 lados de maldição, setas longe dos jogadores, tabela de fusões e L+R que libera tudo em HML.

| Papel | O que foi feito | Resultado |
| --- | --- | --- |
| Regras | EditMode, cinco classes do contrato | 1922/1922 |
| Python | `Tools/RoomDirectory` 39, `Tools/Ci` 254, `check_rooms.py`, `simulate.py --check` | Sem falhas |
| Offline | `-rogueMode builds`: tabela, L+R, atordoar ao ser atingido, moedas que caem e voltam, estouro, fogo que passa, inimigo que se levanta, foguetes com aviso, setas a 5 casas ou mais em 13 posições de uma sala | Atendido |
| Online | Servidor dedicado e dois clientes sem imagem, 7 salas: setas a 6 casas dos dois jogadores, mesma célula e mesmas portas nos dois clientes antes e depois da troca | Atendido em loopback |
| Online | Modo infinito, 10 rodadas, mesmo ensaio | Atendido em loopback |
| Offline | `extras`, `sums` e `polish -rogueRooms forest_springs` | Atendido. `polish` achou uma porta encostada em prêmio; corrigida e repetida. `extras` depende de sorte: em três voltas, uma ficou sem item no duelo e outra sem a Search alcançar o rival |

A correção das portas (`RogueDirector.Place`) é posterior ao ensaio online, que não foi repetido com ela.

Sem execução online: cada artefato e maldição novos (rodam só no servidor e usam os desenhos já enviados), bombas bloqueadas pelo dono da sala com perfis diferentes, L+R numa build de HML real, sala com três ou quatro clientes, WAN, Android, PortMaster, Linux e macOS. O atalho foi provado no Editor. A curva das bombas vem da simulação, não de pessoas.

## Ajustes de 29/12/2026, protocolo 103

48 artefatos e 44 maldições, caveira com dois itens, terremoto com bombas que piscam, indicador de posição no início, bomba do elite no nível 2, Pierce fundida sem limite, coleção e oficina na pausa, oficina gravada no começo da partida, fumaça no Modo Infinito, molduras espelhadas e bloco do deserto da 3-4.

| Papel | O que foi feito | Resultado |
| --- | --- | --- |
| Regras | EditMode, oito classes, com as molduras | 2113/2113 |
| Regras | EditMode, três classes, depois da troca do bloco do deserto | 225/225 |
| Python | `Tools/Ci` 254, `Tools/RoomDirectory` 39, `simulate.py --check` | Sem falhas |
| Offline | `-rogueMode shelves`: abrir, folhear e fechar a coleção na pausa, nada à venda, faíscas gastas depois sem efeito na partida, rival, maldição e portas | Atendido |
| Offline | `-rogueMode endless`: 9 rodadas, com a fumaça dos inimigos | Atendido |
| Online | Modo infinito, servidor e dois clientes sem imagem, 10 rodadas, 50 fumaças vistas em cada cliente | Atendido em loopback |
| Online | Roguelike, servidor e dois clientes desenhados, 7 salas: terremoto, caveira, bomba do elite, portas depois do rival, coleção na pausa em cada tela | Atendido em loopback |

O ensaio online achou as portas fechadas depois do rival quando todos já tinham escolhido a maldição (`RogueRun.Settle`). Corrigido e repetido.

As nove molduras (5, 6, 9, 11, 12, 14, 15, 17 e 18) e o bloco do deserto foram conferidos em imagem montada dos arquivos, não em uma partida.

Sem execução online: Pierce fundida, chute mais fácil, Yellow Louie com R, com a Rubber e com a Power, e cada artefato e maldição novos. WAN, três ou quatro clientes, Android, PortMaster, Linux e macOS também não.

## Ajustes de 30/12/2026, protocolo 103

Linha de bombas que explode junta, Power Bomb chutada que atordoa inimigos por 0,25 s no Roguelike, montaria antes do coração, parada antes do disparo, bola de neve sobre a primeira linha, iglu em peças, Modo Infinito debaixo da água, chutes que não saem sozinhos. As arenas 22 e 24 e os desbloqueios estão em [../../fases-de-batalha.md](../../fases-de-batalha.md) e [arenas-22-24-2026-12-30.md](arenas-22-24-2026-12-30.md).

| Papel | O que foi feito | Resultado |
| --- | --- | --- |
| Regras | EditMode, onze classes; repetido depois das últimas correções | 2194/2195. A falha (`CodesPublishedInTheFirstVersionStillOpenTheSame`) é anterior |
| Python | `Tools/Ci` 254, `Tools/RoomDirectory` 39, `simulate.py --check` | Sem falhas |
| Offline | `-rogueMode warnings`: quatro bombas em linha explodem no mesmo quadro, também com o botão da Control; atordoar por 0,25 s; Heli, Icicle, IceTower, JellyFish, PoyoTank, Grein, Pygmin e FishMan param cerca de 0,5 s antes do disparo; rodada debaixo da água | Atendido |
| Offline | `-rogueMode lab`: bola de neve, iglu, pinguim e pisos em gelo e floresta | Atendido |
| Online | Roguelike 7 salas e Modo Infinito 10 rodadas, servidor e dois clientes | Atendido em loopback |

O modo `warnings` achou a Power Bomb chutada sem efeito nos inimigos comuns. Corrigido e repetido. Faroh, Electro e JellyFishSB3 não dispararam no ensaio: a parada deles foi conferida só no código.

Ímãs do Gelo nas ruas (`ice_magnet_hall`, `ice_polar_axis`): `check_rooms.py`, EditMode e `-rogueMode magnets`, em que os quatro da primeira puxam a bomba. Sem conferência específica online.

Personagens: Tiny Bomber ganha dano pela velocidade (`swift`, calculado no servidor; `TheTinyBomberHitsHarderTheFasterItIs`), Big Bomber sem loja mais cara, Grampa Bomber abre com 8 salas sem dano. Sem conferência específica online.

Korobokkuru (fase 3-5, sala 3; também no Roguelike e em fases criadas) sofre dano se pousa sobre chama: teste `KorobokkuruIsHurtByAFlameWhereItLands` com o prefab real. O servidor decide; sem conferência específica online.

Quicada da borracha atordoa o rival e tira um item, no máximo a cada 1,2 s: `-rogueMode juggle`, 4 arremessos, 4 atordoamentos, 4 itens. Sem conferência específica online.

Borracha fundida chutada pela Yellow Louie deixa cópias onde vira (`YellowLouieKickAbility`, no servidor): `-rogueMode warnings`.

Linha de bombas como cadeia (`BombController.CountLine`, no servidor): EditMode e `-rogueMode warnings`, também com a Control. Textos das 42 fusões medidos nos quatro idiomas, na pausa e na coleção.

Prêmios que não prendem ninguém (`RogueDirector.PrizeCells`, só onde a partida é decidida): EditMode e `-rogueMode polish`, 21 posições do jogador, 3 delas cercadas por blocos.

Dash da Black Louie empurra e atordoa o chefe bomber, e o chefe montado nela empurra os jogadores (`BlackLouieDashPushAbility.CanPushPlayer`; companheiros seguem atravessados). Servidor decide; a previsão do dono usa a mesma consulta. EditMode `BlackDashStopsAtTheRivalOfAnAdventureAndPassesCompanions` (seleção com 2192 testes, todos aprovados em 30/12/2026) e `-rogueMode shove`: 2 tiles, atordoado, sem atravessar. Validação com servidor dedicado e dois clientes pendente.

Soco da Red Louie atordoa o chefe bomber por 1 s, e o chefe montado nela atordoa os jogadores (`AdventureSession.AreRivals`, no servidor; o cliente só prevê o gesto). `-rogueMode shove`. Validação com servidor dedicado e dois clientes pendente.

Chance de dano dobrado na pausa (`RogueCombat.CritChance`): cada tela calcula a partir do `RogueRun.State` recebido, sem mudança de protocolo. `-rogueMode crit`, 0% e 45%, quatro idiomas vistos em imagem. Sem conferência específica online.

Search + Magnet fundidas (`MagnetBomb.Attract`, chamado por `SearchBomb`): a trava que protege a Search dos ímãs também parava o ímã dela. `-rogueMode pulls`: Magnet comum e as seis fusões, inimigo a 7 casas, todas chegam em cerca de 1,3 s; a Search + Magnet ainda contorna uma quina. O servidor move e transmite como os outros puxões. Sem conferência específica online.

Maldições já pegas por alguém do grupo não voltam na partida (`RogueRun.FreshSides`, no servidor): EditMode `ACurseThatSomebodyTookDoesNotComeBack`. O chefe do mundo 2 não tem mais terremoto (`EveryWorldHasItsAirAndTheRivalsTheirDanger`).

Aviso do vento: cinco setas (`StageHazards.WindArrow`), desenhadas por cada tela a partir da mesma mensagem `Act.Gust`, sem mudança de protocolo. `-rogueMode wind`: as quatro direções no chefe do Gelo, vistas em imagem. Vale também para o vento do criador de fases. Sem conferência específica online.

Sala 1 com duas escolhas (`RogueRun.Settle`, no servidor): bomba especial sem portas, depois bomba, fogo, velocidade e 2 habilidades com as portas. O estado que já viajava basta, sem mudança de protocolo. Em 31/12/2026: EditMode, 2023 testes aprovados, nenhum sobre este fluxo; `-rogueMode tour -rogueTo 1` com 1 e 2 jogadores locais, visto em imagem. `smoke_online.py` passou a conferir as duas ofertas nos dois clientes, mas ainda não foi executado: validação com servidor dedicado e dois clientes pendente. `polish` e `extras` executados depois, com as duas escolhas.

Portas que não trancam prêmio (`RogueDirector.Gates`, só onde a partida é decidida, sem mudança de protocolo): EditMode com 40 sementes da sala 1 e 2, 3 e 5 prêmios, e `-rogueMode polish`. Validação com servidor dedicado e dois clientes pendente.

Crítico com dano próprio (`RogueCombat.CritDamage`, no servidor; cada tela calcula o número da pausa a partir do `RogueRun.State`) e efeitos em quadros prontos (`RogueArt.Effect`), copiados aos clientes como os outros desenhos da arena, com o catálogo `Stage_Custom` atualizado. `-rogueMode effects` e `crit`, vistos em imagem. Em `polish`, a conferência das molas falhou porque a sala sorteada (`shared_pinwheel`) não tem molas. Validação com servidor dedicado e dois clientes pendente.

Chefe com Control Bomb que ficava parado (`BattleModeComController`, `BattleModeComControlBombAbility`): a IA contava a própria bomba como prestes a explodir, não achava tempo de sair do fogo e esperava uma explosão que só ela aciona. Agora sai como de uma bomba com pavio, volta por cima da bomba recém-solta, detona antes de ir ao próximo bloco e, nas salas, presa sem saída, detona depois do tempo de um pavio. O chefe das salas também decide ao entrar em cada casa da rota; antes passava da esquina e ficava indo e voltando. `-rogueMode control`, 36 s de luta em três chefes do mundo 2 (a pé, Blue e Pink): antes, 1 bomba e até 35 s parado; depois, 10 a 16 bombas e no máximo 2,6 s parado, em duas execuções. A IA roda no servidor, sem mudança de protocolo. Validação com servidor dedicado e dois clientes pendente.

Sem execução online: linha de bombas, atordoamento, parada antes do disparo e chutes corrigidos. Eles rodam no servidor; os chutes também na simulação do dono, coberta por EditMode.

## Limites

- A saída de um jogador online leva a sala de volta ao lobby, como nos outros modos cooperativos. O que a run rendeu fica gravado.
- R36H, Android, macOS, controle físico e WAN: sem execução.
- A curva de progressão vem de simulação com um modelo de jogador estimado, não de pessoas jogando.
- As músicas e os efeitos foram medidos (volume, emenda do loop), não ouvidos.
- Três ou quatro clientes online ao mesmo tempo: sem execução.
