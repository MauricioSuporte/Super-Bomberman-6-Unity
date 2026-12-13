# PortMaster no RK3326 — checkpoint de desempenho

## Critério de conclusão

Validar no portátil físico título, menus, seleção de personagem quente e fria, World Map, entrada na fase, campanha e BattleMode_1 com um jogador e cinco COM Hard ativos. Preservar resolução nativa do painel (1024×768 no R36H Pro Max observado), áudio, controles, regras e saves. Registrar a duração, número de quadros, FPS, média, p95, p99, pior quadro e quadros acima de 16,67 ms por cenário. Separar carregamento, pausa e gameplay sem ocultar a duração das transições. Medir com e sem telemetria pesada. Objetivo aberto até confirmar 60 FPS reais. Registrar separadamente o R36S caso seja medido.

## Evidência de partida

- O pacote usa o APK IL2CPP ARM64 com ua_host64. Toque oculto e áudio via pipe confirmados pelo jogador. Perfil nativo P1, layout Nintendo e atalho de captura L3 + R3 + Select no launcher de diagnóstico.
- Build inicial rodou a aproximadamente 20,3 FPS na intro. Com pedido de 60 FPS observou-se um patamar próximo de 30,5 FPS num painel de 61 Hz. Reduzir para 512×384 piorou a aparência sem eliminar o patamar. O swap interval zero também não eliminou o patamar. Retomada em resolução nativa.
- A captura física arquivada em `Build/PortMaster/captura-20261124-194925` identifica BattleMode_1, seis jogadores e cinco COM. Cinco janelas de gameplay entre 6,3 e 10,5 FPS. Na última, 13 quadros, 146,28 ms por quadro, 82,98 ms de ComUpdate e 58,96 ms de ComThink por quadro. Fases inclusivas. Não somar custos aninhados.
- Build de seleção em `Build/PortMasterPlayers/SB6-selection.apk`. Removidos flush global do Canvas por quadro, atualização redundante da lista e carregamento de frames para prévias invisíveis. Cache de retratos e frames com chave de valor. O jogador ainda relata travamento. Baseline Unity anterior: 1187/1191; falhas do navegador de salas, retorno do lobby, introdução do Clown e cancelamento do minecart. Python: 16 + 219 aprovados.
- Em 24/11 na retomada, F: não apareceu entre os volumes montados. Não usar a captura de 19h49 como evidência do último teste. Conferir rótulo EASYROMS e arquivar log.txt/performance.txt quando o volume retornar.

## Matriz de trabalho

| ID | Trabalho e owner | Estado | Evidência necessária para fechar |
| --- | --- | --- | --- |
| PM01 | Runtime, áudio, controles, viewport | Parcial físico | Confirmar navegação, ações, pausa e saída nas telas afetadas com a build final |
| PM02 | Sandbox PC ARM64 com 4 CPUs, 1 GiB, resolução original e saves isolados | Boot confirmado no PC (79 frames) | Executar o mesmo APK/host, obter frames, alimentar sequência de entrada e comparar imagem/contagem de operações. Mesa software e QEMU não reproduzem tempos Mali/microSD |
| PM03 | Título e cadência de apresentação | Aberto | Registrar atualização solicitada e efetiva, Swappy, tempo de render e de apresentação; identificar por que 61 Hz entrega ~30,5 |
| PM04 | SkinSelect e retratos | Primeira redução entregue; relato físico ainda ruim | Instrumentar troca fria/quente, custo de LoadAll, atualização de UI e primeiro frame visível. Avaliar atlas de prévias ou paleta indexada URP antes de remover sheets; validar sprites, HUD, efeitos, montarias e personagens com paletas próprias |
| PM05 | WorldMap e início de fase | Aberto | Cronometrar confirmação, início/fim do fade de 1 s, carga/ativação da cena e primeiro input. Sobrepor carga offline ao fade preservando rota do servidor |
| PM06 | COM Hard: custo de perigo por tile | Mudança em fonte | Cache por tile durante uma única decisão síncrona; perigo de bomba hipotética permanece específico da busca. Validar expiração entre decisões, habilidades, dano e explosões e comparar contagem de queries |
| PM07 | COM Hard: coleta, busca de rotas e referências | Aberto | Medir consultas à cena e expansões repetidas, reusar resultados apenas se obstáculos e habilidades forem os mesmos, manter prioridades e RNG do Hard |
| PM08 | Gameplay fora de ComUpdate | Aberto | Capturar intervalo restante da main thread, FixedUpdates acumulados, animações, HUD e física na campanha e Battle |
| PM09 | Regressões e entrega | Pendente | Build fonte/DLL/APK/protocolo identificados, EditMode completo, ambas as suítes Python, offline, servidor e dois clientes, captura física no aparelho |

