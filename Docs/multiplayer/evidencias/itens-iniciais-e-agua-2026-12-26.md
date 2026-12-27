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

## Ajustes do modo batalha, Discord e atualizador (2026-12-26, noite)

| Item | Conferido | Resultado |
|---|---|---|
| Vulcão (arena 19) sólido, borda da 3-2, olhos no centro | Offline na tela; online com dois clientes | Atendido |
| Blocos quebrados pelo meteoro | Servidor e dois clientes: 57 para 51 blocos, mapas iguais | Atendido |
| Pulo da arena 16 com L, por cima de tudo e pela borda | Offline na tela; online com montaria: nenhum quadro com Louie ou piloto oculto nos dois clientes | Atendido |
| Dica do pulo na contagem | Offline em português, japonês e espanhol; online em inglês | Atendido |
| Vitória montada | Online, nas duas telas | Atendido |
| Água nas laterais da arena 21 | Offline na tela | Atendido |
| Explosão sobre o gêiser da arena 20 | Offline: o jogador que carrega o salto morre. Online: perde vida no servidor e o fogo passa nas duas telas | Atendido |
| Bomba de borracha mantém a direção sobre tile ocupado | Testes EditMode do servidor e da previsão do cliente | Falta partida online real |
| Convite do Discord | O Discord recusa `party.id` igual ao segredo e aceita o formato novo | Falta aceitar o convite com duas contas |
| Atualizador apaga download, extração e backup | Testes do executável Windows e do Python Linux; limpeza ao iniciar em EditMode | Falta uma atualização real publicada |

- Na campanha (3-3) os gêiseres continuam barrando o fogo. Só as arenas do modo batalha mudaram.
- Gêiseres ainda não aceitam bomba nem item. A IA deixou de usá-los como abrigo.
- `SB6Updater-*` só fica na pasta temporária se a restauração do backup falhar (`recovery-needed.txt`). As sobras antigas saem 15 s depois de abrir o jogo no Windows; no Linux, após duas horas sem uso. Android e PortMaster já limpavam.
- As imagens do Rich Presence estão em `Docs/discord`; o nome do arquivo é a chave. Sem o envio no portal do Discord, a presença aparece sem imagem.
- Nenhuma mensagem de rede mudou; o protocolo segue 92.
- EditMode completo: 3259 de 3289 passaram e 3 falharam. Duas eram do recife, que passou de 44 para 15 quadros com a mesma duração; teste atualizado e aprovado. A outra é a falha conhecida `OldSaveKeepsPixelPerfectFullscreenAndBlackBars`.
- Python: 249/249 do Ci e 39/39 do RoomDirectory.
- Pendente: WAN, R36H, Android, controle físico.

## Quique, ouriços, retratos e Bonsaber (2026-12-27)

| Item | Conferido | Resultado |
|---|---|---|
| Miniatura da arena 20 e da comunidade com a água da fase | Imagem comparada com a fase | Atendido |
| Pousar em bomba quica até um piso livre, mesmo que ela ainda deixe passar | Offline: arena 16, gêiser da 20, mola da 2-3. Online na 16: servidor e dois clientes no mesmo piso | Atendido |
| Sem lugar para pousar, morre (cerca de 8 s na arena 16) | Offline, linha toda fechada | Atendido |
| Pousar em explosão ou bloco do sudden death mata | Offline: explosão na 16 e no gêiser, bloco na 16 | Atendido; falta o bloco online |
| Chute logo após plantar | Offline: sai com 0,69 tile de distância ou mais, e não com 0,5 | Já era assim; sem mudança |
| Ouriços em momentos sorteados | Offline na tela da arena 20: os quatro lados deixaram de se mexer juntos | Atendido |
| Jogador sem colisão ao perder o Louie na mola | Reproduzido na versão publicada; nove casos com a correção terminam com colisão. Online no gêiser, dois clientes | Atendido |
| Retratos de Grampa, Cossack e Bonsaber | Todas as paletas em teste; seleção na tela | Atendido |
| Bonsaber jogável | Offline: andar, montar, visor, morte. Online: visto pelo outro cliente, com HUD | Atendido |

- O quique da arena 16 acontecia só sobre bomba sólida. Agora qualquer bomba no chão conta para quem cai do ar.
- Ouriços: intervalo de 3,5 a 9,5 s entre movimentos, por grupo (15 na arena 20, 36 na 3-3). Os que dividem o mesmo tile andam juntos. É só arte: cada tela sorteia o seu.
- A mola espera o desmonte terminar antes de lançar. O quique de desmonte não começa com o jogador no ar.
- `BonsaberBomber` nasce liberado, com a paleta de 43 cores do Kamikaze. A folha final do artista, com os quadros 81 a 92 de costas, substituiu a provisória; os testes não foram repetidos depois da troca, por pedido.
- As molduras vermelhas dos retratos da HUD não vieram na folha e foram acrescentadas.
- Falta a pose de foco do Cossack na seleção: por ora repete a neutra. Bonsaber recebeu a dele, e Grampa e Bookworm receberam correções na deles.
- A seleção passou a usar no máximo duas linhas; com onze personagens, a terceira cobria a prévia.
- Nenhuma mensagem de rede mudou; o protocolo segue 92. Cliente antigo não tem a folha do Bonsaber: publicar cliente e servidor juntos.
- Por pedido, só rodaram os testes ligados a estes ajustes. Pendente: suíte completa, WAN, R36H, Android.

## Impulso das cordas da arena 11 (2026-12-27)

- A proteção valia pela duração prevista do voo. Quando algo o interrompia no começo, sobrava invencibilidade no chão. Agora ela acaba junto com o voo.
- Bombas não interrompem mais o impulso. Quem termina em cima de uma quica adiante, como nos outros pousos.
- Blocos destrutíveis e peças sólidas do criador agora param o impulso; antes só bomba e bloco duro paravam. Quem tem o item de atravessar blocos continua passando.
- As IAs calculam o voo pelas mesmas regras e evitam terminar em cima de bomba.
- Nenhuma mensagem de rede mudou; o servidor decide e o protocolo segue 92.
- Conferido: offline, voo livre, bomba no caminho, bomba no fim, bomba própria embaixo, bloco destrutível à frente e colado; online (servidor e dois clientes), voo por cima de bomba com o mesmo pouso nas três telas e nenhum erro; 89 testes EditMode ligados aos ajustes. O bloco destrutível não foi repetido online. Pendente: WAN, R36H, Android.
