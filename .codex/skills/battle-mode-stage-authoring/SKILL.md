---
name: battle-mode-stage-authoring
description: Crie, adapte ou revise arenas e variantes do Battle Mode em Super-Bomberman-6-Unity. Use para BattleMode_N, layouts e spawns P1–P6, blocos aleatórios, mecânicas de arena, seleção e miniaturas de variantes ou adaptação de uma referência do Super Bomberman 5 Recomp. Não se aplica a fases da campanha nem a ajustes isolados de COM.
---

# Arenas do Battle Mode

Leia o AGENTS.md da árvore atual, o contrato em `Docs/multiplayer/contrato-validacao-offline-online.md` e as skills irmãs de Unity, Online e Prediction. Consulte [o mapa de integração do Battle](../super-bomberman-6-unity/references/battle-mode.md). Para investigar o SB5, leia [como o Recomp separa mapas, spawns e regras](references/sb5-recomp.md).

## Antes de desenhar

- Localize a cena real em `Assets/Scenes/BattleMode_N.unity`, o controlador da mecânica e seu parcial de rede, a entrada no build, o prefab BattleModeSystems, o catálogo do menu, as regras e o desbloqueio. Confira overrides de spawn, células do piso, colisores, borda, sombras, objetos e posições em coordenadas de mundo. Não confunda o índice da fase com o ID da variante.
- Para uma fase existente, conserve a cena e sua mecânica em todas as opções. Para uma fase nova, confira também limites de índices, catálogo de miniaturas, save, HUD, COM, pausa e fluxo de volta. Não amplie limites globais só para criar variantes.
- Parta de cinco escolhas, Original e quatro alternativas. Preserve a identidade da Original. Dê às demais formações e rotas próprias. Compare os **conjuntos de seis casas** antes do shuffle. Trocar P1 por P2 na mesma formação não cria outra abertura. Preserve exceções intencionais, como os spawns da Normal Zone derivados da referência.
- Especifique o que fica fixo, o que varia por rodada e como a mecânica atua nas novas posições. Em Bomb Zone, mantenha a mira e os disparos periódicos de `BattleMode2FallingBombController` inclusive no Alvo. Em arenas com trilhos, esteiras, portais ou buracos, preserve células funcionais, rotas e destinos seguros. O preenchimento retangular de Bomb Zone não serve automaticamente para pisos especiais.

## Montagem e spawns

Use `Assets/Scripts/BattleMode/BattleArenaLayout.cs` como fonte comum da partida, prévia e testes. Estenda `Stage`, `HasVariants`, `Current`, `Spawn`, `IsWall`, `IsReserved`, `PlacementCells` e `Populate` conforme necessário. Confira todo argumento de fase, inclusive métodos com padrão 1. Preserve posições em `PlayersSpawner.ResolveSpawnPosition` e `GetResolvedSpawnPosition`. O shuffle de jogadores ativos é aplicado uma única vez pelo fluxo existente.

Para as arenas regulares atuais, use 13 colunas × 11 linhas sem a borda. A origem lógica é o canto superior esquerdo. A célula Unity é `(-7 + x, 4 - y, 0)`. Confira a Grid real antes de reutilizar essa transformação. Em Bomb Zone, o desenho de cada alternativa embute as posições e saídas.

| Símbolo | Uso |
| --- | --- |
| `#` | Pilar fixo. Inclua todas as interseções de x e y ímpares. |
| `.` | Casa elegível para sorteio. |
| `+` | Piso garantido, curva de fuga ou passagem livre. |
| `1` a `6` | Uma ocorrência de cada slot inicial, sempre livre. |

Rode o verificador na raiz antes de abrir o Unity. Ele aceita vários rascunhos UTF-8 de uma mesma arena, sem aspas ou borda, ou as quatro máscaras BombZone atuais.

```powershell
python .codex/skills/battle-mode-stage-authoring/scripts/check_layout.py Assets/Scripts/BattleMode/BattleArenaLayout.cs
```

- Depois de remover todos os destrutíveis, cada janela 2×2 deve conter pelo menos um indestrutível. Verifique conectividade de todo o piso. Se a arena depende de transporte, modele o caminho real e teste a travessia.
- No pior sorteio, trate cada ponto como bloqueado e os outros cinco spawns como ocupados. Plante a primeira bomba sem sair do spawn. Procure por BFS ortogonal uma casa fora da linha **e** da coluna da bomba em até cinco passos, sem atravessar a bomba de novo. Prefira dois ou três. Teste P1–P6 mesmo quando houver menos jogadores. A inspiração é `tools/coop4_check.py` do SB6 SNES. O critério local é mais estrito por exigir a bomba no início do caminho.
- Sorteie sem reposição fora das reservas. Mantenha folga real para que sementes diferentes alterem o conjunto ocupado. Hoje a montagem deixa pelo menos seis candidatas vazias. Compare conjuntos, não só a ordem. Verifique se há espaço para o pool de itens configurado.
- Em `GameManager.Awake`, monte antes dos objetos ocultos. Em `Start`, respeite quantidades, sombras, limites, colisores e itens. A variante Só itens pertence à fase 1, índice 4. Ela inicia com zero destrutíveis e 75 coletáveis no chão. Use `StartsWithItems(stage, variant)` e preserve o caminho de montarias. Nunca aplique essa regra a toda quinta opção.

## Pólvora da fase 3

Em `PowderZone`, mantenha os seis dígitos do layout como fonte dos spawns, inclusive na Original. A cena usava posições personalizadas para P5 e P6. Deixe os overrides desligados e confirme as posições resolvidas no jogo. Para testar rascunhos com o verificador, substitua A–H por pontos em cópias temporárias. Isso força a busca a evitar a pólvora. Calcule a capacidade de blocos separadamente usando só os pontos do desenho real.

