# Comunidade de fases

Jogadores publicam fases do Modo Batalha e aventuras do Jogo Normal. Os outros
encontram, jogam sozinhos, com amigos no mesmo aparelho ou online, e curtem.

## Como funciona

- O servidor das salas (`Tools/RoomDirectory/supervisor.py`) também guarda a
  lista, em SQLite, na pasta `community/` ao lado dele: `~/sb6/community/`. Ela
  fica fora de `server/`, por isso uma publicação do jogo não a apaga.
- O que se guarda é só o código da fase, um texto de 1 a alguns KB. A lista já
  traz o código, então escolher uma fase não baixa mais nada: o jogo monta a
  sala e desenha a miniatura com as peças que já tem.
- Um código publicado nunca é alterado nem convertido pelo servidor.
- Nenhum pedido da comunidade leva versão ou identidade de build. Salas online
  continuam exigindo a mesma versão entre os jogadores.

## Onde fica

- Aventuras: Jogo Normal, opção Fases da Comunidade do Save File Menu.
- Arenas: Modo Batalha, depois da última fase na seleção.
- O criador de fases só publica. A própria fase publicada é retirada pela lista do modo dela, em MINHAS.
- As listas começam em BUSCAR FASES, seguidas das últimas jogadas no aparelho. Numa sala online aparecem só as que o dono trouxe; para levar uma nova, escolha JOGAR ONLINE na página da fase antes de abrir a sala.

## Regras

| Regra | Onde |
| --- | --- |
| 20 fases publicadas por jogador, somando os dois modos | Servidor |
| Nome da fase e do autor com até 16 caracteres | Jogo e servidor |
| Aventura só é publicada depois que o autor vence todas as fases, da primeira à última, sem sair | Jogo (`CommunityBook`) |
| Mudar uma parede, inimigo ou regra anula a prova; mudar o nome não | `CommunityCode.Digest` |
| O mesmo desenho não é publicado duas vezes | Servidor |
| Uma curtida por jogador, nunca na própria fase | Servidor |
| A partida de prova não conta em nada, pois acontece antes da publicação | Jogo |
| Melhor tempo só de quem começou na primeira fase e não parou; não pode ser menor que 1 s por fase nem maior que o tempo real decorrido | Jogo e servidor |
| Em uma sala online, só o dono informa: uma partida de seis conta uma vez, com o nome dele | `CommunityPlay` |
| Cinco denúncias, se forem mais que as curtidas, escondem a fase até alguém olhar | Servidor |
| Imagens próprias do autor não são enviadas; os outros veem o tile padrão | `DropUserTiles` |

O servidor não simula a aventura, então confia no jogo quanto à prova e ao
tempo. Um jogo modificado pode mentir dentro dos limites acima.

## Identidade

Não há conta nem senha. O jogo cria uma chave aleatória em `community.json`, ao
lado do save. O servidor só guarda o resumo SHA-256 dela. O arquivo é separado
porque o save viaja para salas online e a chave não pode viajar. Quem perde o
arquivo não consegue mais tirar as próprias fases do ar. Endereços IP só servem
para limitar abusos, em memória, e nunca são gravados.

## Códigos em versões futuras

Ao mudar o criador de fases, o que já foi publicado precisa continuar abrindo:

1. Só acrescente: peças, inimigos, itens e chefes novos entram no fim das listas.
   Nada muda de lugar, de letra ou de nome. `OldPlacesInTheListsStayWhereTheyAre`
   reprova se mudar.
2. Campo novo em `CustomStage` precisa de um valor padrão que mantenha a fase
   antiga igual. Não aumente `CustomStage.Version` por causa de um campo novo.
3. `CommunityCodes.txt` tem códigos reais de cada versão. Acrescente linhas com
   `WriteTheCodesOfThisVersion`; nunca troque nem apague as antigas.
4. Um jogo antigo abre códigos mais novos sem as peças que não conhece e avisa.

## Administração

No servidor, com a conta do serviço, em `~/sb6`:

```sh
python3 supervisor.py community reported      # fases denunciadas
python3 supervisor.py community restore ID    # volta para a lista e zera denúncias
python3 supervisor.py community remove ID     # apaga
python3 supervisor.py community ban ID        # apaga tudo do autor e o bloqueia
```

O servidor faz uma cópia por dia da semana em `community/backup/`. Ela está no
mesmo disco: copie a pasta para outro lugar de vez em quando.

## Pedidos

`GET /community/stages` (`kind`, `sort`, `show`, `q`, `author`, `page`, `seed`),
`GET /community/stages/ID`, `POST /community/publish` e
`POST /community/stages/ID/{like,start,clear,report,delete}`. A chave vai no
cabeçalho `X-Player-Key`. Erros trazem uma palavra em `error`, com texto nas
quatro línguas em `StageText` (`Community_...`).