## Como retomar

1. Ler este arquivo, git status, os logs arquivados e a matriz de validação offline/online antes de editar. Copiar nova evidência do cartão sem tocar nos saves.
2. Rodar o sandbox a partir da raiz: `python Tools/PortMaster/sandbox.py --game Build/PortMasterPlayers/selection-game --host Build/PortMaster/superbomberman6/ua_host64 --output Build/PortMaster/Sandbox --seconds 120`. Requer Docker Linux e emulação ARM64 no host x86. Cada execução cria um diretório próprio. Identificar APK e host antes de comparações.
3. Priorizar o maior custo medido de cada cenário. Anexar a cada rodada: ID, alteração, revisão de fonte, hash do APK/host, firmware, resolução, carga, resultado e falhas. Um novo APK exige repetir a extração das bibliotecas e dos metadados correspondentes.
4. Preservar dados brutos e arquivo de rollback. Repetir a comparação final no aparelho, em resolução nativa e com os cinco COM Hard, antes de marcar PM09 concluído.

## Execução do sandbox confirmada

O APK da build de seleção e ua_host64 iniciaram no PC em Linux ARM64, com teto de quatro CPUs e 1 GiB. Unity encerrou após 79 quadros. Log em Build/PortMaster/Sandbox/run-12uuax94/sandbox.log. A janela offscreen usa 1024×768, dimensão do R36H Pro Max medido. A execução valida inicialização e entrega de quadros. Menus, arena e equivalência visual ainda não foram validados nessa sessão.

## Intro — teste de cadência e áudio

Captura física em `Build/PortMaster/intro-20261125-211717`: TitleScreen a 30,5 FPS no painel de 61 Hz, quadro de 1476,7 ms aos 11,4 s. O launcher do cartão pede 61 FPS para verificar a hipótese de arredondamento por divisor. Manter a resolução nativa. No projeto, somente o tema do título ganha override Android Compressed In Memory e preload, para tirar a descompressão integral do primeiro Play. A mudança de áudio precisa de novo APK. Medição comparativa pendente.

## Rodada BattleMode_1 — cinco COM, cartão novo de 25/11

Evidência em `Build/PortMaster/cinco-com-20261125-230052`. Título com 59,8–60 FPS em janelas da intro e pausa de 1624,5 ms aos 11 s. Ao entrar na arena, dois intervalos de 17983,7 e 6830,2 ms. Na última janela: 26 quadros, 6 jogadores, 5 COM, 13,2 FPS, média de 75,641 ms, p95 de 100 ms. CPU de COM: 38,53 ms/quadro; referências: 10,16 ms; consultas: 7,61 ms (fases inclusivas). Alterações em avaliação: uma varredura compartilhada por tipo e quadro com invalidação por ciclo de vida; perigo por tile por decisão; validação dos modos Man/COM/Off sem reflexão; índice dos renderers reconstruído por aplicação de skin. Manter preset do título em 61, resolução nativa, mesma arena, cinco COM e HUD de diagnóstico para comparar. Medição física desta revisão pendente.

Build Android 59ba6d05 testada em compilação e instalada no cartão; SHA-256 do APK 845c0e1755b2d6833f27ec536dbbb6db17ec30c65868b7992bcd89b875a582e8. Seis arquivos verificados; save preservado. Build: zero erros, sete avisos. Python: 235 aprovados. EditMode: 1186/1192, relatório em D:/sb6-tools/portmaster-five-com/recheck.xml. A/B de desempenho físico e sessão dedicada com dois clientes ainda pendentes.
## Rodada de 26/11 — seleção e BattleMode_1 com cinco COM

O teste físico da versão anterior registrou janelas de 13,6 a 19,5 FPS na arena. O quadro 1740 gastou 37,9 ms com os cinco COM. A coleta de itens de P2 e P4 somou 14,1 ms nesse quadro. O jogador confirmou que o título ficou suave.