As letras seguem a ordem serializada de `powderGroundTiles`. A/B são retas superior e inferior, C/D são laterais esquerda e direita, E/F/G/H são curvas superior esquerda, superior direita, inferior direita e inferior esquerda. Feche um único circuito com saídas recíprocas. Preserve a lista de tiles ignorados pelas sombras. Compare a pintura do Ground, a prévia, a consulta de COM, as chamas, as áreas de dano e o piso restaurado. Revalide a geometria serializada de segmentos se mudar a Original. Nenhum sorteio ou abrigo obrigatório deve depender de uma casa do trilho.

## Molas da fase 4

Em `SpringZone`, S indica o tile de mola usado pelo controlador no Ground e o ícone vermelho e azul na prévia. A Original tem 11 molas e mantém P5 em (-3, -2) e P6 em (1, 0) no mundo. Deixe os overrides de cena desligados. Para verificar os rascunhos, substitua S por ponto em cópias temporárias e recalcule o número de candidatas reais sem incluir as molas. Mantenha duas casas + adjacentes a cada mola, independentes dos spawns. A fuga da primeira bomba precisa funcionar sem salto.

Confira `CopySpringWorldPositions` e `CopyLandingWorldPositions`, também usados pela IA. Compare o Ground e os spawns com os marcadores do menu. Use o cenário de teste `-load-test-launchers arena` com servidor dedicado e dois clientes para conferir saltos autorizados e devolução de controle. O controlador já trata as animações e o sorteio de destinos na autoridade.

## Esteiras da fase 5

Em `ConveyorZone`, use `> v < ^` para a saída inicial de cada casa, R para inverter o sentido e F para alternar velocidade. As setas seguem a grade de cima para baixo. `ConveyorStep` devolve o deslocamento no mundo, com Y positivo para cima. Os comandos e as esteiras devem ficar livres de blocos, spawns e fugas obrigatórias. Para validar a fuga com o script de rascunhos, substitua esses seis símbolos por pontos em cópias temporárias.

Cada casa de esteira tem um único antecessor e sucessor ortogonal. É possível montar vários circuitos independentes. Os dois comandos atuam em todos. A paleta da cena começa pelas retas para direita, baixo, esquerda e cima, seguidas das curvas em sentido horário a partir do canto superior esquerdo. Curvas para a esquerda invertem os quadros da animação. Preserve o caminho da campanha e a sincronização de fase de `BattleMode5ConveyorController.Network.cs`.

Valide `TryGetConveyorMotion` nas duas direções e velocidades, confira a orientação do Ground em cada curva e compare os dois clientes com a autoridade. Na miniatura use as setas do estado inicial, setas duplas para inversão e raio para velocidade.

## Setas da fase 6

Em `ArrowZone`, use `> v < ^` para setas fixas e `R D L U` para setas que giram 90° no sentido horário por impacto. As letras correspondem às mesmas quatro direções. Na Original, `ArrowCell` também faz os quatro spawns dos cantos compartilharem as setas fixas da cena antiga. Os marcadores desses jogadores ficam deslocados para a borda da prévia. As setas redirecionam bombas chutadas e não empurram o jogador. Para validar a fuga em rascunhos, troque os símbolos de seta por + e confira a capacidade real contando só os pontos.

Coloque setas giratórias em cruzamentos livres nos quatro sentidos após a quebra dos blocos. Reserve a saída inicial. Confira os tiles animados, as sombras e a cor diferenciada após cada quarto de volta. A prévia mostra o sentido inicial. Chutes, COM e Louie amarelo devem consultar o sentido atual no controlador.

Mantenha no máximo 16 setas giratórias por variante com o formato atual de `ArrowState`. O servidor transmite dois bits de direção absoluta por seta em ordem de leitura. Valide semente da rodada, variante, revisão e ausência de simulação local de impactos nos clientes. Confira uma volta completa após quatro impactos e a imutabilidade das setas fixas.

## Portais da fase 7

Em `PortalZone`, B, R e G indicam os portais azuis, vermelhos e verdes. Cada cor forma um par alinhado ou os quatro cantos de um retângulo. A Original mantém o circuito azul da cena. A montagem converte a ordem de leitura em sentido horário e separa os destinos por cor. Preserve a sequência serializada de `Stage_3-4`, que compartilha o controlador.

Deixe duas saídas + por portal e reserve o pouso da bomba três casas após o destino, na direção do portal seguinte da mesma cor. Confira todas as entradas com `TryGetClockwiseDestination` e `TryGetBombPortalTrajectory`. Use pontos no lugar das letras em cópias temporárias para verificar a fuga sem teleporte. Os portais também impedem o plantio de bombas. Os três tiles animados devem ficar na lista de exceções de sombra da cena e usar os quatro quadros da cor correta.

Compare o piso com as cores da miniatura e os destinos usados pela IA. Exercite o fluxo online com `-load-test-launchers portal7` nos dois clientes e no servidor dedicado, verificando a devolução do controle após sair do portal.

## Áreas alagadas da fase 8

Use os tiles animados de água da 3-1, com sombra da borda superior e sombra da madeira abaixo dos pilares. Mantenha as três águas na lista de exceções das sombras. A chuva usa a câmera da arena e as coberturas de Ground, Destructibles, Indestructibles e Roof para posicionar respingos. Confira a submersão de jogadores, bombas e montarias.

Na máscara, O reserva o centro de um arbusto com furo e T o de um arbusto fechado. A variante fixa os nove tiles de cada arbusto durante toda a rodada. Mantenha o quadrado 3×3 dentro da arena, sem sobrepor outro arbusto nem esconder um spawn. O índice de cada par TopGrass segue a ordem de leitura no Roof. Confira que os sprites ficam estáveis no servidor e nos dois clientes. Na prévia, o centro azul indica a abertura.

## Carrinho da fase 9

Em MinecartZone, S é a estação fixa. Siga > v < ^ até retornar a S ou chegar a X. Em L, R e U, siga para esquerda, direita ou cima no trajeto principal. O botão B seleciona a ramificação para baixo. Ambos os caminhos permanecem visíveis com o ramal inativo escurecido. Preserve o trajeto em andamento até o desembarque. O servidor envia a seleção atual e a próxima em cada snapshot.

