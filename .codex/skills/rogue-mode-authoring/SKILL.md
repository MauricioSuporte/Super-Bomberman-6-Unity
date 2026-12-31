---
name: rogue-mode-authoring
description: Crie, ajuste, balanceie ou revise o modo Roguelike do Super-Bomberman-6-Unity. Use para salas, inimigos, elites, chefes e modificadores, artefatos, maldições, bombas e fusões, passivas dos personagens, oficina, progressão, telas do modo, música e sincronização online das runs. Não se aplica a fases da campanha nem a arenas do Battle Mode.
---

# Modo Roguelike

Leia o AGENTS.md, o [contrato offline/online](../../../Docs/multiplayer/contrato-validacao-offline-online.md) e o [design do modo](../../../Docs/roguelike/design.md). O design define os formatos dos dados. Para salas, leia também o [estudo de level design](../../../Docs/roguelike/level-design.md); para números, o [estudo de progressão](../../../Docs/roguelike/progression.md).

## Onde fica cada coisa

| Mudança | Arquivo |
| --- | --- |
| Textos, passivas, artefatos, maldições, oficina, modificadores | `Assets/Resources/Roguelike/content.json` |
| Números gerais (vida por sala, faíscas, dano por item) | `Assets/Resources/Roguelike/balance.json` |
| Inimigos, elites, visuais dos mundos | `Assets/Resources/Roguelike/enemies.json` |
| Salas desenhadas | `Assets/Resources/Roguelike/rooms.txt` |
| Ícones e bombas fundidas | `Tools/Roguelike/make_art.py` gera `RogueSheet.png` e `FusedBombs.png` |
| Efeitos da arena | `Tools/Roguelike/make_effects.py` gera `RogueEffects.png`; uma linha por `RogueArt.Effect`. Em Play Mode: `-rogueMode effects` |
| Música | `Tools/Roguelike/make_song.py` (salão) e `make_stage_songs.py` (mundos e chefes) e `make_endless_songs.py` (modo infinito) geram os `.ogg` em `Assets/Sounds` |
| Sons | `Tools/Roguelike/make_sounds.py` gera `Assets/Sounds/Roguelike`; `RogueHud.Listen` toca em cada peer a partir do estado |
| Estado e regras da run, prêmios e portas | `RogueRun.cs` |
| Luta, prêmios no chão, portas, perigos | `RogueDirector.cs` |
| Vida, armadura, barra e truques | `RogueFoeBody.cs` |
| Cálculo de dano | `RogueCombat.cs` |
| Níveis e fusão das bombas | `RogueBombs.cs` e os ganchos `Rogue` em `BombController.cs` |
| Telas | `RoguePages.cs`, `RogueHud.cs`, `RogueHubController.cs`, `RogueText.cs` |

## Regras que não podem quebrar

- `RogueRun.State` é o único estado que viaja. Só quem decide (`NetSync.ShouldSimulateLocally`) escreve nele. Toda mudança passa por `RogueRun.Changed()`: a revisão nova redesenha a sala e envia o estado aos outros.
- O desenho da sala sai da semente. Use `RogueRooms.Dice(seed, sala, uso)`, com um número de uso próprio, para tudo que os outros peers precisam prever. `Random` só serve para decisões que o servidor aplica sozinho.
- Um inimigo que pode surgir durante a luta precisa estar em `RogueDirector.Helpers()`. Sem isso, o catálogo online não tem os sprites dele.
- Bônus de dano somam entre si. Só o crítico multiplica. Uma carta nova que multiplica quebra o balanceamento.
- Vida em pontos: a explosão base tira 10, e uma camada da barra vale 40. O tamanho da barra é fixo.
- Depois do último inimigo ninguém morre. Prêmio e porta são momentos seguros.
- Toda morte grava a run uma vez (`RogueRun.Count`) e mostra o desbloqueio mais perto. Cada jogador online grava no próprio perfil; o dono da sala empresta o dele para a run.
- Bomberman comum não tem passiva. Nenhum artefato é livre no começo.
- Conteúdo novo entra nos quatro idiomas (en, pt, es, ja).
- Chave de efeito nova: acrescente em `RogueStat`, aplique em um só lugar e descreva no design.

