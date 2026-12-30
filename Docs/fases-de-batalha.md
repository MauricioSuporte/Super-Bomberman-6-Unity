# Fases do Battle Mode: desbloqueio e Castelo dos Balões

## Desbloqueio

A regra inteira está em `BattleStageUnlocks`. As fases 1 a 10 estão sempre abertas.

| Fase | Condição |
| --- | --- |
| 11 | vencer a 10 |
| 12 | vencer a 7 e a 9 |
| 13 | vencer uma fase qualquer |
| 14, 15 | passar da 2-1, da 2-5 |
| 16, 17 | vencer 2, 3 fases diferentes |
| 18, 19, 20, 21, 22, 23 | passar da 2-2, 3-2, 3-3, 3-4, 3-5, 3-6 |
| 24 | vencer 5 fases diferentes |

- Vale qualquer dificuldade do jogo normal, sozinho ou em grupo. Online cada jogador grava no próprio perfil.
- Um save antigo recebe o que já alcançou: fases passadas em qualquer save do perfil e vitórias. Quem já tinha ganhado em uma fase continua com ela.
- As fases 16 a 23 eram abertas para todos. Agora seguem a tabela.
- Em uma sala vale o progresso do dono. O servidor dedicado e os convidados jogam a fase escolhida mesmo sem tê-la.

## Fase 24, Castelo dos Balões

Desenho embutido em `BuiltInArenas`, com o tema 24. Os inimigos são os do jogo normal, nas posições `*`, `@`, `%` e `&` do mapa.

| Variante | Inimigos | Máquinas |
| --- | --- | --- |
| Original | 4 mini balões | tochas |
| Balões gigantes | 2 balões grandes, cada um vira dois pequenos | blocos de empurrar, tochas |
| Salão assombrado | 4 fantasmas | portais, tochas |
| Guarda real | 2 cavaleiros e 2 Dogman | blocos explosivos, tochas |
| Circo | mini balão, morcego, Checker e Dogman | molas, foguetes, tochas |

`BattleFoes` cria os inimigos só onde a partida é decidida (offline ou servidor). Eles esperam o sinal de início, param no fim da rodada e morrem sob os blocos da morte súbita. Os clientes recebem 20 retratos por segundo (`BattleFoeView`) e só desenham. Os COMs desviam deles e às vezes os bombardeiam (`BattleModeComFoesAbility`).

## Fase 22

Uma bola de neve na original e duas em cada variante, presas na primeira linha sobre um bloco que sempre existe. Os pisos frágeis são os invisíveis. A original não tem pinguins.