Na revisão de build eedd0896, cada COM reutiliza as consultas de colisão da casa dentro de uma decisão e a descoberta de habilidades dentro do quadro se a versão do AbilitySystem continuar igual. A seleção carrega folhas compactas com os quadros de caminhada e confirmação. As 313 paletas incluem 3.707 quadros verificados pixel a pixel. As folhas completas continuam disponíveis para quadros personalizados. Para regenerar as prévias depois de editar skins, executar `python Tools/PortMaster/generate_selection_previews.py` com Pillow instalado.

APK Android ARM64 para o PortMaster com SHA-256 `70e0ce6b4e26012bdb3797c8208436e9d794ce2f77ed91852277e26b61577fd2`. Evidências, cópia de rollback e manifesto da instalação em `Build/PortMaster/rodada-20261126-000129`. Compilação C# sem erros ou avisos. EditMode 1186/1192 com as mesmas seis falhas da rodada anterior. Python 235/235. Validar no aparelho a primeira troca de cada paleta, confirmação, início de partida e pelo menos um minuto na primeira arena com cinco COM Hard. Registrar tempo médio e p95 por janela e comparar o custo de pathfinding e de referências. Meta física de 60 FPS pendente.

## Arena — revisão de empacotamento após a seleção ficar suave

O último teste em BattleMode_1 registrou pausas de 15,84 s na troca de cena e 6,34 s antes de aparecerem os seis jogadores. Na última janela de 36 quadros, a média foi 18,8 FPS e o p95 foi 66,7 ms. Os cinco COM juntos consumiram 24,8 ms por quadro nessa janela, incluindo instrumentação. O diagnóstico de movimento gravou 2.502 linhas durante a execução.

O pacote exclusivo do ua_host64 deixa a captura de movimento desligada por padrão. O log de FPS continua disponível. Os 111 arquivos de cena e dados compartilhados anteriormente compactados usam armazenamento direto no ZIP alinhado. As 15 músicas de batalha mantêm o áudio Vorbis comprimido em memória e usam os mesmos dados de áudio. O contêiner ocupa mais 33,8 MiB. Gerar a partir do APK Android original com Tools/PortMaster/prepare_runtime_apk.py (UnityPy), seguido de zipalign -P 16 4. Usar o contêiner resultante apenas no port. O APK Android assinado permanece como fonte.

Os dados brutos, cópia anterior, manifesto e logs de inicialização no sandbox ficam em Build/PortMaster/arena-20261126-063323. Repetir BattleMode_1 com cinco COM Hard e medir o tempo da confirmação da arena ao primeiro movimento, fpsAvg, p95 e ComUpdate por quadro. Se o COM continuar acima de 16,7 ms sozinho, priorizar as varreduras de TankShot em BattleModeComTankThreatAwarenessAbility e as reavaliações por quadro em perigo. Validar reação a uma nova ameaça, fuga e montarias antes de mudar a frequência de decisão.

## Perfil do portátil após restaurar o save

Revisão de build 6b991e42, com manifesto e backup local em Build/PortMaster/reset-defaults. SHA-256 do APK instalado: c7e0a244c1305c47a2074e712c47e403a8f401ed66e572f0e5f9f018536f1ced. O launcher identifica o portátil fora de SaveData. O perfil P1 padrão usa o direcional e os índices A=1, B=0, ação C=2, L=4, R=5, Start=8, Select=9. O menu de controles permite segurar B durante o remapeamento para cancelar ao soltar. Vídeo está disponível e o bootstrap dos controles touch é dispensado nesse ambiente. O modal de exclusão começa em Cancelar e informa sobre os slots, desbloqueios, conquistas, recordes e configurações atingidos.

Validação: build Android bem-sucedida, compilação C# sem erros ou avisos, 235 testes Python aprovados, 1187/1193 no EditMode (as mesmas seis falhas da rodada anterior). O novo teste de restauração do perfil passou. Inicialização confirmada em ARM64 emulado. Verificação visual e navegação de ponta a ponta no portátil pendentes. Para verificar o diálogo sem perder progresso, abrir Opções, escolher a opção de apagar o save e voltar com B enquanto Cancelar estiver selecionado.

## Rodada de vídeo, touch e primeira arena

Captura em Build/PortMaster/video-20261127-231553. Considerando somente as janelas da primeira arena com seis jogadores e cinco COM, houve 316 quadros de gameplay. Média ponderada de 43,72 ms por quadro (22,87 FPS), dos quais 18,69 ms em ComUpdate. As fases são inclusivas: Think 6,85 ms, referências 3,37 ms, candidatos 3,93 ms e consultas de cena 2,34 ms. A última janela do log já tinha três COM. Para comparar, manter o mesmo número de jogadores vivos.

