# Comunidade de fases, 26/12/2026

Regras, códigos e administração: [../comunidade-de-fases.md](../comunidade-de-fases.md).
Protocolo 92, sem mudança de predição ou rollback.

## O que mudou

- Lista de fases publicadas, na tela de título e no criador, com busca por nome,
  autor ou ID, três filtros (modo, ordem e situação), miniatura, curtidas,
  partidas, conclusões, melhor tempo, data e autor.
- Publicação com prova: a aventura só sai depois que o autor a vence inteira.
- Jogar offline, com amigos no mesmo aparelho ou em sala online.
- O servidor das salas guarda os códigos em `~/sb6/community/`.
- As fases padrão dos três chefes grandes agora nascem com os pilares das fases
  originais. Antes era uma arena vazia. As já criadas não mudam sozinhas.
- "Press Start" some nos menus longos da tela de título, onde cobria o logo.

- As fases da água (3-3 e a arena 20) usam a arte nova do recife, com corais,
  esponjas, estrelas e ouriços animados. Só o desenho mudou: as mesmas células
  continuam sólidas (396 e 108). A borda da arena 20 no criador acompanha.

## Execuções

Windows 11, build Development da árvore de trabalho sobre `b1f67e2ae`, servidor
de salas local (`supervisor.py`) e até três clientes, tudo em loopback.

| Papel | O que foi feito | Resultado |
| --- | --- | --- |
| Offline | Lista, filtros por teclado e toque, busca por nome e ID, página da fase nos quatro idiomas | Atendido |
| Offline | Prova de uma aventura de quatro fases, publicação e ID | Atendido |
| Offline | Segundo jogador acha pelo ID, joga e vence: partida, conclusão (100%), tempo e nome | Atendido |
| Offline sem servidor | Aviso com nova tentativa; "Jogadas aqui" lista e abre a partida (60 FPS) | Atendido |
| Dono, amigo e servidor | Aventura da comunidade: sala criada pela lista, mesma fase nos dois, uma partida e uma conclusão contadas por sala | Atendido |
| Dono, amigo e servidor | Fase de batalha com quatro CPUs: mesmo mapa, 60 FPS, uma partida contada (28 para 29) e nenhuma a mais nas rodadas seguintes | Atendido |
| Dois clientes e servidor | Stage_3-3 com a arte nova: 19 inimigos nos dois clientes, 60 FPS, sem exceções | Atendido |
| Dono, amigo e servidor | Outra sala, duas partidas seguidas: uma contagem para cada (30 e 31) | Atendido |
| Dono, amigo e servidor | Arena 20 oficial, variante Recife de Coral, pela sala comum: mesma arte nos dois, 60 FPS, sem exceções | Atendido |
| Offline | Publicação de fase de batalha, recusa de nome vazio e de cópia, remoção pelo dono com confirmação | Atendido |

Python: 38/38 RoomDirectory e 245/245 Ci. EditMode completo: 3245 de 3277
passaram, 30 são ignorados ou manuais e dois falharam:

- `OldSaveKeepsPixelPerfectFullscreenAndBlackBars`, falha antiga e conhecida.
- `LobbyUsesDedicatedDirectoryWithoutStartingLocalServer`, "Errors occurred during
  domain reload": uma consulta de rede em andamento foi cortada ao trocar de teste
  (`Curl error 42`). Passou na suíte completa anterior do mesmo dia e na repetição
  isolada e junto dos demais testes de lobby (37 de 37), então é intermitente; não foi corrigida.

## Limites

- Tudo em loopback e com janelas de 640x560 no mesmo PC. Falta WAN, R36H,
  Android com toque real e controle físico.
- Vitórias e mortes online vieram de comando de teste, não de uma luta jogada.
- O limite de 20 fases por jogador foi conferido no servidor (`test_community.py`),
  não enchendo a lista pela tela.
- Queda e reconexão no meio de uma aventura da comunidade não foram executadas.
- `-load-test-mechanisms` só no servidor derruba os clientes ("Unknown message id"):
  é mensagem exclusiva do teste sintético, precisa do parâmetro nos dois lados.
