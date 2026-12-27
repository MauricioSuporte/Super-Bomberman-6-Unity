# Modo infinito: evidência de validação (27/12/2026)

Árvore de trabalho sobre `e97672602`, protocolo 95. Desenho em [Docs/endless/design.md](../../endless/design.md).

| Papel | O que foi feito | Resultado |
| --- | --- | --- |
| Offline, 1 e 4 jogadores | `RoguePlayCheck -rogueMode endless`: rodadas 1 a 3, 8 a 10 (escura e rival) e 25 a 27, portal, recorde, nova partida, saída | Atendido. 0,3 a 0,7 s entre entrar no portal e a próxima luta |
| Online | Servidor dedicado e dois clientes, 11 rodadas com o rival, o pântano e uma rodada escura, derrota, nova partida (`smoke_online.py --mode Endless`) | Atendido em loopback: mesmas fases, inimigos, portal e água vistos pelos dois |
| Testes | `EndlessEditModeTests`: 40 rodadas por semente com 1 e 4 jogadores, cantos seguros, dificuldade crescente, recorde, quatro idiomas | Atendido |

## Defeitos achados e corrigidos na validação

- O portal abria no escuro e não era visto na rodada noturna. Agora a luz volta quando a rodada acaba.
- Os botões da tela não respondiam no menu do modo.

## Limites

- Não há ranking online. O recorde fica no perfil de cada jogador.
- R36H, Android em aparelho, macOS, controle físico, WAN e três ou quatro clientes: sem execução.
