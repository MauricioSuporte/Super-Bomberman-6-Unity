# Modo Roguelike: design e contrato de dados

Fonte de verdade do modo. O código lê os dados de `Assets/Resources/Roguelike/`.
Referências: Hades 1/2 (portas mostram a recompensa, maldições como trato, morte que avança),
Vampire Survivors (evolução e fusão, recompensa constante), Spelunky (salas desenhadas à mão, variadas por regras),
Slay the Spire (escolhas com custo, elites opcionais em poder).

## A run

- 3 mundos de 6 salas: Floresta, Fogo e Gelo. Sala 3 = elite + ajudantes. Sala 6 = chefe (um bomber da IA com modificadores). Elite: 1 modificador no mundo 1 e 2 depois. Chefe: um por mundo. Quem já venceu 2 e 4 runs encontra mais um de cada vez, até 4.
- Ciclo: entra, limpa, pega a recompensa (ou recusa), escolhe a porta que mostra o próximo prêmio, entra. Sem tela intermediária.
- Sala 1: escolha entre bomba, fogo e velocidade, ou nada. Depois das salas 6 e 12: escolher 1 de 3 maldições (vantagem + desvantagem).
- Começa com 1 fogo, 1 bomba e velocidade base. 1 vida. Corações somam. Co-op até 4: a run termina quando todos caem;
  quem caiu volta na sala seguinte se alguém a venceu.
- Dano em pontos: a explosão base tira 10. Inimigos têm vida, os blindados têm armadura (barra amarela) antes da vida.
- Músicas: `Song` no salão, `SongWorld1` a `3` nas salas e `SongBoss` contra os chefes. Sons próprios no tom da música: sala vencida (sobe um degrau por sala), portas, entrar na porta, armadura, elite, fusão, fim da run.
- Ar dos mundos: calor em todo o Fogo e neve em todo o Gelo. Na luta contra o chefe passam tratores (mundo 1), há terremoto (mundo 2) e vento (mundo 3). O chefe usa paleta verde, vermelha/quente ou fria, conforme o mundo.
- Elites perseguem o jogador mais perto pelo caminho mais curto. Quem não é chefe morre com a fumaça e o som dos mundos 1 e 2 do Normal Game.
- Barra de vida: acima do sprite mais alto do dono, sem arredondar a posição; tamanho fixo, uma camada = 40 pontos. Camadas da última à primeira: vermelho, laranja, verde-limão, verde-água, azul, anil, violeta.
- Bombas: 2 tipos no máximo, 3 níveis cada. Antes da fusão cada bomba tem um poder só, na ordem em que os tipos foram achados: a primeira em campo usa o primeiro tipo, a segunda usa o segundo, e as demais são comuns. Control, Pierce e Rubber também preenchem as que sobram, porque no jogo normal valem para todas (`FillsAll`). O visual é sempre o do poder que a bomba tem. Com as duas no nível 3, vencer elite ou chefe funde: toda bomba passa a ter os dois poderes. Vencer elite ou chefe também sobe um nível da bomba mais fraca, com um cartão que avisa. Search e Magnet perseguem o bomber chefe.
- Portas: a sala de elite mostra uma máscara, a do chefe do mundo mostra um bomber coroado, e a perigosa mostra a caveira do modo batalha. Os prêmios aparecem a 3 casas ou mais de quem está em pé, se houver lugar. O que mesmo assim surgir sob alguém só é pego depois que a pessoa sair e voltar.
- Ritmo dos inimigos (`EnemyTemper`): todos andam 50% mais rápido, como no Hard do Normal Game. No mundo 2 viram em toda bifurcação. No mundo 3 também perseguem quem está a até 4 casas.
- Chefe do mundo 1: usa a IA Easy, que percebe bombas tarde e por isso é fácil de acertar, com agressividade própria (`MakeDuelist`). Em toda luta de chefe surgem 2 itens, aos 8 e aos 24 s, longe de todos. O chefe também pode pegá-los.
- Perigo marcado no chão sempre mostra o que vai cair e tem som: foguete para o fogo, bomba para a trilha, gelo para o frio. O aviso dura 1,2 s ou mais.
- Prêmios: nenhum fica encostado em outro nem no caminho do outro (`RogueDirector.OpenCell` com `apart`), porque encostar já é escolher.
- Personagens: abrem só pelas metas deste modo (`RogueProfile.Has`), sem relação com as conquistas. A escolha de cada lugar fica em `RogueProfile` e não muda a dos outros modos (`PlayerPersistentStats.RestoreSelections`). Online vai uma máscara própria, `rogueUnlocks`. Lady Bomber e Bonsaber Bomber não têm posição nela, então ficam livres nas salas online, como nos outros modos. L e R trocam a roupa, e a tela mostra os itens iniciais com ícones.
- Pausa: esquerda e direita percorrem tudo o que o jogador carrega, com a descrição de cada item, o nível atual da bomba e o seguinte. É local em cada peer.
- Chão frágil: o visível quebra na segunda passagem e volta; o escondido (`z`) quebra uma vez e fica quebrado. Salas de gelo podem ter bolas de neve (`o`), que rolam com uma explosão e esmagam o que houver embaixo.

