# Modo Roguelike, 27/12/2026

Regras e dados: [../../roguelike/design.md](../../roguelike/design.md). Protocolo 93 no cliente e no supervisor.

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

## Limites

- A saída de um jogador online leva a sala de volta ao lobby, como nos outros modos cooperativos. O que a run rendeu fica gravado.
- R36H, Android, macOS, controle físico e WAN: sem execução.
- A curva de progressão vem de simulação com um modelo de jogador estimado, não de pessoas jogando.
- A música foi medida (volume, emenda do loop), não ouvida.
- Três ou quatro clientes online ao mesmo tempo: sem execução.
