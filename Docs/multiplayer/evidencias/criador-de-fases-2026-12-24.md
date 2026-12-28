# Criador de fases e posição 22 do Battle Mode (24/12/2026)

> Desde 25/12/2026 as fases do jogador ocupam a posição 0 (cena `BattleMode_0`, protocolo 91). Veja [fases-22-23-2026-12-25.md](fases-22-23-2026-12-25.md).

## O que muda na rede

- Protocolo 89 em `OnlineVersionAuthenticator` e `supervisor.PROTOCOL`.
- `OnlineBattleSettings` leva `battleCustomStage`, o JSON da fase escolhida, só quando a posição 22 está selecionada. Todos os peers montam a mesma arena com `CustomArena.Populate` e a semente do snapshot. O servidor continua dono de dano, itens e mecânicas.
- As fases do dono da sala chegam ao servidor junto com o save dele, sem os tiles próprios. `CaptureRoomProgress`, que vai a todos, não leva a lista.
- A tela online recebe `customCount`, `customNames` e `customStage`. Os nomes e o desenho só vão com a lista aberta.

## Papéis e fluxo

| Papel | Comportamento |
| --- | --- |
| Offline e COM | Mecânicas nativas, com habilidades de COM escolhidas pelas peças da fase. |
| Servidor dedicado | Monta a arena sem desenhar efeitos. Autoridade de tudo. |
| Dono da sala | Escolhe em MINHAS FASES, com prévia. |
| Outro jogador | Vê a mesma lista e prévia no idioma dele e joga o mesmo mapa. |
| Entrada tardia | Não se aplica: a sala recusa entrada com partida em andamento, como nas outras arenas. |

## Execuções

- 17 arenas oficiais (3–9, 11, 13–21) convertidas em fases criadas, cada uma com servidor dedicado, dois clientes e quatro COMs: paredes, blocos e piso idênticos nos três processos, sem exceções, 60 FPS nos clientes.
- Sala real pelo lobby: dono escolhe a fase salva nos menus, amigo acompanha, partida com chuva e morte súbita. Mapa igual nos dois.
- Fase 12 convertida, com o carrinho passando pelos túneis: servidor e dois clientes com o mesmo mapa, sem exceções, 60 FPS.
- Fases aleatórias com 20 a 70 peças, todos os efeitos e regras sorteados, cinco COMs: sem exceções.

## Peças da campanha e regras novas (25/12/2026)

`StageHazards` (prefab `Mechanic 23`) reúne chão frágil, bloco móvel, buraco, eletricidade, bloco explosivo, bloco foguete, barril, iglu, pinguim foguete e tocha, os efeitos Trovoada e Ventania e as regras Terremoto, Fogo Crescente, Último Suspiro e Chuva de Itens. `Mechanic 24` é a escuridão da 3-4 (`WorldBlackoutRenderer`).

- O servidor decide e aplica o efeito. Cada decisão vai em um `BattleFeedback` de tipo 17, com o ato em `steps`. O cliente só repete a apresentação e a troca de tiles; dano, bombas e itens são do servidor.
- Quem recebe o retrato da partida depois recebe também o ato `Restore`, com as casas alteradas.
- O protocolo continua 89, porque a versão 88 ainda é a última publicada.
- COMs: `BattleModeComStageHazardsAbility` prevê a reação em cadeia dos blocos explosivos e para onde o vento leva as bombas, e usa o vento para entregar bombas. O terremoto encurta o pavio previsto e impede novas bombas durante o tremor. Choques, foguetes, barris, raios e o último suspiro chegam por `BattleArenaWarnings`.

| Execução | Resultado |
| --- | --- |
| Servidor dedicado e dois clientes, com quatro COMs: peças da campanha; peças com noite, trovoada e ventania; peças com as quatro regras; dois boilers; arena 21 | Paredes, blocos e piso iguais nos três processos no início, sem exceções, 60 FPS. No fim, veja abaixo |
| Um COM contra um jogador parado e invulnerável, 100 s, para cada peça e regra | Sobreviveu em todas. A mistura de todas falhou uma vez em quatro |
| Um COM em fases aleatórias (100–104), 80 s | Sobreviveu em quatro de cinco |
| Cinco COMs em fases aleatórias (110–115) | 60 FPS, sem exceções |