A ordem de groundShadowIgnoredTiles é Trail_0 a Trail_6 seguida de trilhoBrinquedo_9, _7, _0 e _8 da fase 12 para paradas rumo a leste, sul, oeste e norte e os dois estados do botão. Reserve estação, primeiro passo, botão, curvas, desvio, paradas e as casas de desembarque. Sorteie destrutíveis também sobre as retas. Use BattleMode9_destructible_6 sobre o trilho e BattleMode_9_0 fora dele, ambos com opacidade integral. O carrinho espera no batente até o próximo embarque e refaz o ramal de volta. Aplique uma mudança pendente de destino na próxima saída da estação inicial. Reserve o desembarque da volta. Verifique a fuga sem depender do trilho, substituindo os símbolos por pontos no verificador.

Use -load-test-launchers cart9 no servidor e nos dois clientes. Compare CopyRailTiles, StationTile e ExitTile com a prévia e teste os dois destinos com o mesmo embarque. Verifique a quebra de blocos pelo carrinho, o salto a partir da última casa, o controle restaurado e a espera no batente e a viagem de volta. Preserve os caminhos da fase 12 e da campanha 3-2.

## Arenas equipadas das fases 10 e 11

- Compartilhe as cinco máscaras de PowerZone, sem blocos destrutíveis. Preserve o equipamento inicial e as cordas da 11. Apenas Fortaleza acrescenta pilares.
- Resolva a mecânica adicional com ArenaMechanic tanto no jogo quanto na miniatura e na IA. Fliperama usa duas setas fixas e duas giratórias da 6 com saídas livres. Cruzamento usa as posições originais da 7 com pares diagonais azul e verde. Sobreponha os quadros recortados ao piso original sem substituir o Ground.
- Bombardeio usa uma mira sincronizada e deriva os dois outros alvos com SalvoTarget em linhas e colunas diferentes. Mantenha as três casas livres de pilares e indique as três miras na prévia. A fase 2 mantém um único alvo.

## Estações e portais da fase 12

Use PortalRails em BattleArenaLayout. A a K seguem a paleta da cena com trilhoBrinquedo_0 a _9 e CartPortal. A, H, I e J são batentes com partida para leste, norte, sul e oeste. B e C são retas. D a G são curvas. Cada um dos quatro trajetos precisa de uma curva e um portal K. Preserve o desenho original junto com as rotas serializadas da cena. Deixe os trilhos livres dos blocos opacos e mantenha os overrides de spawn da cena desligados. Reserve a casa atrás de cada estação com + e as fugas sem usar trilhos.

Nas variantes 3 a 5, ! seleciona o outro ramal. Use d ou g para alternar a saída horizontal e e para a vertical. Confira os dois caminhos em ReadPortalRoutes. O desenho usa as duas saídas com o ramal inativo escurecido. O botão também seleciona a estação de destino em PortalDestination. Durante a viagem, mantenha o trecho ativo até o desembarque e replique a escolha pendente pelos bits existentes do carrinho.

Confira a prévia, o estado dos dois ramais, a parada no batente e a devolução do controle offline e com -load-test-launchers cart12 no servidor e nos dois clientes. Use um perfil de teste com a fase desbloqueada. Preserve o bloqueio do jogo.

## Interruptores da fase 13

Em BlackoutZone, ! é um interruptor acionado por explosão. A Original usa a posição de mundo (-1, 0). As variantes têm de um a cinco interruptores, sem compartilhar linhas nem colunas. Reserve ao menos dois acessos livres por interruptor e valide a fuga sem passar por eles.

Mantenha os dois estados da luz nas posições 2 e 3 de groundShadowIgnoredTiles, na ordem tileA e tileB do SwapGroundTileBlackoutHandler. Todos começam em A com a arena escura. Cada acerto alterna a iluminação da sala e atualiza os demais interruptores existentes. O servidor decide a mudança. A fase 13 usa BlackoutView sem carregar o catálogo da campanha. PresentLightSwitches reflete o estado aprovado na apresentação dos clientes. Confira os tiles e o blackout em ambos os clientes e a lâmpada amarela no menu.

## Dinamites e ímãs da fase 14

MagnetZone usa D para dinamite, F para o PowerGround da 2-1 e < ^ > v para a direção inicial dos ímãs. A Original preserva três dinamites na coluna central e dois ímãs virados à esquerda. Cada ímã substitui um indestrutível ou adiciona um obstáculo. Reserve duas casas + à frente para a atração funcionar já no início. Confira a rotação por explosão e a sincronização dos ímãs nos clientes. Refaça a lista do controlador após montar as camadas.

A montagem lê a dinamite da cena na posição de mundo (-1, 3) antes de limpar os blocos. Mantenha o tile intensificador na primeira posição de groundShadowIgnoredTiles, o PowerGroundTileHandler com raio 10 e o GroundTileResolver da 2-1. As variantes 3 a 5 incluem a percepção de PowerGround dos COM. Marque os três tipos de tile na prévia. Teste a fuga sem usar dinamites, ímãs ou intensificadores.

## Grades da fase 15

Em GrateZone, O bloqueia o movimento mas deixa o fogo passar. # é o bloco metálico que interrompe a explosão. A Original usa 30 grades. Preserve a ordem de groundShadowIgnoredTiles com Hole_0 primeiro e o Indestructible da 2-5 em segundo. Só Hole_0 pertence ao PassThroughIndestructibleTileHandler e à lista de substituíveis da morte súbita. Mantenha a borda superior do piso sem projetar essa faixa sob os pilares.

Reserve casas + nos dois lados das grades para garantir ângulos de ataque mesmo no pior sorteio. Confira a diferença entre os dois tipos na miniatura. Teste com uma explosão sem perfuração nas duas barreiras e compare as posições no servidor e em dois clientes. Em Cruz de Fogo, a coluna central permite atravessar cinco grades seguidas.

## Fase 16 — Hopping Maze