No APK, o menu de vídeo usa a superfície nativa e muda o retângulo compartilhado por câmera e UI. O modo de janela limita a apresentação ao multiplicador escolhido. O modal de reset usa o centro do quadro da interface. No portátil o touch inicia oculto em save novo, pode ser reativado nos controles e o launcher não deve sobrescrever a preferência. Os COM compartilham os projéteis de tanque encontrados no quadro com invalidação ao ativar ou desativar um projétil. Confirmar o ganho no portátil; a meta é 16,67 ms por quadro.

## Rodada de 28/11 — consultas dos COM e limites da busca de rotas

Captura e artefatos em Build/PortMaster/com-20261128-175003. Nas janelas de BattleMode_1 com seis jogadores e cinco COM, a captura soma 1.404 quadros, com tempo médio ponderado de 39,25 ms (25,48 FPS) e ComUpdate inclusivo de 13,65 ms/quadro. A rodada anterior mediu 43,72 e 18,69 ms, respectivamente. Os cenários são sessões de jogo distintas.

A revisão conserva a lista de itens, montarias, explosões e tiros de tanque até mudança de membros ou de cena. As posições e o perigo continuam sendo avaliados durante as decisões. A busca de rotas rejeita passos que já estourariam o orçamento mesmo em uma linha desobstruída, calcula a prioridade de cada direção uma vez por nó e lê o estado persistente de habilidades uma vez por atualização das referências. Um modelo comparativo de 8.192 grades verificou alcance, distância e primeira direção da BFS antes e depois da poda. Confirmar cinco COM no Hard, cenário 1, coleta de itens e reação a explosões no aparelho. O teste anterior ainda deixou 25,6 ms/quadro fora de ComUpdate, contando espera e o resto do player loop. Para a próxima investigação, medir separadamente movimento, física, renderização e espera no player Android release.

## BigBomber e nova medição da arena — 28/11

A sessão em Build/PortMaster/big-20261128-203950 contém 852 quadros jogáveis de BattleMode_1 com seis jogadores e cinco COM: 37,70 ms/quadro (26,53 FPS) e 12,47 ms/quadro em ComUpdate. A rodada anterior mediu 39,25 e 13,65 ms. A captura indica chamadas custosas de rotas de fuga e encadeamento de bombas. A revisão guarda o primeiro passo ao visitar a casa, preservando o pai para reconstruir o percurso completo quando necessário. Um modelo verificou 132.012 alvos alcançáveis em 2.048 mapas. A captura Android agora inclui PlayerMovement, PlayerPhysicsStep (script de movimento dentro de FixedUpdate) e BattleHud, inclusive em builds sem marcadores do Unity Profiler.

A build anterior usava uma cópia isolada anterior a 51bc79958. Antes de compilar a revisão 0b1b9689, foram conferidos 28.216 arquivos do projeto em Assets, Packages e ProjectSettings contra o checkout de 51bc79958 e as alterações locais desta rodada. O manifesto sources.json documenta os 563 arquivos atualizados e os quatro caminhos antigos removidos da cópia de build. Em rodadas futuras, sincronizar a árvore inteira com o checkout atual antes de compilar e conferir o catálogo e os recursos no APK. BigBomber tem 25 paletas; os 350 quadros usados nas prévias foram comparados pixel a pixel. Teste físico prioritário: escolher BigBomber, trocar a paleta, confirmar e jogar uma rodada na arena 1 com cinco COM Hard e captura ligada.


## Arena 1 com cinco COM — 29/11

O log.txt em Build/PortMaster/perf-20261129-014131 contém a sessão mais recente do cartão. Nos 680 quadros jogáveis com cinco COM, a média ponderada foi 36,50 ms (27,40 FPS). ComUpdate consumiu 11,73 ms/quadro, incluindo 3,46 ms em referências e 5,89 ms nas decisões. A captura last-battle.txt é da sessão anterior (852 quadros). A meta corresponde a 16,67 ms/quadro.

Nesta revisão, a IA coleta posição lógica, alcance previsto e tempo restante das bombas uma vez por decisão, sob demanda. As consultas de ocupação preservam a primeira bomba elegível em cada casa. O estado é descartado ao terminar a decisão. Medir no portátil a média e o p95 na arena 1 com cinco COM Hard, em especial enquanto houver bombas. Comparar Danger, Pathfinding, ComUpdate e o tempo fora da IA. A instalação e as validações têm evidência na pasta da sessão.