| Bomba | Nv 1 | Nv 2 | Nv 3 |
|---|---|---|---|
| Power | alcance 5 | 10 | 15 |
| Pierce | atravessa 1 bloco | 2 | 3 (dano não cai ao atravessar inimigos) |
| Control | atraso 1,0 s | 0,75 s | 0,5 s |
| Rubber | 1 quique | 2 | 3 (fundida: quiques originais, cada quique livre deixa uma cópia) |
| Magnet | puxa de 3 casas | 5 | 8 |
| Search | persegue por 2 casas, a 1/3 da velocidade | 3, a metade | 4, inteira |

## Alvo de progressão

Um jogador médio chega na sala 3 na run 1, na 6 na run 2 e avança cerca de 3 salas por run. A média vem de aprendizado,
desbloqueios e oficina somados. Um jogador ótimo pode passar disso; ninguém é barrado por um muro artificial.
Toda morte mostra: sala alcançada, recorde, faíscas ganhas, o que foi desbloqueado e o próximo desbloqueio mais perto.

## Contrato: `content.json`

```json
{ "characters":[...], "relics":[...], "curses":[...], "upgrades":[...], "modifiers":[...] }
```

Todo item: `id`, `name` e `desc` com 4 textos na ordem **en, pt, es, ja**; `effects` (string); `unlock` (string, vazia = livre desde o início).
Textos curtos: nome até 18 caracteres, descrição até 80 (japonês até 40).

- characters: `id` = nome da pasta (Bomberman, BigBomber, BonsaberBomber, Bookworm, CossackBomber, GrampaBomber, KamikazeBomber,
  LadyBomber, MechaBomber, MinerBomber, TinyBomber). Bomberman: sem efeitos e único livre no começo.
- relics: também `rarity` 1..3 e `icon` "coluna,linha" (preenchido pela arte). Nenhuma livre no começo.
- curses: também `drawback` (string de efeitos ruins, sorteada em separado). O jogo junta um `effects` e um `drawback`:
  então `curses` é uma lista com `kind` "boon" ou "bane", cada uma com um só lado.
- upgrades (oficina, compradas com faíscas): também `costs` (lista de inteiros, um por nível). `effects` vale por nível.
- modifiers (elites e chefes): também `boss` true/false (pode em chefe), `tier` 1..3 (mundo mínimo).

### Efeitos: `"chave:valor;chave:valor"`, somados

Jogador:
`damage` % de dano · `fire` · `bombs` · `speed` (passos) · `hearts` · `fuse` % do pavio (negativo = mais rápido) ·
`armorBreak` % contra armadura · `eliteDamage` % · `bossDamage` % · `chain` % por bomba anterior na reação ·
`crit` % de chance de dano dobrado · `opener` % contra vida cheia · `lastStand` % com 1 coração ou menos ·
`close` % a até 1 casa do centro · `far` % por casa de distância · `burn` dano por segundo durante 3 s ·
`chill` % de chance de atordoar por 1 s · `moved` % se a bomba foi chutada/socada/lançada · `solo` % se era a única bomba em campo ·
`mounted` % montado · `shield` golpes absorvidos por sala · `revive` por run · `healRooms` ganha 1 coração a cada N salas limpas ·
`luck` % de prêmio raro · `rerolls` por run · `choices` opções a mais em relíquias · `sparks` % de faíscas ·
`thorns` dano em quem encosta em você · `startBomb` 1 = começa com uma bomba especial sorteada · `startRelic` · `startEgg` ·
`kick` `punch` `glove` `line` `blockPass` `bombPass` `fullFire` = 1 liga a habilidade.