- Inimigo escolhe o primeiro passo no `Start`, antes de os blocos terem colisão. `EnemyMovementController.CheckFirstStep` olha de novo; mantenha isso para inimigos novos.
- Som que nasce do estado da run é local em cada peer (`RogueHud`). Som de um golpe no chão, que só o servidor conhece, sai por `RogueDirector.Hear` e o servidor o reenvia. Nunca use os dois para o mesmo som.
- Nunca cause dano sem figura e som antes. Uma marca no chão sozinha não explica nada.
- Em português e espanhol a palavra é "partida", nunca "run". O teste `OnlyEnglishSaysRun` cobra isso.
- `RogueRooms.Raise` e `SetBoss` também servem ao modo infinito ([design](../../../Docs/endless/design.md)). `QuickRooms.Active` vale para os dois modos; `RogueRun.Active` só para este.
- O bomber chefe relê vida e velocidade do estado salvo. Mude os dois lugares.
- O chefe não pisca nem se divide: truque novo só recebe `"boss": true` se funcionar nele.

## Desenhar uma sala

1. Escreva primeiro a nota: que decisão a sala pede ao jogador. Sem resposta, não desenhe.
2. Leve o olhar dos inícios para a ameaça e dela para o prêmio. Dê ao menos duas rotas e uma saída para cada bomba.
3. Parta da grade clássica de 30 pilares e encaixe nela um só motivo simétrico. Corredores paralelos foram reprovados. Não desenhe blocos: `RogueRooms.Scatter` espalha 35% das casas livres.
4. Um mecanismo principal por sala. Mostre-o longe do perigo antes de exigi-lo.
5. Rode `python Tools/Roguelike/check_rooms.py`. Ele testa a sala nos quatro espelhos, a grade, os corredores e a semelhança com as outras. Depois veja as salas no `RoguePlayCheck` com `-rogueRooms a,b,c`.

Barril e porta da caldeira não funcionam espelhados na vertical. Inimigos com meia cintura na água e os que só levam dano por 2 s depois do salto ficam de fora.

## Validar

1. `python Tools/Roguelike/check_rooms.py` e `python Tools/Roguelike/simulate.py --check`. Depois de mexer em números, rode `simulate.py` e compare as medianas com o alvo do estudo.
2. `RoguelikeEditModeTests` junto com a suíte completa do contrato, e as duas suítes Python.
3. `RoguePlayCheck` (menu Tools > Super Bomberman 6 > Roguelike) atravessa uma run no Play Mode, mede o dano real de uma bomba e salva fotos. `-rogueMode bombs` testa cada bomba de verdade, `builds` testa a tabela de fusões, o L+R de HML e os efeitos que vivem na sala, `title` vai do título ao modo e `play` deixa robôs lutarem. Use `SB6_SAVE_DIRECTORY` para não tocar no save do jogador.
4. Servidor dedicado com dois clientes: prêmio, voto da porta, queda de um jogador, chefe, fim da run, "jogar de novo" pelo dono e saída.
5. Peça a nota do agente `rogue-judge` e corrija o que ele apontar antes de entregar.

Novo recurso visual em `Assets/Resources/Roguelike` ou inimigo novo: regenere os catálogos em Tools > Super Bomberman 6 > Online > Refresh Co-op Scene Catalogs. Mudança em `RogueState` ou em mensagens exige subir `ProtocolVersion` e `PROTOCOL` juntos.

## Armadilhas dos dois modos

- Uma cena sem `EventSystem` deixa os botões da tela do Android mortos. Toda cena nova de menu chama `MobileControlsRoot.EnsureEvents()`. Confira com `-rogueMode touch`, que toca nos botões desenhados.
- As salas do Roguelike também servem ao modo infinito (`EndlessRooms`). Mexer em `RogueRooms.Raise` muda os dois.
- `-rogueMode lab` testa iglu, buraco, bola de neve, pinguim e os dois chãos frágeis numa arena vazia; `seats` testa a escolha de personagens.
- Ao testar um menu, use dispositivos virtuais (`InputSystem.AddDevice`). Teclas sintéticas pulam os bloqueios de entrada e já esconderam um menu que só respondia ao toque.
- Recompilar com o Editor em Play interrompe um `RoguePlayCheck`. Não edite `Assets` enquanto ele roda.