## Reteste no portátil — sessão encerrada às 02h41 de 29/11

Arquivos preservados em Build/PortMaster/arena-20261129-024149. No log.txt, 881 quadros de BattleMode_1 com cinco COM levaram 41,28 ms/quadro (24,23 FPS). Na sessão anterior, 680 quadros levaram 36,50 ms (27,40 FPS). São partidas distintas. ComUpdate passou de 11,73 para 13,43 ms, e Pathfinding de 2,19 para 2,07 ms. No quadro 1453 o thread principal levou 143,88 ms e ComUpdate 17,54 ms. O log registra quatro bombas ativas, sem origem, posição ou quadro de plantio. LineBombAbility e PurpleLouieBombLineAbility podem colocar várias bombas na mesma ação.

Próximo diagnóstico: medir criação/ativação de bombas e explosões, física 2D e animação por fase do player loop. Registrar em buffer por evento o autor, origem, casa, habilidade e quadro de plantio e descarregar após a rodada para correlacionar com hitches. Em paralelo, reduzir as varreduras de habilidades e colliders nas referências dos COM, com invalidação em troca de equipamento/montaria. Repetir arena e carga de cinco COM, medindo FPS, p95 e quadros acima de 33 ms.


## Captura do carregamento, plantio e explosões

A revisão de diagnóstico em Build/PortMaster/frame-20261129 marca a introdução e o encerramento sinalizados por StageIntroTransition como interrupções. O relatório preserva as transições e calcula a média jogável separadamente. Foram adicionados tempos inclusivos de entrada do controlador de bombas, plantio, detonação, FixedUpdate das bombas e atualização de sprites. O relatório registra frame, jogador, posição inicial e quantidade para plantio normal, Line Bomb e linha do Louie roxo. O buffer guarda até oito eventos por quadro e indica excedentes. Começar a captura no menu, jogar a primeira arena com cinco COM no Hard e comparar os quadros de partida, incluindo p95 e picos.


## Arena 1 — reteste encerrado às 08h19 de 29/11

Build/PortMaster/round-20261129-0819 preserva o log com 597 quadros jogáveis no grupo de seis jogadores/cinco COM. Média ponderada 38,86 ms (25,73 FPS). ComUpdate 12,95 ms/quadro, referências 3,51 ms incluindo habilidades, HUD 1,83 ms. Detonações 1,18 ms/quadro incluindo quadros sem explosão, com pico individual de 74,79 ms. Houve 37 registros de plantio normal. A instrumentação cobre plantio normal e as duas habilidades de linha.

A revisão limita a descoberta de tilemaps ausentes a uma busca por controlador por quadro durante o jogo. Antes, cada casa atingida podia disparar duas buscas globais ao consultar água e buracos. O conteúdo das casas continua sendo consultado no momento do impacto. A verificação de colisores próprios do COM agora usa a hierarquia atual, e a lista completa só é preenchida nas verificações físicas que precisam dela. Comparar tempo de detonação, quadros longos, referências dos COM e FPS na próxima rodada no portátil.

## Custos fora da IA, HUD e cadência dos COM — 29/11

Na última sessão do cartão (849 quadros jogáveis, seis jogadores e cinco COM), a média foi 37,69 ms (26,5 FPS), com GPU entre 8% e 12%, um núcleo saturado e sem swap. Cerca de 19 ms/quadro estavam fora das fases medidas. Um perfil Development no PC (Battle Mode 1, cinco COM Hard, 251 quadros) identificou a origem. Ele vale apenas para proporções: as partidas são distintas e o aparelho não foi medido nesta rodada.

Mudanças (um único código-fonte para todas as plataformas; sem alteração de protocolo, mensagens ou prefabs):

- HudBackground e BattleModeHud redimensionavam o mesmo RectTransform com alturas diferentes em todo quadro e refaziam o Canvas inteiro. BattleModeHud agora desativa HudBackground no Battle Mode; o HUD normal não muda.
- As barras pretas usavam uma segunda câmera URP completa. Agora são um único comando de limpeza, executado quando a imagem não cobre a tela.
- Os COM reconciliavam cerca de 25 componentes por quadro. Agora isso ocorre quando habilidades, equipamento, modo ou cena mudam, e a cada 16 quadros. Resultados vazios de buscas na cena são reutilizados até mudança de membros. Máscaras de camada, nomes de cena e a lista de jogadores deixaram de ser refeitos a cada consulta.
- Decisões caras dos COM são distribuídas entre quadros: orçamento de 2,5 ms por quadro, adiamento de no máximo dois quadros. Perigo novo, perigo antecipado, troca de casa ou menos de 0,2 s para a explosão nunca são adiados. Máquinas que não gastam o orçamento mantêm a cadência anterior. No online, a decisão continua no servidor.
- Resolvedores de tiles ausentes são procurados uma vez por quadro por controlador, e não por casa da explosão.
- Textos de diagnóstico dos COM são removidos do release por Conditional. Inclui os avisos limitados das arenas 11 e 14.