Mundo (maldições/oficina): `enemyHp` % · `enemySpeed` % · `enemyCount` a mais por sala · `enemyArmor` pontos de armadura em todos ·
`hiddenDoors` 1 = portas sem ícone · `noHearts` 1 = corações não aparecem · `dark` 1 = salas escuras.

Modificadores (elite/chefe): `hp` % · `armor` pontos · `speed` % · `regen` pontos/s · `split` N menores ao morrer ·
`bombTrail` 1 = solta bombas periodicamente · `summon` segundos entre reforços · `shieldPhase` segundos entre escudos de 2 s ·
`rage` % de velocidade abaixo de metade da vida · `blink` segundos entre teleportes · `meteor` segundos entre explosões avisadas no chão ·
`frost` 1 = golpe... congela o jogador próximo por 0,6 s a cada 6 s, com aviso.

### Desbloqueios: `"contador:valor"`

Contadores do perfil: `runs` `deaths` `wins` `rooms` `best` (sala mais longe, 1..18) `kills` `elites` `bosses` `armorBreaks`
`fusions` `maxLevel` (bombas levadas ao nv 3) `chain` (maior reação) `flawless` (salas sem dano) `curses` `relics` (pegas)
`hearts` `refused` (prêmios recusados) `sparks` (ganhas no total) `movedKills` `critKills` `coopRooms`.

## Contrato: `rooms.txt`

Cada sala tem 11 linhas de 13 caracteres, depois `~` e outras 11 linhas de mecanismos (ou nada, se não tiver).

```
@ id=forest_crossing kind=normal worlds=1 min=1 max=2 size=6 effects=Rain note="o que a sala ensina"
.............
.#.#.a.a.#.#.
...
~
.............
```

`kind`: normal, elite, boss. `worlds`: lista (1, 2, 3 ou `1,2,3`). `min`/`max`: salas em que pode aparecer. `size`: quantos inimigos cabem bem.
`effects` opcional: Rain, Snow, Heat, Darkness, Night, Thunder, Wind, Fish (separados por +).

Layout: `.` chão · `#` parede · `x` bloco quebrável fixo (raro, o jogo espalha os outros) · `+` casa que fica sempre livre ·
`1`..`4` início dos jogadores · `e` posição de inimigo comum · `h` posição de inimigo pesado/atirador · `E` elite · `B` chefe ·
`R` centro da recompensa · `D` porta (3 por sala). Tudo que não é parede ou bloco é chão andável.
Mecanismos: `.` ou um símbolo de `StageGimmick.cs` (as peças `large` ocupam uma área maior; veja `CustomLayout.cs`).
O gerador espelha a sala na horizontal e/ou vertical, girando os mecanismos direcionais.

### Regras obrigatórias (verificadas por `Tools/Roguelike/check_rooms.py` e pelo teste do Unity)

1. Todos os inícios, inimigos, recompensa e portas são alcançáveis SEM quebrar bloco e sem passar por mecanismo sólido.
2. Todo início tem fuga da própria bomba: a pelo menos 2 casas há uma esquina livre.
3. Inimigo a 5 ou mais passos de qualquer início. Inícios juntos (co-op entra pela mesma porta).
4. `R` tem 1 casa livre de cada lado na horizontal (3 pedestais). Portas longe entre si (3+) e longe dos inícios.
5. Os blocos são sorteados pela semente: 35% das casas livres, metade do padrão do modo batalha, sem itens. O caminho até portas, prêmio e elite fica aberto.
   A grade de 30 pilares é a base: no máximo 4 podem faltar, e nenhum corredor passa de 3 casas sem saída lateral.
6. Nenhum corredor sem saída com mais de 2 casas, exceto quando é a armadilha que a nota descreve.
