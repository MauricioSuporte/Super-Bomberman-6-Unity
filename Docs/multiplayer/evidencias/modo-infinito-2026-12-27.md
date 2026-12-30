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

## Segunda rodada: biomas, músicas, relógio e portal

Árvore de trabalho sobre `6abbcd013`, protocolo 96.

| Papel | O que foi feito | Resultado |
| --- | --- | --- |
| Offline, 1 jogador | `RoguePlayCheck -rogueMode endless`: relógio depois da luta, música trocada na pausa, jogador preso no centro do portal com o direcional apertado, biomas, olhos no escuro | Atendido |
| Offline, 4 jogadores | O mesmo, com proteção de 3 s no início de cada rodada | Atendido até a rodada 27 |
| Mecanismos | `-rogueMode lab`: iglu, buraco, bola de neve, pinguim e os dois chãos frágeis, no gelo e na floresta | Atendido |
| Online | Servidor dedicado e dois clientes, 11 rodadas; decorações do gelo e música comparadas com o servidor | Atendido em loopback: 15 e 16 peças ao lado do gelo no servidor e nos dois clientes, mesma música, relógio andando |

Defeito achado: na rodada 25 um inimigo rápido na mesma linha aberta derrubou o jogador em menos de 2 s. Daí a proteção no início.

## Limites

- Não há ranking online. O recorde fica no perfil de cada jogador.
- R36H, Android em aparelho, macOS, controle físico, WAN e três ou quatro clientes: sem execução.

## Dificuldade pela metade e inimigos da fase 3-5 (30/12/2026)

Sem mudança de mensagem ou de protocolo (103): o servidor sorteia, decide e envia o resultado como antes.

- Modo Infinito: tudo o que cresce por rodada cresce na metade do ritmo (`RoundThirtyIsAsHardAsFifteenWas`).
- Boneco de neve: 50% de chance de pular de cada explosão, um sorteio por explosão (`SnowManAnswersHalfOfTheBlastsAndKeepsItsAnswer`).
- Yeti93: vê o jogador a até 3 casas; a corrida continua em +50%.
- Korobokkuru: sofre dano quando pousa sobre chama (`KorobokkuruIsHurtByAFlameWhereItLands`).

Limite: esses três comportamentos não foram conferidos em partida com dois jogadores online.