- Em `HoppingMaze`, as pedras substituem a grade regular de pilares. Cada 2×2 precisa de uma pedra e a fuga inicial de cada jogador continua sendo a pé. Verifique a conectividade depois de quebrar os cogumelos incluindo saltos cardinais até a primeira célula livre, sem atravessar a borda.
- `MazeJumpAbility` é temporária. Y do SNES corresponde a `ActionC`. O servidor ou a partida local decide cada aterrissagem via `PlayerPushedOutOfInvalidTile`. Os clientes recebem os mesmos arcos do quique existente. Confira a HUD, o controle COM, o fim do salto e a morte súbita.
- A miniatura vem de `Assets/Resources/BattleMode/BM16 Miniature.png`. A textura Maze em `Assets/Tiles/BattleMode/16` fornece as bordas. Mushroom_0 é o bloco vivo e 1–4 são a destruição. Preserve Canopy na primeira fileira de grama, Shade abaixo das pedras internas e Hurry na morte súbita.
- Ao aumentar o catálogo, confira o tamanho serializado do menu, nomes, miniaturas, SaveData, SaveSystem, EditorBuildSettings e sincronização de seleção. Preserve os critérios das fases anteriores.

- Reserve ao menos uma aterrissagem livre em cada linha e coluna para as bombas de revanche. O primeiro arco dura 0,34 s com altura dupla e os demais 0,17 s. Montado, use o salto da arena somente diante de pedra. Em chão livre, Y pertence à montaria. A destruição do cogumelo dura 0,5 s no total.

- O componente `BattleMode16MushroomRespawn` na cena da arena 16 sorteia uma espera de 7 a 13 s por cogumelo a cada destruição, tenta novamente a cada 0,25 s se houver ocupação e anima os quadros 4→1 por 0,5 s. Apenas a autoridade aprova o retorno. `BattleFeedback` 6/7/8 replica prévia, cancelamento e restauração. Preserve o chão, o item já revelado e a prioridade da morte súbita.

- As COMs planejam o salto em `BattleModeComStage16MazeJumpAbility`, sobre `BattleModeComShortcutAbility`, que serve a qualquer arena com um atalho de fuga. A caminhada segura vem primeiro. Sem ela, uma BFS de até 5 células, com vetores estáticos e sem alocação, procura o salto que termina em célula sem ameaça. Montada, a COM só atravessa pedra. Saltos de passeio (2,5 s) exigem pouso sem perigo e com saída. Meça mortes por variante com e sem o planejador, a pé e montado, antes de mexer nos limites.

### Como validar uma arena com saltos e regeneração

1. Separe o teste de fuga inicial do teste de conectividade após a destruição. No primeiro, trate todas as posições sorteáveis e os outros cinco spawns como bloqueados. No segundo, avance até o primeiro pouso válido em cada direção. Teste também a bomba de revanche depois de todos os respawns. Reserve pelo menos uma casa por linha e coluna fora do sorteio.
2. No teste de Y, use o caminho real de entrada do dono, com direção simultânea, troca de direção e botão mantido. Confirme que o quique não deixa movimento bloqueado nem troca a direção para cima ao pousar. Espere a montagem terminar antes de testar a habilidade própria em chão livre e o salto diante de pedra. Verifique o ícone em fundos de equipes diferentes.
3. Ao criar variações de chão, revise as referências do GameManager, inclusive groundShadowIgnoredTiles. Preserve a primeira linha, a sombra dos pilares e o chão livre depois da remoção e do retorno de um bloco. A imagem viva não entra na sequência de quebra. Quatro quadros em 0,5 s correspondem a 0,125 s por quadro.
4. Confira a ocupação também no último instante da animação inversa. Inclua itens pendentes, montarias, jogadores com colisor temporariamente desligado, bombas, chamas e morte súbita. Ao cancelar, remova a prévia sem criar colisão e tente novamente sem novo sorteio. Compare os tempos de várias células na mesma explosão e verifique que só a autoridade sorteia.

## Fase 17 — Tractor Field

- Em `TractorField`, mantenha as sete colunas pares livres de pilares. As marcas no topo da prévia usam as duas colunas de entrada iniciais do controlador. As entradas seguintes excluem a coluna anterior e a do outro trator.
- Comece a primeira passagem na liberação da rodada, sem espera extra após o “Start”. O segundo trator entra 0,65 s depois do primeiro. Cada trator desce uma casa por segundo. Teste congelamento na pausa, reaparecimento em coluna diferente, saída dos dois na morte súbita e descarte dos visuais ao trocar a cena.
- A coleta acontece na extremidade inferior da fila. Cada bomba real sai do registro do dono e da rede uma vez. Devolva somente cargas consumidas. A fila usa somente SpriteRenderer em idle, sem física, pavio ou dano. Não colete bombas no ar ou na mão de um jogador.
- O servidor envia coluna, borda inferior, tamanho e ordem dos tipos de bomba da fila por `BattleFeedback` 9/10. Compare os dois clientes com o servidor durante a coleta, após a troca de coluna e ao entrar como espectador. Teste bombas consecutivas com o contador zerado, os dois donos e uma bomba na coluna vizinha.

### Visuais de objetos recolhidos

- Antes do despawn, capture o sprite idle e o identificador do prefab. Não mantenha bombas ativas, colisores ou referências à instância destruída para representar a carga. No cliente, resolva o prefab pelo catálogo do Mirror. Use a bomba comum como fallback quando faltar o identificador.
- Para a fase 17, `BattleFeedback.path` carrega até 11 IDs de prefab, três por vetor, em ordem de coleta. Preserve os 32 bits de cada ID. O primeiro slot fica junto ao trator. Aplique a fila completa em cada atualização, inclusive ao reutilizar renderizadores de uma passagem anterior.
- Teste uma fila mista iniciada por Power Bomb, uma bomba comum e outra especial. Compare os sprites nos dois clientes e confira o contador, o fim do pavio e a ausência de colisões. Teste também uma passagem seguinte com menos bombas.

