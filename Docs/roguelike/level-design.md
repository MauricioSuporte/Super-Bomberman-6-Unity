# Level design do modo Roguelike

Estudo que sustenta as salas de `Assets/Resources/Roguelike/rooms.txt` e a composição de `enemies.json`.
O contrato (símbolos, regras obrigatórias) está em [design.md](design.md). Aqui está o **porquê** e o **como julgar** uma sala.
Verificação: `python Tools/Roguelike/check_rooms.py` (com `--show ID` para desenhar uma sala).

## 1. O que os outros jogos ensinam

| Fonte | O que ela mostra | Regra aqui |
|---|---|---|
| [Hades, relato de Ed Gorinstein](https://threadreaderapp.com/thread/1311777010239193088) | Cada bioma tem princípios próprios. Salas menores abrem o bioma, as maiores fecham. Armadilha é coadjuvante, sempre útil, nunca o foco. Inimigos preferem pontos do seu tipo. O mapa espelha para casar com a saída. | Assinatura por mundo (seção 4), curva por sala (seção 5), `e` e `h` separados, 4 espelhos sempre válidos |
| [Spelunky, lições de Darius Kazemi](https://tinysubversions.com/spelunkyGen2/index.html) | Molde fixo feito à mão, com pedaços de conteúdo variável. As saídas do molde nunca mudam; o miolo sim. | Paredes e mecanismo fixos, blocos sorteados. O sorteio nunca fecha o caminho |
| [Bombslinger, relato dos autores](https://www.moddb.com/features/crafting-the-rooms-and-levels-of-bombslinger) (*) | Testaram salas geradas e voltaram para salas feitas à mão, sorteando só a ordem. Espaço demais deixa o jogo de bomba sem graça. Em volta de bomba e bloco duro nada deve prender o andar. | Grade de 13 x 11, uma praça por sala no máximo, nenhuma casa sem fuga |
| [Into the Breach, entrevista](https://gamedeveloper.com/game-platforms/road-to-the-igf-subset-games-i-into-the-breach-i-) e [clareza](https://gamedeveloper.com/design/-i-into-the-breach-i-dev-on-ui-design-sacrifice-cool-ideas-for-the-sake-of-clarity-every-time-) | Toda morte deve parecer culpa do jogador. O ataque é anunciado. Ideia boa que não se explica sozinha é cortada. | Só perigos com aviso, um mecanismo principal por sala, pesado visível desde a entrada |
| [O problema da porta](https://gamedeveloper.com/design/the-door-problem-of-combat-design) | O jogador briga da porta se ela for mais segura que a arena. Dê um apoio logo à frente, prêmio no meio e informação que só se vê avançando. | Primeira cobertura a 2 ou 3 casas do início, tentação no centro, segunda rota pelas costas |

(*) O site recusou a leitura direta; o resumo vem dos trechos mostrados pela busca.

## 2. O que muda quando a arma é uma bomba

Estas são conclusões nossas, a partir das regras do jogo:

- **A bomba é uma parede com relógio.** Ela bloqueia o corredor antes de abrir. Toda rota precisa de uma segunda saída.
- **A explosão é uma cruz.** Retas longas favorecem quem ataca; esquinas favorecem quem foge. A sala boa alterna as duas.
- **O alcance cresce na run.** Uma esquina protege com fogo 1 e com fogo 15. Distância não: por isso a fuga é medida com alcance infinito.
- **O inimigo anda em grade e decide em cruzamentos.** Cada pilar removido muda a rota dele. Cruzamento é onde se arma a emboscada.
- **Com 1 bomba, esperar é o custo.** No começo a sala precisa dar algo a fazer durante o pavio: contornar, atrair, reposicionar.
- **Quem persegue é derrotado em laço; quem atira é derrotado em esquina; quem investe é derrotado em bolso lateral.**

## 3. Regras para desenhar

A primeira leva foi reprovada pelo dono do jogo: corredores paralelos, peças sem relação entre si, chefes em praça vazia.
A causa era tratar a sala como masmorra. Bomberman é uma **grade de pilares**: cada casa tem saída para o lado a no máximo um passo,
e é isso que deixa plantar e fugir em qualquer lugar. As arenas do modo batalha nunca abandonam essa grade. Aqui também não.

1. **Comece pela grade intacta**: 30 pilares, nas casas de coluna e linha ímpares (a partir de 0). No máximo 4 podem faltar.
2. **Um motivo simétrico por sala**: anel de pólvora, laço de esteira, quatro copas, ímãs. Um ímã fica na rua, nunca no lugar de um pilar, com duas casas `+` à frente, como na arena 14, e nunca de frente para outro: a bomba ficaria indo e voltando. O mecanismo segue as ruas da grade ou troca um pilar.
3. **Paredes extras só juntam pilares vizinhos**: muros curtos em L, S ou T. Nunca um trecho de mais de 3 casas com parede dos dois lados.
4. **Chefe luta em arena**, não em praça: ao menos 26 pilares. Os dois lados são bombers e os dois precisam de cobertura.
5. **Blocos não são desenhados.** O jogo espalha 35% das casas livres, metade da arena padrão do modo batalha, em pares espelhados. Dão uso à Pierce e não escondem itens. Início, inimigos, prêmio e portas ficam livres, e sempre sobra um caminho aberto até eles.
6. **Intenção em uma frase**, com uma escolha dentro. Se a frase servir para outra sala, uma das duas sobra.
7. **Entrada segura**: desenhe os quatro inícios juntos, num canto ou no centro de um lado, com inimigo a 5 passos ou mais. No jogo cada jogador vai para um canto só dele (`RogueRooms.TakeCorners`): o jogador 1 no canto mais perto do `1` do desenho, o 2 no canto oposto. Os inimigos que ficariam a menos de 5 passos de um canto usado mudam de casa, e a rota até um abrigo fica sem blocos, como no criador de fases.
8. **Prêmio no eixo**, com 2 casas livres de cada lado e sem mecanismo embaixo. **Portas** na borda, longe da entrada e entre si.
9. **Pesado à vista.** `h`, `E` e `B` nunca sob copa ou iglu.
10. **Um mecanismo principal.** O clima só acompanha, exceto quando ele é o mecanismo.
11. **Nada pode trancar.** Gelo quebrado conta como buraco e pedra empurrada conta como parede.

## 4. Assinatura de cada mundo

| Mundo | Pergunta que ele faz | Mecanismos | Como a sala mata |
|---|---|---|---|
| 1 Floresta | "Quem vê quem?" | copas, trampolins, pedras que o fogo empurra, chão de fogo máximo, chuva e vento | falta de atenção: inimigo leve sob a copa, bomba levada pelo vento |
| 2 Fogo | "O que mais vai explodir junto?" | pólvora, dinamite, bloco explosivo, esteira, vulcão, caldeira, grade | ganância: a reação em cadeia volta para quem acendeu |
| 3 Gelo | "Esse caminho ainda existe na volta?" | gelo fino, iglu, pinguim, choque, ímã, fenda e pedra | plano curto: o atalho gasto, a porta elétrica fechada |

Detalhes de comportamento que guiaram o desenho (lidos no código):

- **Gelo fino:** racha no primeiro passo, vira buraco depois do segundo e volta em 15 s. Nunca é a única rota.
- **Pedra:** o fogo empurra 1 casa. Tapa buraco e vira chão. Não para sobre outro mecanismo.
- **Choque:** 1 s de aviso, 2 s ligado, a cada 8 a 14 s. Só fere jogador. Há sempre outra passagem.
- **Pinguim e vulcão:** marcam a casa antes. Precisam de chão aberto em volta, nunca de corredor.
- **Ímã:** puxa bomba na reta, até 12 casas. O bloco no meio da reta interrompe, por isso a rua dele fica livre de paredes.
- **Esteira:** só leva jogador e bomba, inimigo não. A favor 4/3 da velocidade, contra 2/3.
- **Caldeira:** ocupa 3 x 3 mais a porta embaixo. Deixe 2 casas livres acima **e** abaixo, porque a sala é espelhada.
- **Dinamite** alcança 2 casas; **bloco explosivo** alcança 5 e atravessa. O segundo vai longe dos inícios.
- **Barril** não foi usado: ele sempre rola para baixo e só atordoa jogador, então metade dos espelhos perde o sentido.

## 5. Curva dentro do mundo

| Sala | Papel | Exemplo |
|---|---|---|
| 1 e 2 | Ensina: mecanismo visto de longe, com rota que o ignora | `forest_crossing`, `fire_fuse_ring`, `ice_thin_lake` |
| 3 | Testa: um elite com 2 ajudantes, arena legível | `forest_duel_grove`, `fire_crucible`, `ice_rink` |
| 4 e 5 | Combina: mecanismo mais papéis que se ajudam | `forest_brook`, `fire_powder_h`, `ice_crack_lanes` |
| 6 | Exame: arena de batalha contra outro bomber | `forest_heart`, `fire_caldera`, `ice_throne` |

`min` e `max` se sobrepõem de propósito: cada posição tem ao menos 3 salas possíveis, e com 4 espelhos e o sorteio dos blocos a repetição fica rara.

## 6. Encontros

Monte por **pressão + negação + distração**, não por quantidade:

- **Pressão** (chaser, charger): obriga a andar. Um por vez nas salas 1 e 2.
- **Negação** (shooter, bomber, tank): fecha uma rota. Vai nas posições `h`, com linha de visão para o centro.
- **Distração** (walker, trickster): ocupa a bomba do jogador na hora errada.

| Combinação | Efeito | Contra o quê funciona |
|---|---|---|
| perseguidor + atirador | não dá para fugir em linha reta | jogador que só recua |
| tanque + andarilhos | a bomba boa é gasta nos fracos | jogador apressado |
| bombardeiro + corredor | a rota some por instantes | jogador que decora o caminho |
| trapaceiro + mecanismo | o truque do cenário falha uma vez | jogador que repete a mesma jogada |

Limites: no máximo 2 atiradores por sala, 1 inimigo que se divide, e nenhum `bomber` nas duas primeiras salas do mundo 1.
Inimigos que ficam invulneráveis (Crawler, Kamestone, Rockun, Mageko) não devem ser maioria: esperar não é jogar.

### Vida

Referência de dano por bomba: 10 na sala 1, 25 na 6, 55 na 12, 110 na 18.
Comum cai com 1 a 3 acertos, elite com 6 a 10. Cada acerto dá de 1 a 3 s de invulnerabilidade nos prefabs atuais,
então 10 acertos já são uma luta de cerca de 30 s. Se o modo mudar esse tempo, ajuste a vida junto.

### Quem ficou de fora, e por quê

- **Pintados com água até a metade, mesmo no seco:** Banbo, Base Robot, Bubble Furama, Buroru, Flower 2, Frog, Funya, Furama, Hop Robot, Hover Robot, Lizard Man, Pokapoka, Snail, Submarine Bubble e Trent. O verificador recusa.
- **Do mar por tema:** peixes, águas-vivas, corais, caranguejos, submarinos.
- **Penguin e Zubatto:** só sofrem dano nos 2 s depois de um salto. Com vida em pontos a luta vira espera.
- **Sandpile e Blocker:** soltam blocos sem parar e podem passar do limite de cobertura da sala.

## 7. Visual

| Mundo | Tema (chão e bloco) / parede | O que se vê |
|---|---|---|
| 1 | 16/16, 8/8, 17/16, sempre com o bloco 4 (Jump Zone) | terra e rochas; lago com tocos; terra com flores e rochas |
| 2 | 19/19, 18/13, 3/1-5 | rocha vulcânica; tijolo com fornalhas e bolas de fogo; depósito com fornos e tambores |
| 3 | 22/22, 22/2-7, 22/16 | gelo com neve; gelo com cubos polidos; gelo com rochas |

O mundo 3 usa sempre o chão 22 porque só ele (e o 3-5) troca o gelo fino e o buraco pela arte de gelo.
Os temas 23 e 3-6 parecem claros, mas são chapas de metal: não leem como gelo.

## 8. Revisão hostil

Antes de aceitar uma sala, responda. Um "não" reprova.

1. Se eu apagar o mecanismo, a sala piora? Se não piora, ele é enfeite.
2. Descrevo a sala por telefone em uma frase e a outra pessoa reconhece?
3. Parado no início, vejo o pesado e pelo menos uma porta?
4. Existe um lugar onde eu quero plantar e tenho medo?
5. Fugindo de um perseguidor, consigo dar a volta sem parar?
6. Se eu morrer aqui, sei dizer o que fiz de errado?
7. Alguma casa nunca seria pisada? Então vire parede ou motivo.
8. Ela continua boa de cabeça para baixo e com quatro jogadores?

## 9. O que só o teste jogado responde

- Tempo real por sala com 1 bomba e fogo 1 (meta: 40 a 70 s na sala 1).
- Se a copa atrapalha quem joga em tela pequena ou com quatro jogadores.
- Se o vento de `forest_brook` é justo online com atraso.
- Se o gelo de `ice_rink` se gasta rápido demais com quatro jogadores.