Perfil no PC, ms/quadro antes e depois: trabalho ativo (PlayerLoop menos espera) 5,70 e 3,27; COM.Update 0,855 e 0,341; Canvas 0,664 e 0,019; renderização 0,978 e 0,635; LateUpdate 0,413 e 0,178.

Validação: builds Windows Development e Android sem erro C#; EditMode 1189/1195, gate não fechado: as seis falhas são as mesmas já registradas em big-tests.xml antes destas mudanças (quatro delas em todas as rodadas completas; Boiler e VisualRepair variam); Python 16 + 219 aprovados; servidor + dois clientes Mirror reais no Battle Mode com COM por 90 s, sem exceções, erros ou avisos do servidor. HUD e barras conferidas por captura no PC. Pendentes: medição no R36S Pro Max (média, p95 e quadros acima de 16,67 ms), comportamento dos COM no Hard com o orçamento ativo, peers renderizados e clientes Linux/Android. Pacote local em Build/PortMaster/claude-20261129, não instalado no cartão.

## Medição da build f0ca5e82 e travamentos de primeira execução — 29/11

A build da seção anterior foi instalada e medida no R36S Pro Max (log em Build/PortMaster/claude-20261129/result). Com cinco COM: 641 quadros jogáveis, 18,72 ms (53,4 FPS), contra 37,6 ms (26,6 FPS) na sessão anterior. As partidas são distintas. Com zero COM o jogo ficou em 60 FPS. Foram 137 quadros lentos na sessão, 64 acima de 20 ms e 52 acima de 33 ms no trecho com cinco COM.

Atribuição dos quadros mais longos: detonações isoladas de 56 a 89 ms em BombExplosion. Outros quadros de 40 a 100 ms ficaram fora das fases medidas, vários perto de montaria ou morte. Hipótese principal: os efeitos sonoros são importados com preloadAudioData 0 e carregamento síncrono, e cada um é decodificado na primeira execução. A hipótese só se confirma no aparelho. Os trechos com dois a quatro COM foram mais lentos que os de cinco. Hipótese: os carrinhos dos eliminados movem imagens no Canvas do HUD e o refazem por inteiro.

Mudanças (mesmo código em todas as plataformas, sem alteração de protocolo, mensagens ou prefabs):

- BattleModePrewarm decodifica os efeitos sonoros de até 4 s ao carregar uma arena. Limites: 24 MB e 3 s. Também preenche o pool com 40 explosões. Não roda sem GPU (servidor dedicado). Aumenta o carregamento da arena em até cerca de 3 s no aparelho.
- A imagem do carrinho sobre o HUD usa um Canvas próprio.
- Itens, montarias no chão, explosões e tiros de tanque mantêm uma lista de membros ativos. Antes, cada surgimento ou fim provocava FindObjectsByType (1,6 a 1,8 ms por busca no aparelho).
- O tipo do item é resolvido por nome uma vez por prefab.

Validação até aqui: builds Windows e Android sem erro C#; EditMode 1189/1195, com as mesmas seis falhas da rodada anterior; Python 16 + 219 aprovados; servidor + dois clientes Mirror no Battle Mode por 90 s sem erros nem avisos; o mesmo com clientes renderizados e caminhada remota. Esses resultados são da revisão em que BattleModePrewarm ainda era pulado em batchmode, portanto o pré-aquecimento não foi exercitado por nenhum deles. A guarda de batchmode foi removida depois. O rebuild e o reteste foram interrompidos por falta de memória no PC, antes de terminar o build Windows.

Retomada: a revisão sem a guarda de batchmode compilou para Windows e Android sem erro C#. Os dois smokes de 90 s (sem e com clientes renderizados) passaram sem erros, exceções ou avisos do servidor. Nos dois clientes renderizados o log registra [BattlePerf] prewarm clips=87/95 decodedMB=15 ms=132 (PC). O EditMode não foi repetido depois de remover a guarda, que é a única diferença.