## Fase 18 — Boiler Room

- Reutilize os tiles e os componentes da 2-2. Na máscara `BoilerRoom`, `O` é a porta central inferior do corpo 3×3. Reserve as outras oito células com `#`, o acionador `!` logo abaixo e a saída de vapor três células acima da porta. Há uma ou duas caldeiras por variante.
- Marque o trilho com letras minúsculas consecutivas a partir de `a`, em passos ortogonais. Apenas `.` recebe blocos sorteados. As pontas precisam terminar contra uma peça sólida na direção de saída do sprite. Prefira pilares ou a carcaça da caldeira para não depender do sorteio dos blocos. A direção da chama, o tile do chão e a prévia dependem dos vizinhos consecutivos, inclusive quando dois trechos passam lado a lado.
- A primeira bomba em qualquer acionador abre as portas e alimenta o ciclo compartilhado. Preserve o GroundTileResolver no grid, a referência explícita de ScreenRedOverlay e os tempos da 2-2. Valide a sucção, o aviso com vapor e som, o fogo e a repetição. No Battle Mode só a autoridade captura e cria colisões. As mensagens BattleFeedback 11 a 13 apresentam portas, aviso e trilho nos clientes.

- A abertura usa um SortingGroup na ordem 3, com o pivô deslocado em Y para cobrir a bomba e o fogo sem encobrir os sprites de jogadores ou montarias das ordens 4 e 5. O vapor fica na ordem 8.
- Os COMs compartilham BattleArenaWarnings por arena. Anuncie o trilho no aviso vermelho e os meteoros quando a marca aparecer. Atualize o tempo de perigo das bombas atingidas antes de calcular o alcance. Evite varrer a cena ou reconstruir mapas por jogador.
- Na morte súbita, BattleSuddenDeathController.IsClosedWithin informa se uma casa já fechou ou fechará em N segundos. A autoridade calcula uma vez por acendimento as casas do trilho apagadas e as envia em BattleFeedback.path, para os clientes desenharem as mesmas chamas. O vulcão da 19 continua ativo e descarta alvos que fecham antes do fim do impacto.

## Fase 19 — Volcano

- O antigo índice 20 foi migrado para 19, incluindo vitórias salvas. Use o retrato em BM19.png com olhos abertos.
- Preserve o piso sob os tiles transparentes da montanha. Mantenha Ground na ordem -1, abaixo de Indestructibles, para o piso não encobrir os tiles da morte súbita. As sombras do GameManager, inclusive groundShadowIgnoredTiles, seguem a 3-2. O calor da 3-2 vem de StageHeatDistortionRendererFeature, que escolhe o material pelo nome da cena. O objeto VolcanoHeatHaze da campanha está inativo e não deve ser copiado. Mantenha a altura de arco de 20 tiles, voo de 3 s e ganho de áudio 3 da campanha.
- Use os nove tiles animados e sólidos da 3-2. Na máscara `VolcanoField`, cada `O` representa o centro do vulcão, cercado por oito `#`. Posicione os olhos no centro e a origem dos disparos uma célula acima. Cada vulcão dispara cinco bolas de fogo. O segundo tem atraso inicial adicional de cinco segundos.
- Reutilize `Stage32VolcanoEyesAnimator` com os alvos restritos ao piso jogável. Os eventos BattleFeedback 14 e 15 sincronizam a abertura dos olhos e cada alvo escolhido pela autoridade. Uma réplica permanece sem autoridade durante a desconexão, inclusive se NetSync voltar a Offline com projéteis em voo.
- Valide os avisos de queda, impactos, destruição dos blocos e pausa durante o voo. Compare as sequências de alvos das duas réplicas com o servidor, incluindo as variantes com dois vulcões.

## Fase 20 — Coral Reef

- Usa os tiles e efeitos da 3-3. `BattleArenaLayout.ReefField` guarda as máscaras: `>` `^` `<` `v` são Water Cycles, `G` é Geyser e `C` é o centro de um coral sólido de 3×3. `BattleMode20ReefController` pinta conchas, sombras, rodas e coral e instancia os modelos inativos da cena. Cada peer monta os mesmos objetos. Só a autoridade empurra ou lança.
- Uma correnteza fica entre dois pilares, que viram rodas: anti-horária à esquerda do fluxo e horária à direita. Reserve a célula antes e a depois dela. Não coloque um geyser na linha reta da correnteza, porque os dois disputariam o jogador. Um pilar pode servir a duas correntezas se girar no mesmo sentido nas duas.
- O geyser lança quatro tiles e bloqueia explosões. O salto dá a volta pela caixa `Launch Bounds` da cena, passada em `SpringLauncher.ConfigureArena`, já que arenas não têm salas de campanha. Toda aterrissagem das cinco máscaras precisa cair em célula sem parede. Os testes conferem isso, as rodas e as linhas das correntezas.
- O voo do geyser usa `PlayerLaunchArc.LaunchKind.Geyser`: a altura diminui perto do HUD em vez de ser cortada, e a travessia sai da tela por um lado e entra pelo outro em 1,1 s. A troca de lado só pode acontecer com o jogador invisível nas duas pontas. Offline, servidor e clientes usam a mesma curva. No cliente dono, `CatchUpLaunch` mostra a decolagem e recupera o atraso de rede antes do pouso. Os geysers da campanha 3-3 continuam com a curva antiga.
- Chão na ordem -2, dispositivos na -1 e Indestructibles na 0, para a morte súbita cobrir os dispositivos. `Device` devolve `.` quando um tile sólido caiu sobre a célula.
- Bolhas de destruição e de ambiente usam `localOnly`: a arena cabe em uma tela e cada peer desenha as suas, sem tráfego. O fundo do mar (`BlueCameraEdgeOverlay`: tom azul com a luz da superfície em `Resources/StageAssets/Underwater` e o azul das bordas) escolhe a cena pelo nome. Ele é uma única camada por cima e nunca desloca a imagem: a antiga ondulação cortava a arte nas bordas e exigia uma cópia da tela inteira. Não volte a deslocar linhas da tela.
- As COMs contornam os dispositivos. `BattleModeComStage20ReefAbility` entra neles de propósito para fugir ou passear e segura a direção do lançamento, porque sem direção o geyser quica no lugar para sempre. O fogo para antes do geyser, então a célula dele conta como abrigo durante a carga. Um pouso vale quando nada queima na hora da chegada (`GetAbilityDangerAfter`), e uma correnteza só vale se cada célula do trajeto estiver livre na passagem. Entrar contra o fluxo também serve, porque arremessa a COM três células para trás. A busca só roda com perigo, sem saída a pé e com dispositivo a até seis células.
- O save ganhou a posição 20.