Os testes acharam e corrigiram um laço sem fim na previsão da reação em cadeia, que congelava o jogo com vários blocos explosivos.

A comparação do mapa no fim de partidas de 75 s mostrou outro erro: blocos quebrados por foguetes, raios e blocos explosivos às vezes continuavam na tela dos clientes. A explosão do cenário era disparada pelo `BombController` de uma montaria, que não tem `NetworkBombFx`. Agora a fonte é sempre um jogador e `StrikeTileForEffect` informa o bloco. Depois disso, seis execuções de 75 s (peças com efeitos duas vezes, só peças e três misturas aleatórias) terminaram com o mapa igual e sem bloco faltando.

O item de um bloco destruído não nasce mais quando um bloco da morte súbita cai na casa durante a animação (`NoItemIsBornInsideOfAFallenBlock`).

## Quarta avaliação

O avaliador jogou as peças e regras novas sem travamentos. Sete sinais que confundiam foram ajustados e vistos no jogo: o placar acompanha o Fogo Crescente, o buraco tem desenho próprio, o chão frágil mostra a placa, as marcas de alvo aparecem por cima do iglu e das moitas, uma seta mostra o lado da ventania, a Noite tem ícone de lanterna e a primeira tocha lembra de ligar a Noite. Depois disso, duas partidas online de 60 s (0-2 e 30-9) terminaram com o mapa igual nos três processos.

## Testes

- Suíte EditMode completa: 3151 de 3181 passaram, com uma falha (`OldSaveKeepsPixelPerfectFullscreenAndBlackBars`). Ela já existia: o padrão de `SavedVideoSettings.displayMode` mudou para 1 em `fadb0b8c6` e o teste espera 0. Os demais são ignorados pela própria suíte.
- Gates Python: `Tools/Ci` 245 e `Tools/RoomDirectory` 19, todos passaram.

## Limites

- As arenas oficiais convertidas foram comparadas só no início da partida.

- Tudo em loopback no mesmo PC. Sem WAN e sem host jogando.
- Tiles próprios não são enviados: os outros veem o tile padrão.
- Desempenho no R36H não medido.
- As músicas novas não foram ouvidas por uma pessoa.

## Toque, piso frágil e Louie invisível (25/12/2026)

- **Botões de toque no editor.** Os botões do jogo agora aparecem no criador de fases. Em telas largas ou em pé ficam fora da imagem. Em telas próximas de 4:3, onde a cobririam, começam desligados. O menu da fase tem BOTÕES DE TOQUE para ligar e desligar. O dedo que está num botão não desenha.
- **Rolagem.** Arrastar em qualquer ponto de uma lista longa (dedo ou mouse) move a lista, e a barra também pode ser puxada. A peça só é escolhida ao soltar sem ter arrastado.
- **Piso frágil.** O buraco ficava sólido com o jogador a menos de 0,8 tile, e o teste de passo passava a recusar qualquer direção. Agora espera o jogador sair, como na campanha. O bloco empurrado segue a mesma regra. Quem decide é o servidor (`StageHazards`), sem mudar mensagem nem protocolo (91).
- **Louie invisível.** Uma montaria solta podia morrer (bloco da morte súbita, carrinho) durante o pulo de montar, e o jogador terminava montado em nada. Durante o pulo ela não é mais alvo como montaria solta, e se mesmo assim morrer o jogador cai a pé.

Execuções:

- Jogo, toque simulado por `Touchscreen` virtual: 2400x1080, 1600x720, 1280x720, 1280x960 e 540x1080. Conferidos direcional, A, B, START, menu, lista por dedo e mouse, barra e escolha por toque.
- Jogo: 18 paradas a distâncias de 0,06 a 1,06 tile do piso que quebra; o jogador saiu em todas.
- Online, servidor dedicado e dois clientes com quatro COMs, na mesma máquina: 22 (variantes 1 e 3, até 0:32) e fase criada na posição 0. Paredes, blocos e piso iguais nos três nas leituras finais das partidas longas, sem exceções.
- Suíte EditMode completa no código final: 3219 aprovados e 1 falha já conhecida (`OldSaveKeepsPixelPerfectFullscreenAndBlackBars`); Python 245 e 19.
- Testes novos: `MountThatDiesUnderTheJumpLeavesTheRiderOnFoot` e `BrokenFloorWaitsUntilThePlayerCanStillWalkAway`.

