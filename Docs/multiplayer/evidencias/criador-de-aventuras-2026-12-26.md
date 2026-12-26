# Criador de aventuras do Normal Game (26/12/2026)

O criador de fases virou um modo da tela de título (Normal Game, Battle Mode, Boss Rush, Stage Creator, Online) e cria também **aventuras**: até 16 fases em sequência, com inimigos, portal, itens, peças, posições e chefe. O Battle Mode não tem mais submenu.

## O que muda na rede

- Protocolo 92 em `OnlineVersionAuthenticator` e `supervisor.PROTOCOL`.
- A cena é sempre `Stage_Custom`. `AdventureSession.CaptureOnlineState` leva a fase atual, o número, o total, a dificuldade e o fim. Todos montam o mesmo mapa com `CustomArena.Populate` e a semente do servidor.
- O catálogo de cada inimigo ou chefe (`Resources/CoopScenes/Enemies`) só é carregado quando a fase o usa.
- `CaptureRoomOwnerSave` manda só as criações do modo da sala, sem os tiles próprios. Limite de 128 KB no servidor.
- O menu de arquivos mostra a todos as aventuras do dono (`entries`). A dica de baixo vai como dados (`hint`, `facts`), e cada jogador lê no idioma dele.
- Condição de vitória: derrotar todos (ou o chefe) e entrar no portal. O portal fica sob um bloco. Em arena de chefe abre no centro.

## Papéis e fluxo

| Papel | Comportamento |
| --- | --- |
| Offline | Normal Game → Minhas Aventuras, com continuação da última fase, melhor tempo e dificuldade. O teste pelo editor não toca no progresso. |
| Servidor dedicado | Autoridade de inimigos, chefes, itens, portal e avanço. |
| Dono da sala | Escolhe a aventura e a dificuldade. |
| Outro jogador | Acompanha no idioma dele e joga o mesmo mapa. |
| Rival (Bomberman) | Ocupa o jogador 5 e usa a IA do Battle Mode, com nome do personagem sobre a cabeça. |

## Core mechanisms

Base Robot, Bubble Furama, Furama, Hop Robot, Hover Robot e SubmarineBubble carregam no Mundo 3 o objetivo das salas. `AdventureStage.Spawn` retira o objeto antes de o inimigo acordar. Os prefabs e o Mundo 3 não mudaram.

## Execuções no jogo

| Execução | Resultado |
| --- | --- |
| Os 132 inimigos, seis por vez | Todos nascem, nenhum sai da arena e todos podem ser derrotados. Penguin salta das explosões e Roboido dorme até uma explosão acordá-lo; NemuNemu e Trent ficam parados, como na campanha |
| Clown Mask Normal, Sun Mask Normal e Difícil, Freezer Venus Normal | Chegada, luta, derrota, portal e fase seguinte |
| Duelo no nível Difícil, montado e com 3 vidas | Derrota, portal e fase seguinte |
| Aventura escolhida no menu, morte e nova tentativa, tela final | Certo |
| Online: servidor dedicado e dois clientes, seis inimigos sem core | Mesmos inimigos e portal, avanço e tela final nos três, 60 FPS, sem exceções |
| Online: Sun Mask, Freezer Venus e Clown Mask no Difícil; duelo | Derrota, portal e avanço nos três, 60 FPS, sem exceções |
| Online: sala comum, dono em português e amigo em inglês, menus reais | Escolha, partida, segunda fase, pausa e saída certas, sem exceções |

Corrigido durante os testes: inimigo podia ficar sob a ponta de uma corrente ou choque e sob o canto do iglu. O portal também espera os inimigos que nascem da divisão de outros.

## Limites

- Loopback no mesmo PC. Sem WAN, perda de pacotes, R36H, Android real ou controle físico.
- Inimigos e chefes foram derrotados por comando de teste, não por um jogador vencendo a luta inteira.
- Online, o progresso da aventura não volta para o save do dono: a sala começa sempre da primeira fase.
- Tiles próprios continuam sem ser enviados: os outros veem o tile padrão.

## Testes

- Suíte EditMode completa no código final: 3232 aprovados de 3262 e uma falha já conhecida (`OldSaveKeepsPixelPerfectFullscreenAndBlackBars`). Os demais são ignorados pela própria suíte.
- Python: `Tools/RoomDirectory` 19 e `Tools/Ci` 245, todos aprovados.