## Fase 21 — Pyramid

- Usa os tiles e efeitos da 3-4. `BattleArenaLayout.PyramidField` guarda as máscaras: `W` é o centro de uma pirâmide sólida de 3×3, `>` `^` `<` `v` são areia movediça e `+` é piso reservado. A mordida cai a duas células do `W` em cada direção, então reserve essas células. `BattleMode21PyramidController` pinta tudo em cada peer e cria uma minhoca por pirâmide.
- `Stage34BigWormHazard` atende a campanha e a arena. Na arena, `ConfigureArena` precisa rodar com o objeto inativo. O período é de 6 s, com 3 s de diferença entre duas minhocas. A autoridade escolhe a boca, avisa `ArenaWarnings` e envia o feedback 16 com `minhoca × 4 + boca`. O cliente só mostra a animação e toca o som. Mordida coberta por bloco ou parede é pulada.
- A areia usa `BattleMode5ConveyorController.ConfigureArenaTiles`, com a direção nos próprios tiles, a 1,25 tile/s. O caminho é lido uma vez. Sem areia (ORIGINAL), o componente fica desligado.
- A tempestade usa `Stage34SandstormEffect` com `localOnly`: cada peer desenha a sua, sem tráfego, e o servidor em batch não desenha nada.
- As COMs fogem das mordidas por `ArenaWarnings`. `BattleModeComStage21SandAbility` cobre a areia: evita ser arrastada para uma mordida, foge a favor do fluxo, solta bombas que a areia leva até um inimigo e às vezes pega carona até ele.

## Fases 22 e 23 — Frozen Zone e Electric Zone

- São desenhos do próprio editor. `BuiltInArenas` guarda cinco máscaras de texto por arena, com os símbolos de `StageGimmick`, e entrega um `CustomLayout` pronto. `CustomArena` monta a cena, e perigos, IAs, rede e prévia são os mesmos das fases criadas pelo jogador.
- `BattleArenaLayout.Drawn(stage)` diz se a arena é um desenho (22, 23 ou `CustomStage`). Nelas, `Current(cena)` devolve a variante sentinela `Custom`; o desenho certo vem de `battleModeStageIndex` e `battleVariant`. Para perguntar por uma variante sem cena, use `Spawn`, `IsWall` e `IsReserved` com o número da fase.
- Na 22, os dois bonecos de neve se alternam nos pilares (`StageTheme.otherWall`) e a base deles faz parte do piso logo abaixo (`wallFoot`). O gelo usa arte própria para piso frágil, rachado e buraco (`StageHazards.ice`). Os bichos e as árvores da borda são copiados da sala 1 da 3-5 pelo builder.
- Na 23, os postes do choque ocupam pilares, com o vão entre eles. A borda junta as máquinas laterais da 3-6 e outras da mesma folha no topo.
- `StageFrame.Part.turn` espelha uma peça da borda. O tema antigo `3-5` responde com o visual da 22, para não mudar fases já salvas.
- Para outra arena deste tipo: máscaras em `BuiltInArenas`, tema e borda no builder, nome em `StageText.arenas` e na cena do menu, variantes em `GameTextDatabase`, retrato `BMn` e o próximo número em `BattleArenaLayout.Last`. Use só as mecânicas da fase da campanha: na 22, piso frágil, iglu e pinguim; na 23, choque na ORIGINAL e, nas variantes, também esteiras, foguetes e blocos explosivos.
- A prévia das variantes usa a miniatura de 8 px de `GetVariantPreview`, como todas as fases oficiais. Os símbolos ficam em `pieceArt`. Só as fases do jogador mostram o cenário detalhado.
- Telhado do iglu e pinguim ficam meio tile acima do centro da casa (`StageHazards.TallLift`), como na 3-5.
- Peça de piso desenhada no builder precisa de `ColliderType.None`. O tilemap do chão tem colisor, e uma peça com `Grid` vira parede invisível.
- O save tem 23 posições de vitória. As fases do jogador ocupam a posição 0, antes da fase 1, e por isso não mudam mais de número quando entra uma arena; `NormalizeProfile` corrige seleções antigas (22 e 24). Uma cena que não é arena devolve `BattleArenaLayout.None` (-1), nunca 0.

## Fases criadas pelo jogador (posição 0)