Pacote Build/PortMaster/claude-20261129b (base.apk 40f0a90b) instalado no cartão em 29/11 com conferência de hash; build anterior e save preservados em previous. Ao lado de libil2cpp e metadata, libunity (+64 bytes) e libswappywrapper também mudaram no novo build; a causa não foi investigada além do tamanho.

Pendentes: medir no R36S Pro Max (média, p95, quadros acima de 33 ms e custo do prewarm no carregamento) e testar clientes Linux/Android.

## Medição da build 40f0a90b e decisões longas dos COM — 29/11

Medida no R36S Pro Max (logs em Build/PortMaster/claude-20261129b/result). Com cinco COM: 2.137 quadros jogáveis, 20,22 ms (49,5 FPS); 445 acima de 20 ms e 368 acima de 33 ms. A medição anterior deu 53,4 FPS em 641 quadros de outra partida, mais curta: os números não são diretamente comparáveis. Prewarm no aparelho: 84/95 clipes, 15 MB, 2.385 ms na primeira arena e 46 ms na segunda rodada. O pico de explosão caiu de 89 para 32 ms. Não houve exceções.

Os quadros mais longos passaram a ser decisões isoladas de 20 a 35 ms de um único COM (segunda bomba, habilidade, cadeia, farm e montaria negada). ComUpdate somou 5,8 ms por quadro. Entre 10 e 12 ms por quadro ficam fora das fases medidas. Cada relatório periódico da captura custa de 1,6 a 7,7 ms no quadro em que sai, e a instrumentação também entra nesses tempos.

Mudanças (mesmo código em todas as plataformas, sem alteração de protocolo, mensagens ou prefabs):

- Memória por decisão para casas, passagem, alcance da explosão e bombas. As buscas usam ComTileMap, um array com limpeza O(1).
- GatherReachableSafeTiles guarda a distância de cada casa. Segunda bomba, farm, preparação, montaria negada e cadeia descartam antes de planejar fuga e rota o candidato que não pode vencer. A intenção é manter as mesmas escolhas; não há comparação automática decisão a decisão.
- O plano contra alvo na mesma casa só é montado quando existe alvo na mesma casa.
- Danger passa a contar só avaliações reais; não comparar suas chamadas com os logs anteriores.
- Movimento: BattleSuddenDeathController deixa de ser procurado na cena a cada colisão sem morte súbita ativa; menos sondas físicas por passo.
- PlayerInputManager verifica bloqueios somente para ações acionadas e refaz o mapa de jogadores quando a lista muda ou a cada 5 s.
- Montaria consulta o alfa do dono uma vez por quadro e reutiliza listas. AnimatedSpriteRenderer deixa de procurar Image em cada troca de quadro.
- Textos de BombKickAbility são montados só com a captura de latência ativa.

Validação: builds Windows Development e Android sem erro C#. EditMode 1189/1195, gate não fechado: as mesmas seis falhas anteriores. Python 16 + 219 aprovados. Servidor + dois clientes Mirror no Battle Mode por 90 s, sem e com renderização e caminhada remota, sem erros nem avisos. Uma partida offline com cinco COM Hard rodou no PC em deep profile somente com a primeira parte das mudanças (COM e movimento). A revisão final não foi jogada offline.

Pacote Build/PortMaster/claude-20261129c (base.apk da6bbfd5) instalado no cartão em 29/11 com conferência de hash; build anterior e save preservados em previous.

Pendentes: medir no R36S Pro Max (não há ganho medido desta revisão) e testar clientes Linux/Android e cross-play.

## Tamanho do APK Android e do contêiner PortMaster — 11/12

O APK HML f99b54588ca8 tem 503.419.154 bytes. Os bancos FSB5 em entradas `.resource` somam 390.762.016 bytes (77,6%). A qualidade Vorbis 0,5 foi aplicada nos importadores Android de 265 faixas e efeitos em `Assets/Sounds` e `Assets/Resources/Sounds`. Os importadores preservam o modo de carregamento, a pré-carga, a taxa de amostragem e os canais, incluindo o override já existente do tema do título. O empacotamento mantém ARM64 e ARMv7.

A build local com Unity 6000.6.0f1 gerou um APK de 277.968.940 bytes (265,1 MiB), uma redução de 44,8%. Os 276 bancos de áudio totalizam 165.311.200 bytes, 57,7% abaixo da referência.