Limites: sem aparelho Android real, R36H, controle físico ou rede com perda. O caso do Louie foi reproduzido em teste automático, não numa partida online ao vivo; nela a posição do jogador diante do piso também não foi forçada.

## Louie invisível na fase 21, GrampaBomber e telas (26/12/2026)

- **Louie invisível, causa principal.** A minhoca mordia a montaria diretamente, porque ela também é um `MovementController` abaixo do jogador. A montaria morria sem avisar quem estava em cima, que continuava montado em nada. A correção de 25/12 cobria só a morte durante o pulo. Agora `PlayerMountCompanion.HurtPlayer` é o caminho único do dano da minhoca, da eletricidade e das peças do criador: durante o pulo não fere, montado tira a montaria, a pé fere o jogador. Barril e bola de neve ignoram a montaria ocupada. Se ela morrer por outro caminho, o servidor desmonta o jogador (`DropDeadMount`).
- **GrampaBomber** é a recompensa do Boss Rush no Fácil, offline e online. Saves que já tinham tempo no Fácil o recebem ao carregar. Ele usa o oitavo e último bit da máscara de personagens: mesmo formato, protocolo 91. A próxima recompensa exige ampliar o tipo.
- **Só apresentação:** foguete sai por trás do pinguim, esquilos da miniatura 22, fade no criador de fases, fundo verde do menu de arquivos e intro do título apenas na abertura do jogo.

Execuções:

- Suíte EditMode completa: 3223 aprovados de 3254 e duas falhas: a já conhecida (`OldSaveKeepsPixelPerfectFullscreenAndBlackBars`) e a cor de referência do menu de arquivos, mudada de propósito. A referência foi atualizada e os 26 testes dos arquivos tocados depois passaram. Python 245 e 19.
- Testes novos: `ArenaDamageTakesTheMountAndNeverLeavesAnInvisibleOne`, `GrampaBomberIsTheRewardOfAnEasyBossRushOfflineAndOnline` e `TitleIntroPlaysOnlyWhenTheGameStarts`.
- Jogo, fase 21, seis jogadores montados: nenhum jogador vivo ficou sem imagem em nenhum quadro.
- Online, fase 21, servidor dedicado e dois clientes com quatro COMs: duas rodadas de dano em seis montarias, 12 perdidas. Nenhum jogador vivo ficou sem imagem no servidor nem nos clientes. Paredes, blocos e piso iguais nos três, sem exceções.

Limites: loopback no mesmo PC. A mordida online foi aplicada pelo comando de teste no mesmo ponto de dano, não esperada da minhoca. Sem R36H, Android real, controle físico ou rede com perda. A recompensa online do Boss Rush foi verificada por teste automático, sem uma corrida completa com dois clientes.

## Aviso "não tem onde se esconder", 28/12/2026

O verificador só pensava na bomba deixada na casa inicial. Um canto com uma casa livre para cada lado era recusado, embora baste pôr a bomba em uma delas e se esconder na outra. Agora, quando a casa inicial não serve, ele testa as casas até onde o jogador consegue andar e mantém livre o caminho encontrado. Um corredor reto sem saída continua recusado.

Servidor, clientes e editor usam o mesmo `CustomLayout`. Teste: `AnElbowBesideTheStartIsEnoughToHideFromABomb`, que repete a fase enviada por um jogador. Sem partida online nova para esta mudança; o comportamento dos COMs nesses cantos não foi medido.

Blocos ao lado do jogador, mesma data: as quatro casas em volta de cada início perdiam também os blocos desenhados pelo autor. Agora só os blocos aleatórios ficam longe; o desenhado permanece. Teste: `BlocksOfTheAuthorStayBesideEveryStart`, com os seis inícios.