- O editor fica em `Assets/Scripts/StageEditor` e na cena `StageEditor`. A partida roda em `BattleMode_0` com `BattleArenaLayout.CustomStage` (0) e a variante sentinela `BattleArenaLayout.Custom` (100). Os controladores das arenas recebem essa variante e leem as mesmas máscaras de texto, que `CustomLayout.Rows` traduz do desenho livre.
- `CustomStage` é o dado salvo (JSON, até 20 por save, em `customStages`). `StageDraft` aplica as edições e o desfazer. `CustomLayout` interpreta o desenho: paredes, casas reservadas, rotas de trilho e pavio, sorteio e avisos. `CustomArena` monta a cena. `StagePainter` desenha a mesma coisa no quadro, nas miniaturas e no menu.
- Peça incompleta (portal sozinho, trilho sem estação, pavio sem caldeira) vira um aviso e sai do mapa interpretado. O controlador da mecânica nunca recebe um desenho impossível. Ao aceitar uma peça nova, mantenha essa regra e acrescente o caso ao teste.
- Cada casa tem seu próprio número no sorteio (semente + casa). Assim uma edição não embaralha os blocos das outras casas, e todos os peers chegam ao mesmo resultado sem tráfego extra.
- Peças, tiles, molduras e canções são gerados por `StageEditorAssetBuilder.Build` e `BuildExtras`. Rode de novo ao mudar uma arena que serve de origem. O tema `24` (castelo) não tem arena: `BuildCastle` recorta `Assets/Tiles/StageEditor/CastleTiles.png` e pode rodar sozinho. `RoguePlayCheck -rogueMode tiles` mostra o tema em jogo e a quebra dos blocos. Os prefabs `Mechanic N` são salvos inativos e com nome fixo, porque os peers usam o caminho para casar objetos de rede.
- Para uma mecânica nova: símbolo em `StageGimmick`, tradução em `CustomLayout.Translate`, prefab no builder, `PlaceMechanics`, desenho em `StagePainter`, textos nas quatro línguas em `StageText` e habilidade em `BattleModeComStageAbilityLoader.EnsureForCustomStage`.
- Peças que não pertencem a uma arena oficial, efeitos com função e regras ficam em `StageHazards` (mecânica 23). O servidor chama `Raise`, que aplica o ato localmente e o envia; o cliente entra por `Present`. Dano, bombas e itens só no servidor. Avise o perigo por `BattleArenaWarnings` e mantenha `Snapshot`/`Restore` em dia ao mudar tiles.
- O nome de um `Effect` ou `Rule` é também o do ícone (`StageIcon`) e dos textos (`Nome`, `NomeInfo`). O valor entra sozinho na máscara de `CustomStage.Normalize`.
- Arte emprestada costuma trazer o piso da arena de origem. Passe as cores dele ao builder (`Floors` ou `soil`) e confira com `BorrowedDrawingsBringNoFloorWithThem`.
- Meça as IAs com uma peça repetida muitas vezes na fase. Foi assim que apareceu o laço sem fim dos blocos explosivos.
- Os tiles do jogador vêm de `CustomTiles` ao lado do executável e não são enviados pela rede. O salão online recebe a fase com os tiles do tema padrão (`CustomStage.DropUserTiles`).
- O teste rápido (`StageTestPlay`) usa uma cópia das configurações do Battle Mode e devolve o rascunho com o histórico intacto.

## Abertura de rodada

- O jingle Battle Start usa ganho 0,43 antes do controle global de efeitos. A voz Start mantém ganho 0,5 e o controle de vozes. Se trocar o áudio, compare a mediana RMS das janelas ativas de 50 ms com BombPlace, Explosion e Start (cerca de −22 dBFS).

- A confirmação de início toca antes da animação do cursor. Na contagem, `BattleRoundEntrance` usa a duração importada de `Resources/Sounds/Battle Start` para dividir os três números e sincronizar a liberação com `OnlineBattleStart`. Se trocar o áudio, confira samples/frequency no Unity e atualize `BattleCountdownSeconds`. Agende o Start normal uma vez por cliente gráfico pelo fim audível do jingle (última amostra acima de −40 dB), sem aguardar o fim do contador. Mantenha Decompress On Load para ler a cauda com GetData e valide o deslocamento de quem entra atrasado.
- Na fase 16, continue lendo a soltura do Y durante o quique. Teste três saltos seguidos com troca de direção e um toque nos últimos 150 ms do pouso.

## Retrato da fase

- Monte o retrato em uma grade de 7×7 tiles de 16 px (112×112). Use os indestrutíveis da borda no perímetro e preencha o interior com o piso da fase. Coloque quatro pilares nas colunas e linhas 2 e 4, contando de zero. Deixe um tile de intervalo nos dois eixos. Centralize a mecânica, mantendo a escala original dos tiles. Se a mecânica ocupar 3×3, como a caldeira, substitua os quatro pilares pelo conjunto central. Não inclua blocos destrutíveis. Confira a miniatura no carrossel e no canto da tela de variantes.
- Tome `Assets/Tiles/BattleMode/BM18.png` como referência aprovada. Use a moldura real da arena, com cantos e tubos orientados corretamente. Mantenha a caldeira 3×3 em escala 1:1 e desenhe o trilho em volta dela no anel de 5×5, com curvas nos cantos. Mostre os elementos que identificam a mecânica, mesmo quando o percurso do retrato for mais compacto que o do mapa. Quando o usuário fornecer a miniatura pronta, preserve o PNG sem reamostrar.
- O retrato é diferente da prévia jogável de cada variante, que mostra também os destrutíveis, spawns e trajetos.

## Seleção e sincronização

- Em `BattleModeMenu.cs`, `BattleModeMenu.Variants.cs` e `OnlineBattleModeMenu.cs`, mantenha o fluxo Fase → Variante → Configurações específicas. B percorre o inverso, preserva o cursor da variante e anima a miniatura entre as três posições, inclusive se o usuário inverter a direção durante o movimento. A/Start confirma sem dupla ativação. Preserve sons, controles e fases sem variantes.
- `variantChoice == 0` representa o carrossel. Escolhas 1–5 correspondem a IDs 0–4. Invalide a prévia ao mudar de fase, inclusive no observador. Atualize as quatro línguas de `GameTextDatabase` e o fallback japonês. Use o título SELEÇÃO DE VARIANTE, miniatura pequena e nome acima do mapa, opções à direita, a mesma mão das configurações e os seis marcadores pulsando em cerca de um segundo por sentido. Confira no jogo a escala inteira e o enquadramento.
- Use a paleta comum da prévia, pilares cinza `#999999`, blocos marrom-claro `#C18B5F` e losangos dourados para coletáveis. Uma amostra fixa do sorteio é aceitável no menu. Derive paredes, pontos iniciais e mecânicas dos dados reais.
- Confira `SaveSystem.SetBattleModeStageIndex`, `SaveData`, `OnlineBattleSettings` e `OnlineRoomSession`. Mantenha saves antigos na Original. Na rede, o servidor envia a nova semente no snapshot antes de Mirror marcar os clientes como não prontos em `ServerChangeScene`. Clientes reconstroem o mapa determinístico sem sortear resultados locais. O servidor controla itens, dano e mecânicas. Não duplique efeitos no host.