O PortMaster segue usando `Tools/PortMaster/prepare_runtime_apk.py` e `zipalign`. Com a mesma preparação nas duas versões, o `base.apk` caiu de 508,2 para 293,2 MiB e a pasta `game`, incluindo as bibliotecas ARM64, caiu de 613,4 para 398,4 MiB. A economia vem dos bancos de áudio menores, com o mesmo formato de acesso aos dados de cena e o mesmo tratamento das músicas de batalha. O teste no R36S deve comparar a primeira abertura do título, a primeira rodada e as seguintes de BattleMode_1 com cinco COM Hard, incluindo explosões e trocas de música. Registrar tempo de carregamento e média e p95 de tempo de quadro com os mesmos ajustes de vídeo, save de teste e cartão.

No Android, o instalador do sistema substitui o APK anterior e seus recursos. Após receber `MY_PACKAGE_REPLACED`, o atualizador limpa `SB6-update.apk` e downloads de instalações anteriores no cache privado. Cada download fica associado à instalação que o solicitou. A limpeza preserva o download da instalação atual e arquivos alheios ao atualizador, incluindo os saves.

No celular, uma reinstalação com identificador de teste separado confirmou a exclusão dos dois formatos antigos de download e a preservação dos dados privados de teste. A variante abriu BattleMode_1 com cinco COM Hard e passou pela pausa e retomada. O SurfaceFlinger registrou 557 quadros em 18,88 s após a retomada, com média de 29,4 FPS e p95 de 33,4 ms entre apresentações. Essa amostra descreve a variante de teste no celular. A medição de tempo de quadro no R36S permanece pendente.

## 12/12/2026 — BattleMode_1 no Galaxy SM-G781B

Unity 6000.6.0f1, variante Android de teste .apksizetest, P1 humano sem movimentação, P2–P6 COM Hard, Normal Zone, dois minutos, morte súbita e Revenge ligados. A contagem de COM vivos varia durante cada rodada. O bootstrap Android pede 60 FPS também no APK usado pelo PortMaster. Cada COM reutiliza a lista ordenada de casas seguras para buscas de mesma origem e profundidade igual ou menor dentro de um único Think. O finally invalida a busca. A autoridade e o protocolo permanecem iguais.

Intervalos entre timestamps de apresentação da SurfaceView (segunda coluna de SurfaceFlinger --latency, deduplicados). Percentis por posição, tempos em ms. Janelas de gameplay separadas, sem contabilizar carga ou pausa.

| Versão e janela | Intervalos | Segundos | FPS | Média | p95 | p99 | Máximo | >16,67 | >20 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Instalada 29950567 | 715 | 23,86 | 29,97 | 33,36 | 33,43 | 33,51 | 33,60 | 715 | 715 |
| Nova 29951484 | 1411 | 23,54 | 59,94 | 16,68 | 16,75 | 16,84 | 17,01 | 1072 | 0 |
| Reinício | 3560 | 59,40 | 59,93 | 16,69 | 16,74 | 16,81 | 17,04 | 2890 | 0 |
| Retomada e morte súbita | 1358 | 22,66 | 59,93 | 16,69 | 16,74 | 16,81 | 16,93 | 1095 | 0 |
| Segunda rodada | 2081 | 34,72 | 59,93 | 16,69 | 16,74 | 16,82 | 16,95 | 1650 | 0 |

Cadência próxima de 60 Hz, com intervalos acima do orçamento estrito. A comparação entre versões e partidas diferentes não isola o ganho da IA. Evidências locais em D:/sb6-tools/fps-1212 (frames.json, timestamps, measure.ps1 e PortMaster/sha256.json). APK SHA-256 9aad04cbd62fc8940d0b95395be92249939daa5bc012d53016de50dd38fe3898. Pacote de teste ARM64 alinhado e verificado, ainda sem execução no R36S. Repetir no portátil físico, inclusive com captura de fases COM para distinguir custo de CPU da cadência de apresentação.

Validação da revisão local aefbd5324b68f9ebdbb907cf5096d264ea7dc7d7 com correção posterior apenas no teste de alcance. EditMode 1229/1229 com o diretório de salas local em 127.0.0.1 na porta 18081 (directoryTests.xml). Sem esse serviço houve erros de recarga de domínio. Python 17 + 224 aprovados. Servidor dedicado Windows e dois clientes renderizados com COM e caminhada remota na arena 15 (mirror/result.json). Ainda sem medição online da arena 1 no Android.
