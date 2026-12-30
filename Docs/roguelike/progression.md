# Roguelike: progressão, economia e balanceamento

Contrato: [design.md](design.md). Conteúdo: `Assets/Resources/Roguelike/content.json`. Números dos inimigos:
`Assets/Resources/Roguelike/balance.json`. Simulação: `python Tools/Roguelike/simulate.py`.

## 1. O que faz a morte parecer progresso

| Jogo | O que ele faz | O que usamos |
|---|---|---|
| Hades | A história avança quando você morre; a morte é tratada como aprendizado, não como fim ([entrevista com Kasavin](https://inlander.com/culture/hades-writer-greg-kasavin-on-how-he-made-video-game-deaths-drive-a-feel-good-story-22725237), [ensaio](https://www.firstpersonscholar.com/there-is-no-escape/)) | A primeira morte já libera personagem e artefato |
| Hades 2 | Não terminar a run não é falhar ([GamesRadar](https://gamesradar.com/games/hades/hades-2-director-challenges-roguelike-convention-if-you-dont-finish-the-run-it-doesnt-mean-that-you-failed)). Os Arcanos são a evolução permanente, com recursos trazidos das runs ([Shacknews](https://shacknews.com/article/139815/hades-2-arcana-cards-list-how-to-unlock)) | Oficina pequena, paga só com o que a run rendeu |
| Vampire Survivors | Personagens, melhorias e segredos novos a cada run ([The Conversation](https://theconversation.com/vampire-survivors-how-developers-used-gambling-psychology-to-create-a-bafta-winning-game-203613)). O autor diz não saber por que deu certo ([PCGamesN](https://www.pcgamesn.com/vampire-survivors/creator-roguelike-successful)) | 2 a 5 novidades por run no começo |
| Dead Cells | Células compram projetos achados na run, que entram nas próximas ([visão geral](https://scienceinsights.org/how-progression-works-in-dead-cells/)), e melhorias fixas ([PC Gamer](https://pcgamer.com/dead-cells-review)) | Desbloqueio aumenta opções; oficina só empurra |
| Slay the Spire | Balanceado pela taxa de escolha e pela presença em vitórias ([Game Developer](https://gamedeveloper.com/design/how-i-slay-the-spire-i-s-devs-use-data-to-balance-their-roguelike-deck-builder)) | Medir as mesmas duas taxas nos artefatos |
| Isaac | Item ruim liberado dilui o sorteio e pune quem progrediu ([análise](https://urflow.bearblog.dev/roguelites-the-binding-of-isaac)) | Nenhum artefato de enchimento |
| Balatro | 105 curingas livres e 45 por condição, várias alcançadas só jogando, uma delas perder cinco runs ([guia](https://games.gg/balatro/guides/how-to-unlock-everything-balatro/), [lista](https://primagames.com/gaming/how-to-unlock-everything-in-balatro-jokers-decks-vouchers-and-more)) | Condições de morte, recusa e reação em cadeia |

As fontes são entrevistas, críticas e guias. A coluna da direita é decisão nossa, não conclusão delas.

Regras que saíram do estudo:

1. **Morrer paga na hora.** `deaths:1` libera Lady Bomber e Bota de Aço, mesmo se o jogador cair na sala 1.
2. **O prêmio responde ao que você fez.** Reação em cadeia dá artefato de cadeia; recusar prêmio dá artefato de bomba única.
3. **Desbloqueio é opção, não obrigação.** Nenhum artefato é melhor que todos os outros em toda build.
4. **O novo entra na mesma run.** Ao vencer a sala que cumpriu a condição, o item já pode sair no próximo prêmio.
   A simulação assume isso. Sem isso, a run 1 não tem artefatos para oferecer, porque nenhum começa livre.
5. **Sempre há metas perto.** A tela de morte mostra os 3 desbloqueios com a barra mais cheia.

## 2. Linha do tempo (jogador médio simulado)

Run em que metade dos jogadores médios já tem o item:

| Run | Personagens | Artefatos |
|---|---|---|
| 1 | Lady Bomber | Bota de Aço, Boas-Vindas Rudes |
| 2 | Tiny Bomber | Abraço de Urso, Mordedor de Coroa, Voto da Bomba Só, Pavio Dominó, Pavio Curto, Guizos de Sela, Lesma Dourada |
| 3 | | Bolha de Sabão, Abridor de Latas, Cupim do Trono, Pote de Brasas, Última Vela |
| 4 | | Pavio de Trevo, Punho de Mola, Espelho Rachado |
| 5 | Miner, Grampa, Cossack, Kamikaze | Longo Adeus, Dado Viciado, Globo de Neve, Pantufas Fantasma |
| 6 | | Auréola Reserva, Capa de Cacto |
| 7 | | Luvas Borboleta, Saco Sem Fundo, Linha de Pólvora |
| 8 | Bookworm, Bonsaber | Cesta Piquenique, Ninhada Dupla, Vela de Cerco, Mapa da Toupeira |
| 9 | | Galão de Dragão |
| 10 | Big Bomber | |
| 11 | | Pino Certeiro |
| 15 | Mecha Bomber | |
| depois | | Núcleo de Vapor (exige uma fusão) |

O Núcleo de Vapor fica como prestígio. No modelo quase ninguém funde bombas em 15 runs, porque o jogador simulado
não persegue a fusão. Se os testes reais repetirem isso, aumentar a frequência de bombas especiais, não trocar a condição.

## 3. Economia de faíscas

- Sala vencida: 5. Elite: +10. Chefe: +25. Run completa: 90 + 30 + 75 = 195, antes de bônus.
- Vencer duas salas rende 10, o preço exato de Fósforo Longo. A mediana da run 1 compra algo.
- A oficina inteira custa 5775 (45 níveis, 29/12/2026). O começo continua barato; os níveis altos são para quem já vence.
- Teto da oficina: +2 de fogo, bomba e velocidade (2 níveis cada, de propósito), 6 níveis de dano, 3 de coração, 4 de troca, 5 de sorte,
  5 contra chefes, 2 artefatos iniciais, +100% de faíscas (20% por nível). Depois disso só jogar melhor ajuda.
- Preço cresce mais rápido que o ganho por nível: comprar largo é melhor que comprar fundo.

### Moedas (dentro da partida)

- `balance.json`: `goldEnemy` por ponto de custo, `goldElite` 8/12/16, `goldBoss` 12/18, `goldPurse` 16/24/32, 8% dos blocos com `goldTile` 1/2/2.
- Preços do mundo 1: artefato 16/24/34 pela raridade, bomba especial 22, coração 18, habilidade 16, pólvora 14, ovo e básicos 12. `priceWorld` cobra 100/150/200%.
- A bolsa paga 2 ou 3 itens por loja. Uma partida inteira simulada rende cerca de 150 a 250 moedas.
- Economia nas builds: Miner (+40% de moedas), Bookworm (loja 20% mais barata), Big Bomber (loja 25% mais cara), Lesma Dourada, Cartão Fidelidade, Cofrinho,
  Mão de Midas, Imposto, Inflação e, na oficina, Porta-Moedas e Pechincha.

## 4. Lado dos inimigos

- `roomBudget` compra inimigos de `enemies.json` pelo `cost`. O simulador sorteia os mesmos inimigos, com a vida e a armadura do arquivo.
  A vida do arquivo já conta com `hpScale`: não aumentar os dois juntos (isso deixou o mundo 3 cinco vezes mais longo numa versão de teste).
- A vida comum é arredondada para baixo em múltiplos de 5. Um ponto que sobra depois do golpe é um golpe jogado fora.
- O `hp` dos elites é a porcentagem de `eliteHp` do mundo.
- Salas de elite têm poucos ajudantes; salas de chefe têm zero, porque um duelo contra bomber já ocupa a tela.
- `hpScale` cresce de 1,0 a 7,0. Dobrou no fim porque a loja, o item grátis e o prêmio do chefe dão até 9 itens a mais por partida. Sem isso a run ficava mais fácil da sala 7 em diante, pois o dano acumulado ganhava da vida.
- `eliteHp` 65/175/340 e `bossHp` 85/190/320 (eram 120/270/460: o duelo ficava longo, porque o rival desvia). Passam das 7 camadas da barra (7 x 40): as camadas extras ficam todas violeta.
- A dificuldade do chefe vem mais de `bossLevel` (0, 0, 2) que da vida. Chefe esponja é chato.
- `damageStep` 15%: leva 10 a 20 com 7 prêmios de dano, então um artefato certo encurta o caminho.
- `coopHp` 45% e `coopBudget` 35% por jogador extra **não foram simulados**. São ponto de partida.

## 5. Resultado da simulação

### Bombas por metas (29/12/2026)

600 jogadores por perfil, 20 runs. Run em que metade dos jogadores já abriu cada bomba:

| Bomba | Meta | Fraco | Médio | Ótimo |
|---|---|---|---|---|
| Power, Rubber | livres | 0 | 0 | 0 |
| Pierce | 20 inimigos | 4 | 2 | 2 |
| Control | 12 salas | 5 | 3 | 2 |
| Magnet | 4 elites | 7 | 5 | 3 |
| Search | 4 chefes | 9 | 6 | 3 |
| Cherry | 250 inimigos (era 2 vitórias) | 13 | 8 | 6 |

Com 48 artefatos, 44 maldições e a oficina maior, a primeira vitória não saiu do lugar: médio na run 7, ótimo na 4, fraco na 14.
Os 2 prêmios das salas de caveira não estão no simulador.
Os efeitos que dependem do momento (`streak`, `payback`, `rush`, `pop`, `grudge`, `skyfall`) entram no modelo como uma parte estimada do tempo.
O jogador ótimo ainda tem duas runs seguidas sem novidade em 51% dos casos (53% antes).

Medianas do jogador médio com moedas e loja (27/12/2026, 300 jogadores): runs 1 a 8 terminam nas salas 3, 5, 7, 8, 9, 12, 15 e 18.
Primeira vitória, mediana: médio na run 7, ótimo na 4, fraco na 14. `--characters` compara os personagens: todos ficam perto da média, com Bomberman um pouco abaixo de propósito. O texto abaixo é da calibração inicial e explica o método.

2000 jogadores por perfil, 15 runs, semente 6. Sala em que a run terminou (18 inclui vitória):

| Run | Fraco p25/med/p75 | Médio p25/med/p75 | Ótimo p25/med/p75 | Vitórias do médio |
|---|---|---|---|---|
| 1 | 1/2/3 | 2/**3**/6 | 3/6/8 | 0% |
| 2 | 2/3/6 | 3/**6**/8 | 6/9/13 | 0% |
| 3 | 3/4/6 | 3/**7**/9 | 8/13/18 | 3% |
| 4 | 3/4/7 | 5/**9**/13 | 12/18/18 | 8% |
| 5 | 3/6/8 | 7/**11**/16 | 16/18/18 | 17% |
| 6 | 3/6/9 | 9/**13**/18 | 18/18/18 | 26% |
| 7 | 3/8/11 | 11/**16**/18 | 18/18/18 | 39% |
| 8 | 5/9/12 | 12/**18**/18 | 18/18/18 | 48% |
| 10 | 8/11/15 | 15/**18**/18 | 18/18/18 | 64% |
| 15 | 12/15/18 | 18/**18**/18 | 18/18/18 | 85% |

- Primeira vitória, mediana: médio na run 7 (p10 4, p90 10), ótimo na 4 (p10 2), fraco na 14 (p10 9).
- Depois da run 2 o avanço médio é de 2 a 3 salas, não 3 exatas. Somar 3 sempre poria a mediana da vitória antes da 6.
- O mesmo jogador médio sem desbloqueio e sem oficina fica na sala 6 na run 6 e na 9 na run 15, com 1% de vitórias.
  No modelo, o conteúdo pesa mais que a prática. É o ponto mais importante para conferir com gente de verdade.
- Duas runs seguidas sem personagem ou artefato novo, até a run 10: nunca na mediana do médio; 11,3% dos jogadores
  médios passam por isso, quase sempre nas runs 9 e 10. No ótimo são 49,5%, porque ele já abriu quase tudo.

**Limite do modelo.** O perigo por segundo, a pontaria e a curva de aprendizado são suposições ajustadas até dar o alvo.
A simulação prova que os números são coerentes entre si, não que o jogo real terá essa curva. Registrar por run a sala,
o tempo por sala e os golpes recebidos, e trocar `THREAT` e `PROFILES` pelos valores medidos.

## 6. Crítica do próprio conteúdo

- Só 11 de 48 artefatos são número puro, e a maioria deles aponta para um alvo (armadura, elite, chefe) ou tem custo.
- Famílias com três ou mais peças: bomba única (Voto, Pino, Grampa), corpo a corpo (Urso, Toupeira, Tiny),
  bomba movida (Bota, Punho, Luvas, Cossack, Rubber), cadeia (Dominó, Linha, Ninhada, Coro Insano, Miner),
  beira da morte (Vela, Espelho, Valsa, Kamikaze), longe (Adeus, Dragão, Cerco, Power), dano extra (Dado, Pino, Bonsaber).
- Conflitos intencionais: Voto da Bomba Só contra Ninhada Dupla; Última Vela contra Capa de Cacto.
- Maldição: vantagem e desvantagem não usam a mesma chave, então uma nunca apaga a outra. `--check` garante isso.
- Mais fracos: Boas-Vindas Rudes some quando o dano normal já mata em um golpe, e Capa de Cacto depende de sobreviver
  ao toque. Se a taxa de escolha deles ficar abaixo de 15%, refazer.
- Vela de Cerco e a maldição Sapatos de Chumbo tiram atributos: o jogo deve limitar a 1 bomba e à velocidade mínima.