## Evidência de conclusão

Estenda os testes de `BattleModeComEditModeTests.cs` e `Editor/OnlineRoomEditModeTests.cs`. Inclua o novo ID nas matrizes de fases, valide contagens e identidade de layouts, posições distintas, fugas, conectividade, 2×2, sementes, prévias e ida/volta. O verificador de texto não cobre a cena nem substitui os gates do AGENTS.md.

Execute compilação, baseline EditMode e as duas suítes Python. Compare as células reais e os spawns antes do shuffle com os marcadores, teste offline e com servidor dedicado e dois clientes, COM e host conforme aplicável. Verifique a mecânica por variante, nova rodada, pausa, morte, interrupção e retorno. Guarde capturas, relatórios, hashes e manifesto. Identifique claramente testes sintéticos, visuais e pendências. Para montarias, conte `MountWorldPickup` na autoridade e `NetworkWorldMount` nos clientes antes de os jogadores coletarem os itens.

## Aventuras do Normal Game no criador

- Uma aventura (`CustomAdventure`, até 16 fases, 10 por save) guarda `CustomStage` com `adventure` preenchido. Só nelas valem `foes`/`enemies`, `portal`, `song` e `boss*`. No save vai o código comprimido (`customAdventures`); o progresso fica em `adventureProgress`.
- `AdventureSession` conduz a partida na cena `Stage_Custom`: começar, tentar de novo, avançar, terminar e o estado enviado aos peers. `AdventureStage` só existe onde o jogo é decidido: cria inimigos, traz o chefe grande e abre a saída. `CustomArena` monta o cenário, igual ao do Battle Mode, mais a direita e a borda.
- Duelo com bomber: o rival é o jogador 5 (`StageBoss.PlayerId`), COM do Battle Mode com `StageBoss.Equip`. Salas têm quatro jogadores, então o número nunca colide. A quinta bandeira do editor é o lugar do chefe.
- Chefes grandes são prefabs dormindo (`Assets/Prefabs/StageEditor/Boss *.prefab`), copiados da cena de origem pelo builder. `UseStage` passa as medidas da arena e `AdventureStage.GiantFell` devolve a vitória ao portal.
- Um inimigo novo em `Assets/Prefabs/Enemies` entra no editor ao rodar `Tools > Stage Creator > Build Adventure Assets`, se alguma fase da campanha o usa. Tiros e metades ficam em `notEnemies`. Depois rode `Refresh Co-op Scene Catalogs`: cada inimigo tem catálogo próprio em `Resources/CoopScenes/Enemies`, carregado só quando a fase o usa.
- Save do dono: `CaptureRoomOwnerSave(battle)` envia só as criações do modo da sala. O servidor recusa saves acima de 128 KB.

- Os cores do Mundo 3 são objetivo só de lá. `AdventureStage.Spawn` é o único ponto que cria inimigos e retira `AttachedCoreMechanismsController`; não instancie o prefab direto.
- Peça nova com parte sólida que não seja `solid` (pontas, cantos) precisa entrar em `StageDraft.ClearSolids` e no `Vacate` de `PlaceGimmick`. `EnemiesAndThePortalNeverShareACellWithAWallOrAStart` sorteia as combinações.

- Itens iniciais: `customStart`, `startItems`, `startLife` e `startMount`, aplicados só por `StageStart`. Na aventura valem para a fase e para quem começa depois dela (`CustomAdventure.StartOf`); na batalha somam ao handicap.
- Chefe marcado como Difícil é sempre difícil; os outros seguem a dificuldade da partida (`AdventureSession.HardGiant` e `BossLevel`). Um chefe grande novo precisa consultar os dois.
- `EndStagePortal` pisca e depois abre, com `Sounds/Portal Appear`, como no Mundo 1 do SNES. Só aceita jogadores com a abertura concluída.

## Comunidade de fases

- Entradas: Save File Menu > Fases da Comunidade (só aventuras) e a última posição da seleção de fases da batalha (só arenas). O criador apenas publica. Dentro de uma sala a lista mostra só o que o dono trouxe, porque o navegador é uma cena local.
- Regras, códigos e administração em `Docs/multiplayer/comunidade-de-fases.md`. O código publicado precisa abrir em versões futuras: campo novo de `CustomStage` nasce com valor padrão e nome estável, e peça desconhecida vira aviso, não erro. `CommunityCodes.txt` guarda códigos de versões antigas; só acrescente linhas (teste Explicit `WriteTheCodesOfThisVersion`), nunca troque as existentes.
- Aventura só publica com a prova (`CommunityBook.ProofOf`) do conteúdo exato; editar a fase a invalida.
- `StageTemplates.BossRoom` parte da grade padrão de 30 pilares. Chefe grande novo precisa de nascimento livre nela.

## Arte do recife (3-3 e arena 20)

- `3-3Reef.png` é uma folha composta: cada célula é um tile 16x16 já com a decoração por cima do terreno. Nenhuma planta ou pedra passa da área visível (1,5 tile além da areia); as pedras roxas ficam atrás das plantas. Os ouriços são `AnimatedTile` a 30 quadros por segundo com 44 quadros (repouso de 1 s, duas esticadas).
- Trocar a arte de uma cena não pode mudar as células sólidas; `ReefBorderIsSolidAndItsUrchinsMove` confere. Um tile criado no Editor antes de `OpenScene` sem referência é descarregado e some da cena: recarregue pelo caminho.
- Depois de mudar a borda de uma arena, rode `Tools > Stage Creator > Rebuild Assets` (borda do criador) e `Refresh Co-op Scene Catalogs`, e refaça o retrato `BM20.png`.
