# Itens iniciais, chefes no difícil, menus e água, 26/12/2026

Protocolo 92 (ainda não publicado antes deste lote), sem mudança de predição ou rollback.

## O que mudou

- Criador: cada fase pode dizer com que itens, vidas extras e montaria os jogadores
  começam. Sem escolha, tudo segue como antes.
- Chefes gigantes e chefe Bomber de fases criadas seguem a dificuldade da partida:
  no Difícil têm mais vida, mais velocidade e os ataques exclusivos da campanha.
- Portal: animação e som de surgimento refeitos a partir do Mundo 1 do jogo original.
- "Comunidade" saiu da tela de título e do criador. Agora há "Fases da Comunidade"
  no menu do Jogo Normal e uma entrada na seleção de fases do Modo Batalha.
  "Minhas Aventuras" virou "Fases que Criei".
- Água: tiles novos do artista, pedras e decorações inteiras em volta da areia,
  miniatura nova da arena 20.
- Efeito debaixo d'água: a distorção de tela inteira foi trocada por reflexos de luz
  desenhados (16 quadros de 128x128, 6 por segundo). A arte não é mais deformada e a
  cópia extra da tela deixou de existir.

## Execuções

Windows 11, build Development da árvore de trabalho sobre `b1f67e2ae`, servidor de
salas local (`supervisor.py`) e dois clientes, tudo em loopback.

| Papel | O que foi feito | Resultado |
| --- | --- | --- |
| Offline | Título, criador, menu do Jogo Normal nos quatro idiomas, lista da comunidade e volta | Atendido |
| Offline | Seleção de fases: entrada da comunidade, "Usar esta fase" e volta com ela escolhida | Atendido |
| Offline | Itens iniciais por toque: bomba, fogo, luva, vidas e montaria presentes ao começar | Atendido |
| Offline | Vida Normal para Difícil: Palhaço 8 para 10, Sol 10 para 12, Rainha do Gelo 11 para 14 | Atendido |
| Offline | Ataques exclusivos do Difícil: correntes do Palhaço e estrelas curvas do Sol | Atendido |
| Offline | Stage_3-3 e arena 20 (duas variantes): 60 FPS, sem arte cortada | Atendido |
| Dois clientes e servidor | Stage_3-3: 19 inimigos nos dois, 60 FPS, sem exceções | Atendido |
| Dono, amigo e servidor | Batalha com fase da comunidade escolhida na sala: mesmo mapa nos dois, 59 FPS | Atendido |
| Dono, amigo e servidor | Arena 20 oficial (e a 22) pela sala comum: mesmo mapa e arte nos dois, 60 FPS | Atendido |
| Dono, amigo e servidor | "Fases que Criei" no Difícil: mesmos itens, vidas e montaria nos dois, portal e fase seguinte | Atendido |
| Dono, amigo e servidor | Palhaço no Difícil: vida 10 e correntes iguais nos dois | Atendido |

Python: 38/38 RoomDirectory e 245/245 Ci. EditMode completo: 3257 de 3285 passaram,
27 ignorados ou manuais e uma falha antiga e conhecida
(`OldSaveKeepsPixelPerfectFullscreenAndBlackBars`).

## Limites

- Tudo em loopback, no mesmo PC. Falta WAN, R36H (inclusive o ganho do efeito novo),
  Android com toque real e controle físico.
- O dano nos chefes e a vitória nas fases online vieram de comando de teste.
- O ataque exclusivo da Rainha do Gelo foi conferido pela vida e por teste, não pela tela.
- No teste sintético (`-load-test-server`) a vida volta a 200 a cada segundo, o que
  cancela o ataque de pouca vida: conferir chefes no Difícil sempre em sala comum.
- Queda e reconexão no meio de uma aventura não foram executadas.

## Ajuste pedido pelo artista (mesmo dia)

- Pedras com pelo menos 2 px entre si e decorações somente na grama, na 3-3, na arena 20 e nas miniaturas.
- Efeito da água mais fraco (linhas de luz e bordas azuis). Somente arte e opacidade; o protocolo não mudou.
- Removidas da sala 3 da 3-3 duas plantas quebráveis que estavam dentro de um bloco sólido de coral.
- Conferido offline no jogo: três salas da 3-3 e arena 20. Pendente: online e R36H com esta arte.
- Pipeline: após publicar, os pacotes de versões anteriores saem do servidor. As fases da comunidade ficam em `community`, ao lado do supervisor, fora dessa limpeza. Python Ci: 246/246.

## Publicação que falhou por disco lento

- Apagar 35 GB de pacotes antigos deixou o disco da VPS com gravações de 9 a 24 s. O serviço de salas esperava o banco da comunidade abrir e passou do prazo da ativação; o rollback voltou à versão anterior.
- O serviço agora responde antes, e a comunidade abre em segundo plano, com nova tentativa a cada 30 s. Enquanto isso ela responde 503 `storage`.
- Conferido com um atraso simulado de 6 s: salas em 0,6 s, comunidade em 6,2 s. Python: 39/39 do RoomDirectory e 246/246 do Ci.
