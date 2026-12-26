# R36H Pro Max — retomada do benchmark

## Acesso local neste PC

No Windows do projeto, execute pelo PowerShell `python -X utf8 D:/SB6-Local/r36h_sb6.py`.
O retorno esperado é `r36hpromax`, `ark`, alimentação e temperaturas em milésimos de grau.
Para um comando, use `python -X utf8 D:/SB6-Local/r36h_sb6.py "pgrep -a ua_host64"`.
O IP observado é `192.168.100.87` com serviços remotos habilitados no dArkOS4clone.
O cliente OpenSSH em BatchMode falhou por autenticação. O auxiliar local usa Paramiko com
a chave do servidor conferida em known_hosts e senha do Gerenciador de Credenciais do
Windows, entrada `SB6/R36HProMax/ark`. A autenticação dispensa SSH Agent. Se o proprietário
alterar a senha, ele pode renová-la interativamente com `--renew`. Não exibir a senha nem
copiar credenciais para o Git. Se o IP ou a chave mudar, conferir primeiro no aparelho.
Dependências locais em `D:/SB6-Local/Archive/R36H1214/deps`.

Para SFTP ou execução pelo Python, use o mesmo usuário Windows e o auxiliar fora do Git.

```python
import sys
sys.path.insert(0, "D:/SB6-Local")
import r36h_sb6
with r36h_sb6.connect() as client, client.open_sftp() as sftp:
    sftp.chdir("/roms/ports/sb6fps/game/data/external")
    print(sorted(f for f in sftp.listdir() if f.endswith(".csv")))
```

## Operação

- [Guia do diagnóstico](fps.md). Mantenha o jogo normal em `superbomberman6` separado de `sb6fps`.
  Selecione o percurso em `/roms/ports/sb6fps/game/data/external/fps-scenes.txt` e abra SB6 FPS
  pelo EmulationStation. Aguarde o CSV e seu .done e restaure `quick`. Use Select + Start para sair.
- O controle GO-Super observado usa event2. Confirmar antes o nome e a seleção no menu.
  O botão de confirmar é 305, Select e Start são 704 e 705. Um toque pode apenas acordar a tela.
  Não encerrar o EmulationStation. Conferir o processo e o caminho com `pgrep -a ua_host64`.
- Registrar alimentação, resolução original 1024×768 e modo Estender (Esticado, valor 2). Monitorar
  thermal_zone0 e thermal_zone1. O sensor da bateria já ficou fixo em 18,8 °C.
  O usuário pediu diagnóstico sem corte adicional. Manter as proteções do SO.
- O hall é uma cena própria. A 3-7 e a 3-8 reutilizam essa cena pelo World3HallPortalSelectionController
  e World3HallStageSevenSequence. Medir separadamente após DuelActive. O teste original tinha
  48 linhas, sem os dois combates. O novo percurso gameplay tem 50 e rooms tem 20.
- Base local em `D:/SB6-Local/Archive/fpsfinal1216`, com APK, ZIP, CSV, resultados EditMode,
  sensores e hashes. O ZIP antigo não contém os dois duelos. A versão antiga registrou todas
  as 48 linhas válidas. 24 tiveram média >= 59,5 e 9 passaram também no p99 e máximo.
  A segunda sala da 3-4 repetiu a queda em duas execuções, com 9,16 e 9,21 FPS.
  Não concluir que a câmera é a causa. A 3-2 também cai com câmera fixa.

## Referência de 16/12/2026


Campanha com quatro humanos simulados e proteção contra dano. Batalha com um humano simulado e cinco COM Hard. Cada amostra completa cobre 2,25 s de jogo. A medição exclui a carga e as transições. O hall fica em repouso. A câmera recebe um alvo de teste nas áreas com rolagem.

A meta exige média de pelo menos 59,5 FPS, p99 de até 20 ms e nenhum quadro acima de 25 ms. Uma amostra inválida fica sem FPS na tabela. O p99 é o intervalo que abrange 99% dos quadros. A câmera usa pixels de referência.

O maior valor registrado nos sensores das zonas 0 e 1 foi 80.8 °C. As etapas somaram 409 segundos, além da abertura e do encerramento do aplicativo.

Arquivo de origem `fps-20261216-201627-055.csv`.

## Mundos 1 e 2

| Cena ou sala | FPS | p99 ms | Máx. ms | Câmera px | Resultado |
|---|---:|---:|---:|---|
| Stage_1-1 | 59,99 | 18,74 | 25,65 | 0.0 | Fora da meta |
| Stage_1-2 | 59,99 | 19,01 | 19,76 | 0.0 | OK |
| Stage_1-3 | 59,99 | 18,66 | 19,13 | 0.0 | OK |
| Stage_1-4 | 60,00 | 18,81 | 21,80 | 0.0 | OK |
| Stage_1-5 | 59,99 | 19,40 | 19,77 | 0.0 | OK |
| Stage_1-6 | 60,00 | 19,69 | 20,61 | 0.0 | OK |
| Stage_1-7 | 60,00 | 17,86 | 26,03 | 0.0 | Fora da meta |
| Stage_2-1 | 54,41 | 38,28 | 194,31 | 121.0 | Fora da meta |
| Stage_2-2 | 59,62 | 21,00 | 22,43 | 105.0 | Fora da meta |
| Stage_2-3 | 59,75 | 21,26 | 36,67 | 127.0 | Fora da meta |
| Stage_2-4 | 60,04 | 26,36 | 34,55 | 127.0 | Fora da meta |
| Stage_2-5 | 54,52 | 37,55 | 39,91 | 113.0 | Fora da meta |
| Stage_2-6 | 59,95 | 24,96 | 38,77 | 0.0 | Fora da meta |
| Stage_2-7 | 60,43 | 18,23 | 19,08 | 0.0 | OK |

## Mundo 3 e hall

| Cena ou sala | FPS | p99 ms | Máx. ms | Câmera px | Resultado |
|---|---:|---:|---:|---|
| Stage_3-1#1 | 55,49 | 22,89 | 23,73 | 0.0 | Fora da meta |
| Stage_3-1#2 | 54,81 | 23,54 | 23,66 | 0.0 | Fora da meta |
| Stage_3-1#3 | 55,12 | 23,04 | 24,94 | 0.0 | Fora da meta |
| Stage_3-2#1 | 10,73 | 97,35 | 97,35 | 0.0 | Fora da meta |
| Stage_3-2#2 | 12,62 | 96,12 | 96,12 | 0.0 | Fora da meta |
| Stage_3-2#3 | 13,57 | 77,80 | 77,80 | 127.0 | Fora da meta |
| Stage_3-3#1 | 42,10 | 31,43 | 31,43 | 0.0 | Fora da meta |
| Stage_3-3#2 | 44,41 | 29,39 | 32,28 | 0.0 | Fora da meta |
| Stage_3-3#3 | 46,01 | 29,01 | 32,34 | 0.0 | Fora da meta |
| Stage_3-4#1 | 17,35 | 64,19 | 64,19 | 0.0 | Fora da meta |
| Stage_3-4#2 | 9,21 | 112,86 | 112,86 | 127.0 | Fora da meta |
| Stage_3-4#3 | 16,62 | 67,74 | 67,74 | 0.0 | Fora da meta |
| Stage_3-5#1 | 21,92 | 50,39 | 50,39 | 0.0 | Fora da meta |
| Stage_3-5#2 | 35,46 | 35,36 | 35,36 | 126.0 | Fora da meta |
| Stage_3-5#3 | 23,15 | 47,38 | 47,38 | 0.0 | Fora da meta |
| Stage_3-6#1 | 17,26 | 63,06 | 63,06 | 96.0 | Fora da meta |
| Stage_3-6#2 | 24,18 | 58,77 | 58,77 | 127.0 | Fora da meta |
| Stage_3-6#3 | 15,92 | 68,86 | 68,86 | 104.8 | Fora da meta |
| Stage_World3Hall | 60,03 | 18,29 | 21,10 | 0.0 | OK |

## Battle Mode

| Cena ou sala | FPS | p99 ms | Máx. ms | Câmera px | Resultado |
|---|---:|---:|---:|---|
| BattleMode_1 | 59,94 | 23,92 | 24,78 | 0.0 | Fora da meta |
| BattleMode_2 | 59,91 | 23,05 | 23,48 | 0.0 | Fora da meta |
| BattleMode_3 | 59,86 | 23,64 | 24,11 | 0.0 | Fora da meta |
| BattleMode_4 | 56,64 | 25,70 | 25,90 | 0.0 | Fora da meta |
| BattleMode_5 | 59,37 | 23,05 | 27,55 | 0.0 | Fora da meta |
| BattleMode_6 | 59,97 | 23,45 | 24,45 | 0.0 | Fora da meta |
| BattleMode_7 | 59,98 | 23,40 | 23,83 | 0.0 | Fora da meta |
| BattleMode_8 | 59,77 | 22,73 | 28,37 | 0.0 | Fora da meta |
| BattleMode_9 | 59,03 | 24,56 | 27,26 | 0.0 | Fora da meta |
| BattleMode_10 | 60,01 | 17,56 | 18,24 | 0.0 | OK |
| BattleMode_11 | 60,00 | 17,48 | 19,53 | 0.0 | OK |
| BattleMode_12 | 59,70 | 26,66 | 27,97 | 0.0 | Fora da meta |
| BattleMode_13 | 59,51 | 23,38 | 29,78 | 0.0 | Fora da meta |
| BattleMode_14 | 51,88 | 30,73 | 31,06 | 0.0 | Fora da meta |
| BattleMode_15 | 60,03 | 22,49 | 25,23 | 0.0 | Fora da meta |

## Rodadas de otimização do mundo 3

Somente desempenho no portátil até atingir a meta, conforme instrução do proprietário.
O diagnóstico é isolado. Retomar a validação normal antes de publicar.
Com **SB6 FPS selecionado** em Ports e o jogo fechado, no PC deste projeto, executar

    $env:TMP = $env:TEMP = 'D:/SB6-Local/Temp'
    python -X utf8 D:/SB6-Local/r36h_fps.py --fps-selected --charging --wake-retry rooms

Retirar --charging quando estiver na bateria. A opção apenas autoriza medir durante a carga.
Não combinar os resultados de alimentação ou modos de vídeo distintos como uma série controlada.
Não reduzir a resolução interna ou remover efeitos. Na Opt3 foi constatado que o save isolado
usava Proporcional (1), enquanto o jogo normal usava Esticado (2). A configuração das rodadas
anteriores não foi registrada por sala. O backup do diagnóstico está em world3-opt3/diag-original.dat.
Opt3 tela cheia usa o mesmo APK, com apenas o displayMode corrigido no perfil de diagnóstico.
A partir da Opt4 a seleção rooms configura o modo 2 e registra dimensões e modo no log.

Como alternativa, com a entrada **Super Bomberman 6 normal selecionada em Ports**, jogo fechado e
fora do carregador, execute no PowerShell

    $env:TMP = $env:TEMP = 'D:/SB6-Local/Temp'
    python -X utf8 D:/SB6-Local/r36h_fps.py --sb6-selected --wake-retry rooms

Troque rooms por uma lista entre aspas, como 'Stage_3-4#2,Stage_3-7'. O utilitário verifica
controle e hash do launcher, guarda o original e usa uma chamada temporária que restaura o
original antes de abrir SB6 FPS. Confere o hash após a execução. Não pressionar botões se a
seleção for desconhecida. Se uma atualização mudou o launcher, abra SB6 FPS diretamente.
Depois de uma interrupção confira os hashes de Super Bomberman 6.sh e Super Bomberman 6.sh.normal
antes de qualquer restauração. Nunca substituir jogo ou saves.
O utilitário restaura a seleção de cenas anterior e salva CSV, .done, sensores e log sob
D:/SB6-Local/Archive. Se houver timeout, conferir IP, Wi-Fi e serviços remotos.
O login foi confirmado em processos novos. Timeout antes da conexão não é recusa de senha.

O perfil em world3-perf16/timing.txt mediu custos da thread principal em ms por quadro.
Na 3-2 as chamas chegaram a 37,7 e os carrinhos a 11,5. Na 3-4 sala 2 as máscaras chegaram a
47,4. Na 3-5 os pinguins chegaram a 34,7 e na 3-6 o vapor a 33,1. Não usar essa build
instrumentada como aceitação. Os scripts temporários de medição foram removidos da cópia de QA.

- Opt1 reaproveita referências de jogadores, portais, barris, carrinhos e outras entidades.
- Opt2 agrupa neve e areia, calcula círculos da máscara de escuridão por célula, acompanha inimigos
  da 3-2 e evita parte do trabalho em câmeras inativas.
- Opt3 tenta compor a refração diretamente na saída da URP sem mudar a resolução. Reutiliza
  caminhos das esteiras até mudanças no chão e referências dos duelos no hall.
- Em world3-opt2/norefraction há uma medição separada sem o passe de refração. Ficou entre
  51,18 e 59,73 FPS. Não vale como resultado com efeitos originais.
  O sinalizador fps-no-refraction.flag foi removido do aparelho após o ensaio.

As colunas mostram médias em FPS. Um traço indica que falta uma amostra comparável.
A estabilidade também exige p99 de até 20 ms e máximo de 25 ms.

| Cena | Inicial | Opt1 | Opt2 | Opt3 proporcional | Opt3 tela cheia | Opt4 tela cheia |
|---|---:|---:|---:|---:|---:|---:|
| Stage_3-1#1 | 55,49 | 53,66 | 54,75 | 55,955 | 58,114 | 59,665 |
| Stage_3-1#2 | 54,81 | 55,71 | 56,17 | 52,153 | 57,181 | 57,801 |
| Stage_3-1#3 | 55,12 | 59,92 | 59,23 | 60,042 | 59,514 | 58,923 |
| Stage_3-2#1 | 10,73 | 43,97 | 44,17 | 44,155 | 59,861 | 59,875 |
| Stage_3-2#2 | 12,62 | 44,08 | 42,62 | 43,102 | 59,129 | 59,135 |
| Stage_3-2#3 | 13,57 | 44,05 | 43,62 | 43,454 | 55,582 | 53,903 |
| Stage_3-3#1 | 42,10 | 46,20 | 46,28 | 43,701 | 55,683 | 53,925 |
| Stage_3-3#2 | 44,41 | 46,06 | 49,12 | 49,250 | 56,222 | 59,054 |
| Stage_3-3#3 | 46,01 | 45,44 | 43,86 | 46,229 | 57,515 | 56,785 |
| Stage_3-4#1 | 17,35 | 60,04 | 59,75 | 59,923 | 60,017 | 59,914 |
| Stage_3-4#2 | 9,21 | 30,75 | 41,12 | 38,995 | 39,671 | 42,187 |
| Stage_3-4#3 | 16,62 | 58,57 | 59,51 | 59,800 | 59,988 | 59,615 |
| Stage_3-5#1 | 21,92 | 58,98 | 60,04 | 59,982 | 59,155 | 59,647 |
| Stage_3-5#2 | 35,46 | 52,92 | 55,75 | 57,663 | 56,832 | 57,317 |
| Stage_3-5#3 | 23,15 | 57,01 | 60,09 | 59,485 | 58,260 | 59,032 |
| Stage_3-6#1 | 17,26 | 59,60 | 59,36 | 59,607 | 60,005 | 57,551 |
| Stage_3-6#2 | 24,18 | 56,74 | 58,34 | 57,359 | 58,012 | 56,967 |
| Stage_3-6#3 | 15,92 | 59,08 | 58,15 | 58,981 | 59,986 | 59,670 |
| Stage_3-7 | — | 59,55 | 58,85 | 58,798 | 59,511 | 59,584 |
| Stage_3-8 | — | 59,71 | 59,97 | 58,953 | 59,985 | 60,021 |

world3-opt1 registrou 1 de 20 amostras aprovadas e pico de 81.2 °C nos sensores do SoC/GPU.

world3-opt2 registrou 3 de 20 amostras aprovadas e pico de 81.5 °C nos sensores do SoC/GPU.

world3-opt3/fps-20261217-015213-550.csv registrou 3/20 dentro do critério e pico de 78.1 °C durante a carga.

world3-opt3-full/fps-20261217-015723-032.csv registrou 5/20 dentro do critério e pico de 79.6 °C durante a carga.

world3-opt4/fps-20261217-021543-183.csv registrou 2/20 dentro do critério e pico de 81.9 °C durante a carga.

Opt4 aplica um shader específico à máscara sem explosões e evita atualizar cópias de sprites
fora do campo de visão na 3-4. As 20 linhas do log confirmam 1024×768 e displayMode=2.
Na 3-2 sala 3 o quadro de 203,3 ms coincide com um hitch no host. A causa segue em investigação.

Repetição isolada world3-opt4-focus4/fps-20261217-021932-349.csv com câmera em movimento
e quatro jogadores. A 3-2#3 marcou 54,12 FPS, p99 26,64 ms e máximo 197,76 ms.
O pico reapareceu sem carregar a 3-1 e antes da próxima linha periódica de FPS do host.
A 3-4#2 marcou 43,53 FPS, p99 e máximo 32,76 ms. Para distinguir os dois problemas,
medir tempo por fase do PlayerLoop e guardar o quadro mais lento separado da média.
A Opt4 permanece somente em SB6 FPS. Validação online e visual ainda pendente.

## 17/12/2026 — Mundo 3 com efeitos em tela cheia

A referência é **world3-opt10**, instalada em SB6 FPS. O jogo normal e o save dele continuam separados.
O aparelho estava carregando. Quatro humanos com entradas sintéticas, 1024×768, modo 2,
sem alteração do SO ou da escala de renderização. A amostra de 2,25 s serve para triagem.
Aprovação exige média ≥ 59,5 FPS, p99 ≤ 20 ms e máximo ≤ 25 ms.

**Atenção à comparação.** Na Opt7 o registro por sala comprovou que a URP 2D não executava
a refração em tela cheia. As médias antigas da 3-2 e da 3-3 nesse modo não comprovam desempenho
com todos os efeitos. A Opt8 passou a solicitar ScriptableRenderPassInput.Color, pois a decisão
de criar cameraColor no Renderer2D consulta pass.input. A ausência de fps-no-refraction.flag
sozinha não comprova que o shader rodou. A Opt9 registrava a simulação de areia/neve mas
as partículas não eram visíveis nas imagens. A Opt10 corrigiu a posição e os limites da malha,
o teste de profundidade e o interpolador de cor. Conferir ParticleMesh e as imagens.

- 3-1 usa Rain. 3-2 usa Heat. 3-3 usa Ripple.
- 3-4 usa Sand e ParticleMesh em 1 e 3, Darkness e ShadowSpans em 2. Explosões mantêm o
  caminho da máscara de cobertura com holofotes. A origem fracionária da sala exige recortar as bordas.
- 3-5 usa Snow e ParticleMesh. As demais cenas não têm os seis efeitos observados por esse contador.
- Em world3-opt5-device/cost.csv a finalização da renderização chegou a 163,3 ms no pior
  quadro da 3-2#3 e média de 14,1 ms na 3-4#2. A instrumentação temporária foi removida.
  A pausa de cerca de 200 ms deixou de aparecer após antecipar a preparação das etiquetas P1–P6.
- A Opt6 com rotação de texturas não resolveu o custo da 3-4#2. A Opt9 com tentativa de
  desligar o SRP Batcher continuou registrando srp=True. Não concluir nada desse A/B.
- Não instalar a Opt11. A passagem procedural por linhas deixou metade da imagem preta no GLES.
  Foi revertida no projeto, na cópia de QA e no aparelho. O SHA-256 da Opt10 é
  87906C502A6059DDF56B5E7DE4C707E6E073825BE3BDFBB7AAE6A76848ACD631.
- Para registrar imagens apenas no diagnóstico, criar fps-world3-images.flag no diretório
  sb6fps/game/data/external. É gerado um PNG por sala após a coleta. Retirar a flag depois.
  A rodada de referência abaixo não usou capturas. Guardar as imagens isoladas em
  D:/SB6-Local/Archive/world3-opt10-verified. Não publicar antes das validações pendentes.

Relatório fps-20261217-043947-015.csv. Pico dos sensores do chip de 83.1 °C. Aprovadas 3/20.

| Sala | FPS | p99 ms | Máx. ms | Resultado |
|---|---:|---:|---:|---|
| Stage_3-1#1 | 58,77 | 22,97 | 24,21 | SLOW |
| Stage_3-1#2 | 54,10 | 22,43 | 22,92 | SLOW |
| Stage_3-1#3 | 60,08 | 18,83 | 18,90 | OK |
| Stage_3-2#1 | 48,65 | 24,77 | 26,59 | SLOW |
| Stage_3-2#2 | 46,12 | 32,64 | 36,44 | SLOW |
| Stage_3-2#3 | 48,38 | 31,43 | 40,16 | SLOW |
| Stage_3-3#1 | 41,10 | 39,53 | 39,53 | SLOW |
| Stage_3-3#2 | 45,31 | 34,23 | 35,06 | SLOW |
| Stage_3-3#3 | 41,84 | 95,78 | 95,78 | SLOW |
| Stage_3-4#1 | 59,94 | 19,93 | 23,93 | OK |
| Stage_3-4#2 | 42,49 | 35,34 | 35,34 | SLOW |
| Stage_3-4#3 | 59,70 | 25,05 | 27,20 | SLOW |
| Stage_3-5#1 | 59,52 | 22,57 | 26,45 | SLOW |
| Stage_3-5#2 | 54,12 | 24,89 | 30,31 | SLOW |
| Stage_3-5#3 | 57,42 | 25,18 | 25,47 | SLOW |
| Stage_3-6#1 | 59,62 | 22,61 | 26,09 | SLOW |
| Stage_3-6#2 | 54,16 | 26,19 | 33,61 | SLOW |
| Stage_3-6#3 | 57,59 | 27,05 | 27,14 | SLOW |
| Stage_3-7 | 58,71 | 40,10 | 46,33 | SLOW |
| Stage_3-8 | 60,03 | 18,02 | 18,03 | OK |

## 17/12/2026 — Continuação após a Opt10

Manter a Opt10 como referência recuperável. Os pacotes descartados das Opt5-device,
6–9, 11 e 12–15 foram removidos depois de registrar os hashes em
`world3-opt10-verified/archived-build-hashes.csv` e `world3-opt16/retired-12-15.csv`
na raiz de arquivo D:/SB6-Local/Archive. Os relatórios foram mantidos.

- Opt12 não conseguiu agrupar as texturas com SpriteAtlasAsset. A Opt13 usa
  SpriteAtlas temporário durante o build PortMaster. O contador na 3-2 passou
  de 16 texturas para 3. A Opt14 ampliou a cobertura e simplificou a máscara.
- A tentativa de alterar a renderização individual e dos tilemaps na Opt15
  foi descartada. Opt16 incluiu oclusão de sprites cobertos pela escuridão,
  apenas offline no PortMaster. Resultado de 4/20, 46,04 na 3-4#2 e 55,51 na 3-2#3.
- Opt17 foi instrumentada apenas no QA. Não distribuir. Ver world3-opt17/cost.csv.
  Na 3-3#3, Goga.FixedUpdate chegou a 70,5 ms em um quadro de 93,6 ms.
  Na 3-7, SearchBomb.Update atingiu 22,1 ms. O custo de renderização
  na 3-4#2 foi 11,06 ms em média, antes de contabilizar os scripts.
- Opt18 saiu sem essa instrumentação. Reutiliza as coleções de A*, evita testar
  de novo células já consultadas na mesma busca e compartilha os resultados de
  passagem entre rotas de uma única varredura da bomba. O pior quadro da 3-3#3
  foi de 26,34 ms nesta amostra. Os dois builds têm sobrecargas diferentes.
  Nenhuma mudança deliberada nas regras de escolha de rota.
- Mesmas condições de triagem no R36H carregando, quatro humanos, Estender,
  1024×768, sem reduzir escala, sem flags para suprimir efeitos. O log registrou
  Rain, Heat, Ripple, Sand nas salas 1 e 3 da 3-4, Darkness na sala 2 e Snow na 3-5.
  A coleta não substitui teste prolongado nem validação online. Não publicar.

Opt18, relatório fps-20261217-102213-218.csv. Pico dos sensores do chip de 77.3 °C. Aprovadas 1/20.

| Sala | FPS | p99 ms | Máx. ms | Resultado |
|---|---:|---:|---:|---|
| Stage_3-1#1 | 59,87 | 21,26 | 26,11 | SLOW |
| Stage_3-1#2 | 59,98 | 21,55 | 21,72 | SLOW |
| Stage_3-1#3 | 59,43 | 22,47 | 32,40 | SLOW |
| Stage_3-2#1 | 57,95 | 22,10 | 22,63 | SLOW |
| Stage_3-2#2 | 57,05 | 22,52 | 29,50 | SLOW |
| Stage_3-2#3 | 57,63 | 24,43 | 38,99 | SLOW |
| Stage_3-3#1 | 53,02 | 25,42 | 25,61 | SLOW |
| Stage_3-3#2 | 50,74 | 33,07 | 45,67 | SLOW |
| Stage_3-3#3 | 51,02 | 25,25 | 26,34 | SLOW |
| Stage_3-4#1 | 60,07 | 21,97 | 22,49 | SLOW |
| Stage_3-4#2 | 46,58 | 32,85 | 41,40 | SLOW |
| Stage_3-4#3 | 59,97 | 23,66 | 27,80 | SLOW |
| Stage_3-5#1 | 60,05 | 20,86 | 21,36 | SLOW |
| Stage_3-5#2 | 59,92 | 24,39 | 27,36 | SLOW |
| Stage_3-5#3 | 59,17 | 27,98 | 28,20 | SLOW |
| Stage_3-6#1 | 59,65 | 22,93 | 23,38 | SLOW |
| Stage_3-6#2 | 59,70 | 28,35 | 39,34 | SLOW |
| Stage_3-6#3 | 59,88 | 26,92 | 29,67 | SLOW |
| Stage_3-7 | 59,76 | 26,73 | 33,02 | SLOW |
| Stage_3-8 | 60,02 | 18,98 | 19,84 | OK |

### Opt19 — Atualização das máscaras e animações

A máscara de escuridão evita reescrever propriedades idênticas, a mosca reutiliza
a lista de animações e a ordenação dos núcleos evita reatribuições. A 3-4#2
passou de 46,58 para 51,21 FPS, mas a 3-2#3 teve um pico de 51,10 ms.
Capturas separadas em world3-opt19-images mostram os seis efeitos em 1024×768.
Amostras curtas variam entre rodadas. A captura da 3-4#2 registrou 49,08 FPS.
A Opt17 de diagnóstico foi descartada após registrar hashes em world3-opt17/retired-17.csv.

Opt19, relatório fps-20261217-104139-016.csv. Pico dos sensores do chip de 78.1 °C. Aprovadas 6/20.

| Sala | FPS | p99 ms | Máx. ms | Resultado |
|---|---:|---:|---:|---|
| Stage_3-1#1 | 59,93 | 24,20 | 25,20 | SLOW |
| Stage_3-1#2 | 60,14 | 19,34 | 24,44 | OK |
| Stage_3-1#3 | 60,05 | 18,80 | 19,34 | OK |
| Stage_3-2#1 | 57,95 | 23,70 | 24,55 | SLOW |
| Stage_3-2#2 | 56,77 | 22,60 | 24,28 | SLOW |
| Stage_3-2#3 | 53,04 | 41,19 | 51,10 | SLOW |
| Stage_3-3#1 | 48,60 | 24,84 | 25,18 | SLOW |
| Stage_3-3#2 | 49,53 | 27,65 | 27,78 | SLOW |
| Stage_3-3#3 | 50,15 | 24,86 | 24,87 | SLOW |
| Stage_3-4#1 | 60,05 | 20,82 | 21,38 | SLOW |
| Stage_3-4#2 | 51,21 | 24,96 | 25,21 | SLOW |
| Stage_3-4#3 | 60,13 | 22,10 | 22,60 | SLOW |
| Stage_3-5#1 | 60,02 | 19,95 | 20,50 | OK |
| Stage_3-5#2 | 58,60 | 24,15 | 26,34 | SLOW |
| Stage_3-5#3 | 60,08 | 19,34 | 19,77 | OK |
| Stage_3-6#1 | 59,99 | 19,93 | 20,01 | OK |
| Stage_3-6#2 | 59,70 | 23,43 | 34,07 | SLOW |
| Stage_3-6#3 | 59,94 | 24,00 | 25,68 | SLOW |
| Stage_3-7 | 59,99 | 26,23 | 31,59 | SLOW |
| Stage_3-8 | 60,02 | 18,34 | 19,33 | OK |

### Opt20 — Experimento descartado

Setas de tela e atalhos de shader da água e do calor não melhoraram o conjunto.
Foram revertidos antes da Opt21. A execução complementar world3-opt20-clock
selecionou três salas únicas. Em world3-opt20/clock.log, as cinco amostras
imediatamente anteriores a cada atualização do CSV mostram GPU a 520 MHz,
38–51% na 3-2#3, 13–41% na 3-3#3 e 1–22% na 3-4#2. A amostragem de ~0,52 s
pode incluir transições. Não permite concluir o custo exato de um quadro.
Os pacotes substituídos 16, 18 e 20 foram descartados com hashes em
world3-opt19/retired-16-18-20.csv. Manter Opt10 e Opt19.

Opt20, relatório fps-20261217-110241-232.csv. Pico dos sensores do chip de 80.0 °C. Aprovadas 3/20.

| Sala | FPS | p99 ms | Máx. ms | Resultado |
|---|---:|---:|---:|---|
| Stage_3-1#1 | 59,82 | 23,84 | 24,58 | SLOW |
| Stage_3-1#2 | 60,07 | 19,21 | 19,57 | OK |
| Stage_3-1#3 | 59,80 | 18,79 | 20,85 | OK |
| Stage_3-2#1 | 53,81 | 21,10 | 27,52 | SLOW |
| Stage_3-2#2 | 55,34 | 23,95 | 25,19 | SLOW |
| Stage_3-2#3 | 55,52 | 27,25 | 38,36 | SLOW |
| Stage_3-3#1 | 51,74 | 24,40 | 25,54 | SLOW |
| Stage_3-3#2 | 49,62 | 24,18 | 25,43 | SLOW |
| Stage_3-3#3 | 50,19 | 27,80 | 41,30 | SLOW |
| Stage_3-4#1 | 59,87 | 22,35 | 24,30 | SLOW |
| Stage_3-4#2 | 48,43 | 29,98 | 30,94 | SLOW |
| Stage_3-4#3 | 59,90 | 24,98 | 27,56 | SLOW |
| Stage_3-5#1 | 60,07 | 22,75 | 22,96 | SLOW |
| Stage_3-5#2 | 59,64 | 21,59 | 22,04 | SLOW |
| Stage_3-5#3 | 59,62 | 24,84 | 25,02 | SLOW |
| Stage_3-6#1 | 60,05 | 20,36 | 20,38 | SLOW |
| Stage_3-6#2 | 59,66 | 23,30 | 39,91 | SLOW |
| Stage_3-6#3 | 60,31 | 23,89 | 24,59 | SLOW |
| Stage_3-7 | 60,04 | 26,19 | 32,09 | SLOW |
| Stage_3-8 | 60,00 | 19,71 | 20,55 | OK |

### Opt21 — Compilação Master descartada

Mesma base da Opt19, com configuração Master para IL2CPP Android só no build
PortMaster. Levou mais de meia hora e não melhorou o total de salas aprovadas.
O ganho na 3-3 não se repetiu na sala escura. Configuração removida do código.
Não comparar temperaturas como prova de eficiência, pois o teste começou mais frio.

Opt21, relatório fps-20261217-114551-998.csv. Pico dos sensores do chip de 75.8 °C. Aprovadas 6/20.

| Sala | FPS | p99 ms | Máx. ms | Resultado |
|---|---:|---:|---:|---|
| Stage_3-1#1 | 59,93 | 20,55 | 22,41 | SLOW |
| Stage_3-1#2 | 59,89 | 19,86 | 20,60 | OK |
| Stage_3-1#3 | 59,00 | 26,32 | 26,55 | SLOW |
| Stage_3-2#1 | 58,44 | 23,68 | 23,70 | SLOW |
| Stage_3-2#2 | 57,97 | 21,14 | 22,54 | SLOW |
| Stage_3-2#3 | 54,84 | 24,02 | 43,00 | SLOW |
| Stage_3-3#1 | 53,87 | 28,46 | 30,91 | SLOW |
| Stage_3-3#2 | 51,20 | 27,15 | 27,63 | SLOW |
| Stage_3-3#3 | 50,13 | 22,30 | 24,90 | SLOW |
| Stage_3-4#1 | 60,11 | 20,00 | 20,06 | OK |
| Stage_3-4#2 | 47,87 | 31,32 | 32,76 | SLOW |
| Stage_3-4#3 | 59,93 | 21,17 | 22,26 | SLOW |
| Stage_3-5#1 | 60,09 | 19,17 | 19,32 | OK |
| Stage_3-5#2 | 59,12 | 22,51 | 24,18 | SLOW |
| Stage_3-5#3 | 60,04 | 19,53 | 19,61 | OK |
| Stage_3-6#1 | 60,06 | 19,14 | 19,43 | OK |
| Stage_3-6#2 | 59,63 | 26,54 | 35,34 | SLOW |
| Stage_3-6#3 | 59,99 | 23,99 | 25,05 | SLOW |
| Stage_3-7 | 60,03 | 26,75 | 33,57 | SLOW |
| Stage_3-8 | 60,01 | 19,30 | 21,30 | OK |

### Opt22 — Diagnóstico sem Swappy descartado

A repetição da Opt19, world3-opt19-repeat, registrou 54,48 na 3-2#3,
48,63 na 3-3#3 e 47,10 na 3-4#2. Amostragem auxiliar world3-opt19/cpu2.log
com contadores de /proc por thread e janelas de cerca de dois segundos antes
de cada linha do CSV (world3-opt19-threads) indicou uso da thread principal
de 66%, 58% e 69% de um núcleo, respectivamente. UnityGfxDeviceW usou
52%, 50% e 67%. As coletas com SSH adicional não são usadas para aprovação.

A Opt22 desativou optimizedFramePacing no build PortMaster. A Unity omitiu
libswappywrapper.so e libc++_shared.so. O empacotador de produção rejeitou
corretamente a lista diferente. Foi usada uma cópia isolada no QA com lista
explícita dos quatro plugins restantes apenas para este teste. Sem Swappy no
log, 0/20 aprovadas. Mudança revertida. Não distribuir a Opt22.
Manifesto das builds retiradas em world3-opt19/retired-1-4-perf16-21.csv.

Opt22, relatório fps-20261217-122517-016.csv. Pico dos sensores do chip de 76.5 °C. Aprovadas 0/20.

| Sala | FPS | p99 ms | Máx. ms | Resultado |
|---|---:|---:|---:|---|
| Stage_3-1#1 | 59,31 | 26,36 | 32,47 | SLOW |
| Stage_3-1#2 | 59,50 | 24,47 | 24,96 | SLOW |
| Stage_3-1#3 | 60,01 | 20,89 | 21,16 | SLOW |
| Stage_3-2#1 | 56,70 | 24,17 | 24,46 | SLOW |
| Stage_3-2#2 | 58,23 | 24,73 | 25,61 | SLOW |
| Stage_3-2#3 | 55,54 | 29,11 | 32,73 | SLOW |
| Stage_3-3#1 | 53,01 | 25,31 | 26,23 | SLOW |
| Stage_3-3#2 | 48,87 | 31,63 | 34,40 | SLOW |
| Stage_3-3#3 | 48,02 | 26,40 | 32,78 | SLOW |
| Stage_3-4#1 | 60,06 | 25,19 | 27,06 | SLOW |
| Stage_3-4#2 | 47,98 | 28,18 | 29,25 | SLOW |
| Stage_3-4#3 | 60,14 | 24,23 | 25,23 | SLOW |
| Stage_3-5#1 | 60,15 | 23,20 | 24,65 | SLOW |
| Stage_3-5#2 | 57,88 | 25,31 | 25,61 | SLOW |
| Stage_3-5#3 | 60,02 | 20,66 | 20,96 | SLOW |
| Stage_3-6#1 | 60,13 | 25,49 | 26,09 | SLOW |
| Stage_3-6#2 | 59,72 | 26,37 | 37,75 | SLOW |
| Stage_3-6#3 | 59,87 | 26,89 | 27,64 | SLOW |
| Stage_3-7 | 60,00 | 26,89 | 31,32 | SLOW |
| Stage_3-8 | 60,03 | 20,58 | 20,90 | SLOW |

### Opt23 — Atlas único para o mundo 3

O atlas temporário reúne 316 entradas, sem compressão, rotação ou mipmaps,
com filtragem pontual e limite de 4096. As texturas de tiles observadas
na 3-2, 3-3 e 3-4 caíram de três para duas. Pico de RSS dos logs
de 563 MB contra 555 MB na Opt19. A melhora das médias da 3-3 não
bastou para aprovar a estabilidade. A 3-4#2 continua crítica.
A Opt22 foi retirada após registrar world3-opt22/retired-22.csv.

Opt23, relatório fps-20261217-124130-501.csv. Pico dos sensores do chip de 76.2 °C. Aprovadas 0/20.

| Sala | FPS | p99 ms | Máx. ms | Resultado |
|---|---:|---:|---:|---|
| Stage_3-1#1 | 60,07 | 20,22 | 23,60 | SLOW |
| Stage_3-1#2 | 59,86 | 22,79 | 23,91 | SLOW |
| Stage_3-1#3 | 59,97 | 23,07 | 23,33 | SLOW |
| Stage_3-2#1 | 59,71 | 21,71 | 21,73 | SLOW |
| Stage_3-2#2 | 59,89 | 21,75 | 21,98 | SLOW |
| Stage_3-2#3 | 55,51 | 28,29 | 42,42 | SLOW |
| Stage_3-3#1 | 56,55 | 23,05 | 23,14 | SLOW |
| Stage_3-3#2 | 53,33 | 23,12 | 23,89 | SLOW |
| Stage_3-3#3 | 52,48 | 23,45 | 23,80 | SLOW |
| Stage_3-4#1 | 60,19 | 24,15 | 24,37 | SLOW |
| Stage_3-4#2 | 46,48 | 31,95 | 34,66 | SLOW |
| Stage_3-4#3 | 59,98 | 21,99 | 22,08 | SLOW |
| Stage_3-5#1 | 60,01 | 20,22 | 25,30 | SLOW |
| Stage_3-5#2 | 60,18 | 22,47 | 23,79 | SLOW |
| Stage_3-5#3 | 59,96 | 21,96 | 22,26 | SLOW |
| Stage_3-6#1 | 60,09 | 22,40 | 22,59 | SLOW |
| Stage_3-6#2 | 59,77 | 24,58 | 33,13 | SLOW |
| Stage_3-6#3 | 59,09 | 28,41 | 33,54 | SLOW |
| Stage_3-7 | 59,84 | 31,12 | 33,59 | SLOW |
| Stage_3-8 | 59,85 | 20,73 | 21,39 | SLOW |

### Opt24 — Máscara com retângulos contíguos

Linhas escuras com os mesmos limites de X são unidas verticalmente. Os sprites
inativos deixam de consultar bounds e a oclusão reutiliza os limites da fonte.
As seis imagens ficaram em world3-opt24-images. A 3-4#2 apresentou 50,74 FPS
na coleta principal e 47,59 na captura separada. Novos ensaios devem considerar
a variação entre execuções e confirmar o recorte das áreas iluminadas.

Opt24, relatório fps-20261217-125914-699.csv. Pico dos sensores do chip de 79.2 °C. Aprovadas 5/20.

| Sala | FPS | p99 ms | Máx. ms | Resultado |
|---|---:|---:|---:|---|
| Stage_3-1#1 | 59,52 | 22,40 | 22,96 | SLOW |
| Stage_3-1#2 | 59,79 | 19,41 | 19,67 | OK |
| Stage_3-1#3 | 60,04 | 19,86 | 21,82 | OK |
| Stage_3-2#1 | 57,58 | 22,60 | 30,71 | SLOW |
| Stage_3-2#2 | 58,76 | 23,45 | 29,42 | SLOW |
| Stage_3-2#3 | 55,61 | 25,85 | 40,07 | SLOW |
| Stage_3-3#1 | 56,78 | 22,31 | 22,91 | SLOW |
| Stage_3-3#2 | 54,45 | 24,92 | 25,00 | SLOW |
| Stage_3-3#3 | 52,19 | 24,32 | 29,17 | SLOW |
| Stage_3-4#1 | 60,12 | 19,54 | 20,45 | OK |
| Stage_3-4#2 | 50,74 | 25,03 | 27,83 | SLOW |
| Stage_3-4#3 | 60,07 | 21,01 | 23,53 | SLOW |
| Stage_3-5#1 | 60,06 | 18,40 | 18,51 | OK |
| Stage_3-5#2 | 60,05 | 21,57 | 23,45 | SLOW |
| Stage_3-5#3 | 60,07 | 20,02 | 22,32 | SLOW |
| Stage_3-6#1 | 60,01 | 19,87 | 19,98 | OK |
| Stage_3-6#2 | 59,45 | 22,59 | 34,27 | SLOW |
| Stage_3-6#3 | 60,10 | 24,73 | 27,03 | SLOW |
| Stage_3-7 | 59,61 | 25,60 | 34,74 | SLOW |
| Stage_3-8 | 60,34 | 19,75 | 25,52 | SLOW |

### Opt25 — Materiais compartilhados descartados

O compartilhamento de materiais dos olhos sem recorte específico deu 49,97 na
3-4#2, contra 50,74 na Opt24. Não mostrou ganho e foi revertido. Todos os
arquivos da base coincidem com world3-opt24/source.csv. Os fontes do ensaio
estão em world3-opt25. Pacotes descartados em world3-opt24/retired-23-25.csv.

O Gradle do Windows esgotou C: ao criar transforms apesar de TMP e TEMP em D:.
O build foi concluído com assembleRelease offline no projeto Gradle da cópia QA,
com cache isolado. Ver world3-opt25/gradle-d.log. Arquivos de dados dos transforms
de QA identificados pelos GUID das builds 19, 23, 24 e 25 foram compactados em
NTFS. Para liberar o espaço inicial, um arquivo da tentativa interrompida foi
movido temporariamente e restaurado no mesmo caminho com SHA-256 conferido.
Preservar os caches compartilhados. Usar GRADLE_USER_HOME em
D:/SB6-Local/Temp/gradle-fps4p1216 além de TMP e TEMP em D: para as próximas builds.

Opt25, relatório fps-20261217-140648-848.csv. Pico dos sensores do chip de 76.2 °C. Aprovadas 7/20.

| Sala | FPS | p99 ms | Máx. ms | Resultado |
|---|---:|---:|---:|---|
| Stage_3-1#1 | 59,64 | 25,80 | 29,45 | SLOW |
| Stage_3-1#2 | 59,90 | 19,42 | 19,71 | OK |
| Stage_3-1#3 | 60,09 | 18,81 | 19,11 | OK |
| Stage_3-2#1 | 58,89 | 21,98 | 23,71 | SLOW |
| Stage_3-2#2 | 58,83 | 21,68 | 22,20 | SLOW |
| Stage_3-2#3 | 55,01 | 26,34 | 37,44 | SLOW |
| Stage_3-3#1 | 55,03 | 23,55 | 26,89 | SLOW |
| Stage_3-3#2 | 51,75 | 22,80 | 24,91 | SLOW |
| Stage_3-3#3 | 48,62 | 35,26 | 46,97 | SLOW |
| Stage_3-4#1 | 60,15 | 19,49 | 19,66 | OK |
| Stage_3-4#2 | 49,97 | 25,74 | 27,56 | SLOW |
| Stage_3-4#3 | 59,74 | 23,33 | 33,94 | SLOW |
| Stage_3-5#1 | 60,05 | 19,77 | 20,19 | OK |
| Stage_3-5#2 | 60,22 | 19,05 | 23,73 | OK |
| Stage_3-5#3 | 59,76 | 20,66 | 23,00 | SLOW |
| Stage_3-6#1 | 60,21 | 19,86 | 21,55 | OK |
| Stage_3-6#2 | 59,55 | 24,00 | 33,20 | SLOW |
| Stage_3-6#3 | 59,90 | 23,60 | 33,37 | SLOW |
| Stage_3-7 | 59,83 | 27,25 | 32,49 | SLOW |
| Stage_3-8 | 60,03 | 18,41 | 18,42 | OK |

### Opt26 — Agrupamento de blocos apenas em QA

Base da Opt24 com uma alteração apenas na cópia QA de PortMasterSceneFps.cs
(arquivo preservado em world3-opt26, hash em qa-override.csv). Sem a opção
fps-chunks.flag a 3-2#3 marcou 57,85, a 3-3#3 marcou 50,89 e a 3-4#2 marcou
48,59. Com a opção foram 57,46, 54,79 e 49,94, respectivamente. As capturas
em world3-opt26-images não garantem a sobreposição correta em todos os casos
de sprites na mesma ordem com ordenação por Y. Opção removida do aparelho.
Resultados completos do agrupamento em world3-opt26-all abaixo.

Opt26, relatório fps-20261217-143218-670.csv. Pico dos sensores do chip de 80.4 °C. Aprovadas 7/20.

| Sala | FPS | p99 ms | Máx. ms | Resultado |
|---|---:|---:|---:|---|
| Stage_3-1#1 | 60,40 | 21,55 | 21,65 | SLOW |
| Stage_3-1#2 | 60,06 | 19,92 | 21,38 | OK |
| Stage_3-1#3 | 60,05 | 18,79 | 19,18 | OK |
| Stage_3-2#1 | 59,55 | 25,56 | 26,15 | SLOW |
| Stage_3-2#2 | 60,03 | 19,15 | 19,50 | OK |
| Stage_3-2#3 | 57,89 | 21,98 | 35,87 | SLOW |
| Stage_3-3#1 | 56,27 | 22,21 | 22,57 | SLOW |
| Stage_3-3#2 | 54,99 | 24,29 | 26,27 | SLOW |
| Stage_3-3#3 | 52,11 | 23,67 | 26,92 | SLOW |
| Stage_3-4#1 | 60,13 | 19,72 | 20,19 | OK |
| Stage_3-4#2 | 49,76 | 30,52 | 31,25 | SLOW |
| Stage_3-4#3 | 60,42 | 22,85 | 23,62 | SLOW |
| Stage_3-5#1 | 60,03 | 19,46 | 20,46 | OK |
| Stage_3-5#2 | 59,90 | 25,30 | 26,60 | SLOW |
| Stage_3-5#3 | 60,08 | 18,61 | 20,37 | OK |
| Stage_3-6#1 | 60,09 | 21,49 | 25,43 | SLOW |
| Stage_3-6#2 | 60,01 | 24,66 | 36,37 | SLOW |
| Stage_3-6#3 | 60,04 | 24,91 | 30,75 | SLOW |
| Stage_3-7 | 60,04 | 30,13 | 32,60 | SLOW |
| Stage_3-8 | 60,03 | 18,77 | 18,81 | OK |

### Opt27 — HUD e animações de voo descartados

O ensaio evitou recalcular âncoras do HUD e limpar o deslocamento de animações
que já estavam sem deslocamento. Só a 3-8 passou nas duas rodadas. Não manter
essas mudanças sem evidência de ganho. Na repetição world3-opt27-repeat
(fps-20261217-150052-152.csv), 54,74 na 3-2#3, 51,21 na 3-3#3 e 46,58 na
3-4#2. Pico dos sensores do chip 80,38 °C com alimentação externa. O sensor
da bateria continua indicando 18,8 °C e não permite avaliar o aquecimento dela.
O relatório abaixo cobre a primeira rodada.

Opt27, relatório fps-20261217-145456-682.csv. Pico dos sensores do chip de 78.5 °C. Aprovadas 1/20.

| Sala | FPS | p99 ms | Máx. ms | Resultado |
|---|---:|---:|---:|---|
| Stage_3-1#1 | 59,40 | 25,91 | 29,58 | SLOW |
| Stage_3-1#2 | 58,67 | 23,70 | 25,26 | SLOW |
| Stage_3-1#3 | 60,17 | 23,45 | 24,41 | SLOW |
| Stage_3-2#1 | 59,94 | 20,43 | 21,56 | SLOW |
| Stage_3-2#2 | 59,98 | 21,76 | 22,80 | SLOW |
| Stage_3-2#3 | 57,29 | 24,20 | 39,39 | SLOW |
| Stage_3-3#1 | 56,14 | 23,77 | 24,86 | SLOW |
| Stage_3-3#2 | 54,53 | 21,58 | 21,75 | SLOW |
| Stage_3-3#3 | 52,65 | 24,24 | 25,70 | SLOW |
| Stage_3-4#1 | 60,13 | 21,22 | 21,49 | SLOW |
| Stage_3-4#2 | 49,51 | 28,80 | 31,11 | SLOW |
| Stage_3-4#3 | 59,95 | 24,77 | 26,81 | SLOW |
| Stage_3-5#1 | 60,05 | 22,57 | 27,07 | SLOW |
| Stage_3-5#2 | 60,08 | 21,91 | 22,75 | SLOW |
| Stage_3-5#3 | 60,26 | 20,41 | 20,42 | SLOW |
| Stage_3-6#1 | 60,13 | 22,89 | 23,16 | SLOW |
| Stage_3-6#2 | 59,59 | 24,37 | 36,52 | SLOW |
| Stage_3-6#3 | 60,00 | 31,39 | 31,97 | SLOW |
| Stage_3-7 | 59,77 | 28,45 | 32,82 | SLOW |
| Stage_3-8 | 60,02 | 18,57 | 19,25 | OK |

### Opt24 — Reinstalação após a Opt27

A cópia ativa do SB6 FPS voltou a usar a Opt24 (SHA-256 do ZIP
FD1D11B00A6B2538C1FE46DC46AF7A81A5E074D38FABC6DC393C716AE4618708).
Os fontes conferem com world3-opt24/source.csv. Preservadas as Opt10, 19 e 24.
As versões 26 e 27 foram retiradas com registro em world3-opt24/retired-26-27.csv.
A instalação normal e os saves não fazem parte do pacote de diagnóstico.

A mesma Opt24 deu resultados diferentes entre a primeira medição e a repetição.
A rodada abaixo, em world3-opt24-restored, começou em 65 °C na abertura, carregando.
Não inferir throttling ou segurança da bateria a partir desses dados. A prioridade
continua sendo a 3-4#2 após a câmera avançar e a 3-2#3 em ~0,65 s de amostra.
A 3-3 permanece lenta mesmo sem movimento da câmera. As otimizações 25–27
não resolveram o tempo da renderização. Evitar repetir essas tentativas sem
novas medições. Não houve validação online ou aprovação para publicação.

Opt24, relatório fps-20261217-150911-999.csv. Pico dos sensores do chip de 82.7 °C. Aprovadas 0/20.

| Sala | FPS | p99 ms | Máx. ms | Resultado |
|---|---:|---:|---:|---|
| Stage_3-1#1 | 60,07 | 21,62 | 22,48 | SLOW |
| Stage_3-1#2 | 60,04 | 20,25 | 20,29 | SLOW |
| Stage_3-1#3 | 59,71 | 21,48 | 22,56 | SLOW |
| Stage_3-2#1 | 59,21 | 22,18 | 33,09 | SLOW |
| Stage_3-2#2 | 60,11 | 21,29 | 21,95 | SLOW |
| Stage_3-2#3 | 54,70 | 31,79 | 40,40 | SLOW |
| Stage_3-3#1 | 52,75 | 25,34 | 26,11 | SLOW |
| Stage_3-3#2 | 53,68 | 24,81 | 24,95 | SLOW |
| Stage_3-3#3 | 50,26 | 27,79 | 28,18 | SLOW |
| Stage_3-4#1 | 60,42 | 22,27 | 24,84 | SLOW |
| Stage_3-4#2 | 48,97 | 30,23 | 37,86 | SLOW |
| Stage_3-4#3 | 60,07 | 21,87 | 21,88 | SLOW |
| Stage_3-5#1 | 59,64 | 21,58 | 24,62 | SLOW |
| Stage_3-5#2 | 58,59 | 25,32 | 25,83 | SLOW |
| Stage_3-5#3 | 60,04 | 20,54 | 21,19 | SLOW |
| Stage_3-6#1 | 60,17 | 22,61 | 25,40 | SLOW |
| Stage_3-6#2 | 59,54 | 24,06 | 39,06 | SLOW |
| Stage_3-6#3 | 60,08 | 28,41 | 30,76 | SLOW |
| Stage_3-7 | 59,89 | 28,35 | 32,28 | SLOW |
| Stage_3-8 | 60,06 | 20,25 | 20,57 | SLOW |

Comparativo consolidado em world3-opt24-restored/comparativo.csv. As colunas
p99, máximo, resultado e percurso referem-se à última execução. A Opt24
restaurada teve 13/20 médias ≥ 59,5, mas 0/20 na avaliação completa.
O pico de 82,692 °C ocorreu no sensor 1 com oito linhas já registradas.
Comparação dos primeiros e últimos 30 quadros dentro de cada amostra:

| Sala | FPS iniciais | FPS finais | Início do pior quadro |
|---|---:|---:|---:|
| 3-2 sala 3 | 59,90 | 54,46 | 644 ms |
| 3-3 sala 3 | 53,43 | 48,62 | 913 ms |
| 3-4 sala 2 | 57,88 | 46,36 | 1.070 ms |

Para isolar a alimentação, comparar o mesmo pacote Opt24 sem carregador.
Manter os quatro jogadores, os comandos e a direção da câmera. Não há
evidência de que a temperatura sozinha explique o resultado. Para repetir
o empacotamento da Opt24, recompilar primeiro. A saída de compilação no
diretório de QA é a última tentativa, diferente do ZIP restaurado.

## Retomada de 17/12/2026 — Opt32 no SB6 FPS

Base HML c9dd43104. Alterações Opt28–32 locais. O launcher normal foi
restaurado e conferido por SHA-256. Evidências em D:/SB6-Local/Archive/
nas pastas world3-opt32, world3-opt32-critical, world3-opt32-blast,
world3-opt32-repeat e world3-opt32-third. Cada série tem saves isolados.
O ZIP Opt32 tem SHA-256 8BAE5CC6E6E7032183288F82707895F84413FBECCC2752CB82B3703E08A48906.
A cópia de QA exclui alterações do usuário em Player.prefab e Stage_3-6.

No diretório externo de sb6fps, criar fps-world3-explosions.flag para
medir 6 s em Stage_3-4#2. P1 coloca uma bomba a 0,75 s no Update anterior
à leitura do controle. Coletar Stage_3-4#2.blast junto do CSV. FPS da
abertura = 1000 * frames / ms. Uma contagem zero invalida o teste.
Incluir o pior frame da sessão na análise, pois o custo inicial pode
anteceder o primeiro frame iluminado. Para Stage_3-3#3 usar
fps-world3-geyser.flag e procurar SB6 geyser no log. Outros marcadores
opcionais são fps-world3-images.flag e fps-world3-timing.flag. Remover
os marcadores após coletar. Usar apenas dados da seleção atual.

Seleção Stage_3-2#1,Stage_3-2#2,Stage_3-2#3,Stage_3-3#3,Stage_3-4#2.
Quatro humanos, Estender 1024x768, carregando, pico observado 78,1 °C.
Opt28/29 não demonstraram ganho consistente com buffer intermediário,
chunks ou prefetch. Opt30 escalou o calor no PortMaster e incorporou as
aberturas na máscara R8. Opt31 preservou a ocultação de sprites fora
das áreas iluminadas. Opt32 antecipou 16 instâncias e a decodificação
dos sons de explosão da 3-4 (+739 a 774 ms medidos para áudio na carga).

Opt32 na seleção completa deu 53,26 / 56,99 / 49,67 / 52,65 / 46,95 FPS.
Calor visível nos três PNGs. Gêiser inferior (37,-3) para baixo alcançou
Y=5,03 e terminou em Y=1,31. Falta validar online. Na 3-4, a Opt31
atingiu picos de 75,6 e 77,5 ms. Primeira execução Opt32 teve um pico
de 802,5 ms, ainda sem causa confirmada. As três seguintes tiveram
46,1 / 45,0 / 39,5 ms máximos e 42,2 / 44,0 / 42,2 FPS durante a abertura.
Não há 60 estáveis. Investigar primeira execução após instalação e separar
CPU da detonação e custo da máscara antes de publicar. GPU sem tempo válido.

## Retomada Opt33 — 17/12/2026, 3-2 e 3-4

Base publicada a5024692b. Opt33 local instalada em SB6 FPS, sem alterar
o jogo normal. QA fps4p1216, Unity 6000.6.0f1, 1024×768 Estender, quatro
humanos simulados, carregando. Pico na última rodada 76.9 °C no chip.
Em D:/SB6-Local/Archive/ consultar world3-opt33/source.csv e deployed.sha256,
world3-opt32-six, world3-opt33-six e world3-opt33-repeat (CSV e .timing).
Amostra de 2,25 s por sala, exceto 6 s para a bomba. Sem aprovação online.

| Sala | Opt32 | Opt33 | Opt33 repetição | p99 ms repetição |
|---|---:|---:|---:|---:|
| 3-2#1 | 56,81 | 59,86 | 59,80 | 19,80 |
| 3-2#2 | 57,90 | 59,80 | 60,26 | 20,45 |
| 3-2#3 | 50,16 | 52,98 | 51,08 | 31,02 |
| 3-4#1 | 60,08 | 60,12 | 59,98 | 19,20 |
| 3-4#2 | 47,19 | 46,52 | 47,62 | 32,95 |
| 3-4#3 | 60,07 | 60,14 | 60,02 | 20,16 |

O calor evita calcular a onda vertical quando o deslocamento é inferior a
meio texel no blit direto 1:1. Ver world3-opt33-image/Stage_3-2#3.png.
A escuridão recorta os retângulos da malha, mantendo o maior brilho por
sobreposição e a máscara R8 para cadeias densas. Sem ganho conclusivo na
sala 2. Abertura ativa mediu 43,52 / 45,34 / 44,83 FPS respectivamente.

Prioridade seguinte: colocar a bomba no centro visível da câmera na 3-4#2.
A captura world3-opt33-image/Stage_3-4#2.blast.png mostra P1 na borda
esquerda após o deslocamento. A contagem atual mede luz ativa mesmo fora
da tela. Usar fps-blast-image.flag junto com fps-world3-explosions.flag
somente para conferir o recorte (INVALID proposital). Desligar a captura
antes de medir. Na 3-2#3 investigar o pico de câmera em torno de 0,65 s.
Repetir com fps-world3-timing.flag e fps-world3-explosions.flag usando
a seleção Stage_3-2#1,Stage_3-2#2,Stage_3-2#3,Stage_3-4#1,Stage_3-4#2,Stage_3-4#3.
Usar D:/SB6-Local/r36h_sb6.py para SSH e D:/SB6-Local/r36h_fps.py com
--charging e a opção correspondente ao cursor. A última rodada usou
--sb6-selected. Remover flags de diagnóstico no fim. Não alterar Player.prefab
ou Stage_3-6.unity, que eram alterações locais anteriores.

## 18/12/2026 — Opt34–59: picos da 3-4#2 e mundo 3 completo

Commit 47afa1912 em v0.5.0. R36H carregando, Wi-Fi e serviços remotos ativos, quatro
humanos com entradas sintéticas, 1024×768, sem reduzir escala nem remover efeitos.
Builds de diagnóstico em D:/SB6-Local/Archive/world3-opt*. Variação entre rodadas ±1 FPS.

- Etiquetas P1–P6 e setas: atlas único desenhado com uma chamada; o primeiro uso é
  aquecido antes de aparecer. 3-4#2 de 54,3 para cerca de 58,5 FPS (Opt41→46).
- Primeira bomba: BombController.WarmBombPaths clona bomba e bloco sob um objeto
  inativo e traça uma linha de explosão fora do mapa ao carregar a fase, só no
  PortMaster. Colocar caiu de 8–10 ms para ~0 e explodir de ~18 para ~7 ms (Opt54/55).
- Overlays de BlackoutVisibleParts são criados antes, desativados, para inimigos já na sala.
- Descartados sem ganho medido: reveals mesclados, MaterialPropertyBlock compartilhado,
  Shader.WarmupAllShaders (254 s), micro-otimizações de LateUpdate (Opt47/57) e o
  Ripple da 3-3 desenhado por faixas de linha lógica (Opt59, patch em
  world3-opt59/patch/ripple-rows.diff; A/B alternado sem diferença).
- Diagnóstico Opt56: esconder os reveals poupa ~1,3 ms de thread principal e 2 SetPass;
  o SRP Batcher já agrupa os overlays.

Mundo 3, build world3-all58 (mesmo código do commit):

| Sala | FPS | p99 ms | Máx. ms |
|---|---:|---:|---:|
| 3-1#1 / #2 / #3 | 60,11 / 59,81 / 59,78 | 22,12 / 20,87 / 22,81 | 23,62 / 22,71 / 26,55 |
| 3-4#1 / #2 / #3 | 60,12 / 59,38 / 60,05 | 23,41 / 22,41 / 20,85 | 24,33 / 30,99 / 21,55 |
| 3-5#1 / #2 / #3 | 60,36 / 60,40 / 60,19 | 19,42 / 23,35 / 18,66 | 19,43 / 26,04 / 22,13 |
| 3-6#1 / #2 / #3 | 60,08 / 59,96 / 60,38 | 20,38 / 24,65 / 28,65 | 20,48 / 33,99 / 31,44 |

Na primeira rodada a 3-2 marcou 55,97–59,09 e a 3-3 50,38–53,76 FPS, com 6–8 ms de
espera pela GPU; sem a refração a 3-3 subiu para 59,3–60,1 na mesma sessão. Depois a
queda não se repetiu com o mesmo build reinstalado (3-3: 60,13 / 59,53 / 58,74), sem
diferença de temperatura (~70 °C) nem de frequência (GPU 520 MHz, DMC 666 MHz).
Medições seguintes, 3-2 e 3-3 com o código do commit (world3-opt59 legacy2):

| Sala | FPS | p99 ms | Máx. ms |
|---|---:|---:|---:|
| 3-2#1 / #2 / #3 | 60,10 / 60,36 / 60,07 | 21,58 / 20,10 / 19,72 | 25,84 / 20,71 / 20,15 |
| 3-3#1 / #2 / #3 | 59,60 / 59,59 / 60,04 | 21,45 / 20,98 / 21,67 | 22,09 / 22,27 / 23,05 |

Causa da queda transitória da 3-2/3-3 não identificada. Se reaparecer, comparar com
fps-no-refraction.flag na mesma sessão. O p99 ≤ 20 ms e o máximo ≤ 25 ms ainda não são
atendidos em várias salas; os picos restantes vêm de quadros que perdem o vsync.

Gates do commit 47afa1912 (checkout isolado em D:/SB6-Local/QA/fps4p1216):
EditMode 1268/1268 Passed, zero warning CS; Python RoomDirectory 19 OK e Ci 243 OK;
servidor dedicado + 2 clientes Mirror renderizados com
`smoke_full_clients.py --mode NormalGame --scene Stage_3-4 --mechanisms world-blackout
--diagnostics --rendered`: fases e apresentação aprovadas nos dois clientes, sem erros
(D:/SB6-Local/Archive/gates-47afa19). Os caminhos novos só rodam no PortMaster offline;
cliente PortMaster numa sala online não foi testado.

## 18/12/2026 — Distorção por tabelas e aparelho quente

Pedido: manter 3-2, 3-3 e 3-4#2 acima de 59 FPS também com o R36H quente, sem remover
o calor, a água nem a escuridão. No carregador o aparelho não fica abaixo de ~72 °C
parado. Jogando, o power_allocator segura ~80–85 °C e baixa GPU (520→200 MHz) e CPU
(1248→816 MHz). Para medir, as frequências foram limitadas por sudo e restauradas
depois de cada rodada (só como instrumento, não como otimização).
Builds em D:/SB6-Local/Archive/hot.

Mudança: o calor (3-2) e a água (3-3) calculavam senos e divisões por pixel. Agora a
CPU preenche, uma vez por quadro, uma tabela 1×altura (e uma largura×1 para o calor)
em Texture2D RFloat/RGFloat. Um passe novo (pass 1) lê a tabela e desloca a imagem
com o mesmo resultado. Sem suporte a float, ou com fps-legacy-distortion.flag, fica
o passe antigo. StageDistortionTablesTests renderiza os dois passes na GPU sobre ruído
e exige no máximo 1/2000 dos pixels diferentes: 6/6 aprovados. Vale para todas as
plataformas, offline e online.

GPU travada em 200 MHz, CPU 1248 MHz, mesma sessão (d5-g200-*):

| Sala | Antigo | Tabelas |
|---|---:|---:|
| 3-2#1 / #2 / #3 | 35,09 / 35,46 / 35,54 | 46,33 / 45,48 / 48,77 |
| 3-3#1 / #2 / #3 | 30,20 / 30,31 / 30,93 | 39,16 / 40,87 / 40,39 |

Aparelho quente sem limite (72,9 °C no início, máximo 84,2 °C, 76% do tempo ≥ 80 °C;
GPU em média 498 MHz, CPU 1004 MHz), 20 s por sala (d5-heat-tables):
3-2#2 / #3 57,98 / 58,90; 3-3#1 / #2 / #3 53,03 / 48,65 / 46,75; 3-4#2 55,86.
Na rodada quente anterior, com o passe antigo, a 3-2 marcou 54,5–54,9, a 3-3
47,6–48,8 e a 3-4#2 54,8. A comparação na mesma sessão ficou bloqueada pelo limite de
78 °C do executor. Meta não atingida na 3-3 nem na 3-4#2 quente. Desde então o limite
de temperatura para iniciar uma rodada é 80 °C (zonas 0 e 1), nos executores
D:/SB6-Local/r36h_fps.py e na variante do SB6 Teste.

Diagnóstico do que resta:

- Também descartados (diag4, patch em hot/patches/diag4-full.diff): faixas de
  linha em malha (o tiler da Mali sofre com triângulos finos), duas quads por linha,
  seno polinomial e leituras dependentes (estas não eram o custo).
- A 3-3 já pesa na GPU sem o passe: 46,6 FPS a 200 MHz contra 60,1 da 3-2. Escondendo
  grupos inteiros (fps-hide.txt): tilemaps 59,6; sprites 58,9; bolhas 48,1; Ground 51,8;
  Indestructibles 51,1. O custo é a soma do preenchimento, sem um vilão isolado.
- CPU a 1008 MHz: a 3-3#2 gasta 11,4 ms na thread de render com 32–36 draws; ~20% do
  tempo da thread fica dentro de glDraw* no driver Mali (~110 µs por draw) e 36%
  esperando. A 3-4#2 gasta 16,8 ms na principal: LateUpdate 3,5, Update 2,5,
  FixedUpdate 1,9, FinishFrameRendering 7,8.
- O UA_PROF só achou UnityGfxDeviceW. Os nomes UnityMain e Unity_Main_Thre não
  encontram a thread principal. symprof.py simboliza com libunity.so e libil2cpp.so
  dos símbolos do build.

Gates (checkout isolado D:/SB6-Local/QA/fps4p1216, base 0b411ffe9 + esta mudança):
EditMode 1268/1268 Passed, zero warning CS; StageDistortionTablesTests 6/6 com GPU;
Python RoomDirectory 19 OK e Ci 243 OK; servidor dedicado + 2 clientes Mirror
renderizados (D3D11) com `smoke_full_clients.py --mode NormalGame --scene Stage_3-2|3
--coop-world --diagnostics --rendered`: sem erros nem warnings no servidor. Calor e
água aparecem nas capturas dos clientes (D:/SB6-Local/Archive/hot/gates-tables).

## 18/12/2026 — Todas as cenas com o commit 830c44344

Build completo em D:/SB6-Local/Archive/full-830c443, R36H no carregador, limite de
80 °C para iniciar. Campanha com 4 humanos (68,5–82,3 °C) e Battle Mode com 1 humano
+ 5 COM Hard (74,6–83,1 °C), ~2,25 s por cena. Antes = commit 0b411ffe9
(full-0b411ff/clean-*, 73–85 °C).

Abaixo de 59,5 FPS (antes → agora):

| Cena | Antes | Agora | p99 ms | Máx. ms |
|---|---:|---:|---:|---:|
| 2-1 | 52,70 | 52,30 | 31,53 | 287,28 |
| 2-5 | 54,19 | 56,25 | 34,25 | 35,37 |
| 2-6 | 58,72 | 58,94 | 28,68 | 38,55 |
| 3-1#2 | 55,49 | 58,03 | 28,31 | 28,68 |
| 3-2#2 / #3 | 52,56 / 53,94 | 59,22 / 58,51 | 22,62 / 28,86 | 25,35 / 37,23 |
| 3-3#1 / #2 / #3 | 47,87 / 45,77 / 45,49 | 55,08 / 54,13 / 55,24 | 26,09 / 28,59 / 25,37 | 27,52 / 29,64 / 47,79 |
| 3-4#2 | 52,30 | 55,35 | 26,70 | 27,82 |
| 3-5#3 | 58,76 | 59,03 | 28,93 | 34,76 |
| 3-6#2 | 59,48 | 59,14 | 24,58 | 33,49 |
| Battle 2 | 59,79 | 58,01 | 33,85 | 89,62 |
| Battle 4 / 5 | 57,62 / 58,22 | 58,26 / 58,95 | 23,29 / 23,81 | 23,55 / 29,57 |
| Battle 9 / 13 | 59,34 / 59,32 | 59,08 / 58,94 | 23,76 / 25,70 | 24,41 / 47,09 |
| Battle 14 | 53,63 | 53,31 | 26,26 | 28,78 |

As demais cenas ficaram entre 59,6 e 60,3 FPS. A 3-2 subiu ~6 FPS e a 3-3 ~8 FPS.
Fora do mundo 3 as diferenças estão dentro do ruído de amostras de 2 s. Próximos
alvos: 3-3, 3-4#2, 2-1, 2-5 e Battle 14.

## 19/12/2026 — Folga da thread principal e núcleo do jogo

Medição de folga: 20 s por cena, no carregador, com o FPS limitado a 60 pelo Swappy. A
folga é medida como tempo ocupado por quadro: ticks de `/proc/<pid>/task/*/stat` por thread
e `utilisation` da Mali lida via SSH. A thread principal é o gargalo em quase todas as
cenas (9–18 ms na campanha, 16–24 ms no Battle Mode com 5 COM Hard); a GPU usa 2–7 ms a
520 MHz e a thread de render 5–13 ms. O build de FPS ganhou `fps-timing.flag` (fases do
PlayerLoop em qualquer cena), `fps-scripts.flag` (marcadores de build Development) e
`fps-gameplay.flag` (fases do `GameplayPerformanceCapture` em Release, gravadas em
`<cena>.gameplay`).

Mudanças no código do jogo (valem para todas as plataformas, offline e online):

- `FrameObjectCache<T>`: as buscas `FindObjectsByType<MovementController|PlayerIdentity>()`
  e `FindAnyObjectByType<GameManager|PlayerIdentity>()` de inimigos, minas, chefes e
  controladores compartilham uma busca por quadro. `MovementController`, `PlayerIdentity`
  e `GameManager` invalidam o cache em `OnEnable`/`OnDisable`, então o resultado é o mesmo
  da busca direta. Fora do Play Mode a busca continua direta.
- COM no estágio 14: previsão de puxão do ímã memorizada por tile, quadro e número de
  bombas; a varredura de dinamites é compartilhada entre as COMs e refeita só quando o
  tilemap muda; consultas físicas sem alocação; sem closure por chamada em
  `DoesPredictedBombBlastReachTile`.
- Molas do estágio 4: o BFS de pouso não repete a checagem de bloqueio, as posições de
  pouso usadas pela IA ficam guardadas no quadro e `ResolveReferences` só procura na cena
  enquanto falta um tilemap.
- O overlay de marcadores de borda (IMGUI) só fica ativo quando um jogador está perto ou
  fora da borda da tela.

Antes (gp1) → depois (gp4), thread principal em ms por quadro:

| Cena | FPS antes | FPS depois | Principal antes | Principal depois |
|---|---:|---:|---:|---:|
| 1-1 | 60,1 | 59,9 | 9,3 | 9,2 |
| 2-5 | 51,3 | 55,6 | 16,4 | 13,3 |
| 3-4#2 | 54,1 | 53,8 | 16,0 | 16,3 |
| Battle 4 | 49,1 | 55,2 | 19,8 | 17,1 |
| Battle 14 | 45,7 | 55,3 | 21,8 | 16,9 |

Gates: EditMode 1269/1269; Python RoomDirectory 19 e Ci 244 OK; smokes com servidor
dedicado + 2 clientes renderizados em `NormalGame Stage_2-5 --coop-world` e `BattleMode`
sem erros nem avisos do servidor. Próximos alvos: render 2D na thread principal
(`ExecuteRenderGraph`/`Submit`, 3–5 ms), `LateUpdate` da 3-4#2 (3,2 ms) e o `Think` das COMs.

## 19/12/2026 — Estresse com Pierce Bomb + Full Fire e explosões grandes

O build de FPS passou a medir sob estresse por padrão: todos os jogadores (os quatro humanos
da campanha, o humano e as cinco COM do Battle Mode) recebem Pierce Bomb + Full Fire, os
humanos plantam a cada 3 s e todos ficam invulneráveis para a amostra não terminar antes.
A amostra curta passou a 6 s para incluir a explosão. `fps-no-stress.flag` volta ao passeio
antigo. O pacote grava `<cena>.frames` com o tempo de cada quadro e o número de explosões e
de blocos quebrando vivos; `fps-shot.flag` salva uma captura de tela por cena.

Diagnóstico no R36H (carregando, 20 s por cena):

- Primeira explosão grande da fase: pico de 135–310 ms. A detonação levava 60–77 ms
  (instanciar dezenas de partes de explosão e decodificar o som Vorbis, ~40 ms por clipe) e o
  primeiro plantio ~65 ms (folha inteira de sprites carregada três vezes para o Pierce).
- Durante a explosão, ~10 quadros a ~40 ms. Esconder os sprites de explosão ou de quebra não
  muda nada, nem ignorar os pares de trigger explosão×explosão e explosão×Stage. A thread
  principal sobe de ~13 para 18–25 ms (scripts no `FixedUpdate` e física 2D), o quadro passa
  do orçamento, o Swappy cai para 30 FPS e o `FixedUpdate` (50 Hz) roda duas vezes por
  quadro. O alvo é a folga da thread principal, não a GPU.
- As setas de jogador fora da tela usavam IMGUI: ~1,7 ms por quadro na 2-5 com quatro
  jogadores e um travamento de ~240 ms quando a primeira seta aparecia.

Mudanças no código do jogo (todas as plataformas, offline e online):

- `Destructible.Spawn`: as animações de quebra dos blocos são reaproveitadas por prefab em vez
  de instanciadas e destruídas (bombas, chute do Louie amarelo, Roboido e RPC dos clientes).
- `BombExplosion.ReserveWhileFusing`: quando uma bomba começa o pavio, o pool de partes de
  explosão cresce três instâncias por quadro até cobrir as bombas armadas; a explosão usa
  partes prontas.
- `BombController.PrepareForBlast` pede o som da explosão no plantio, e os sons de explosão
  passam a carregar em segundo plano (`loadInBackground`); a folha de sprites do Pierce é
  carregada uma vez e no carregamento da fase.
- As setas de borda são desenhadas com GL depois do render (`endContextRendering`); o IMGUI só
  monta o atlas durante a introdução da fase. Sem atlas (Direct3D, Metal, Vulkan) continua o
  caminho IMGUI. A margem que liga o overlay caiu de 10% para 2% da tela.

Resultados (estresse, 20 s, aparelho a 80–85 °C):

| Cena | Antes FPS | Depois FPS | Pior quadro antes | Pior quadro depois |
|---|---:|---:|---:|---:|
| 1-1 | 58,1–58,3 | 58,9 | 135–143 ms | 74–82 ms |
| 2-5 | 47,6–50,0 | 51,2–53,4 | 215–308 ms | 59–61 ms |
| 3-4#2 | 48,3–49,7 | 47,5–49,0 | 89–96 ms | 70–76 ms |
| Battle 1 | 49,3–53,2 | 51,0 | 55–104 ms | 63 ms |

Na 1-1 a parte da detonação no pior quadro caiu de 62–77 ms para ~18 ms. A queda contínua
durante as explosões continua: depende de baixar o custo base da thread principal (render 2D
~5 ms, scripts) para ficar abaixo de 16,7 ms com a física extra.

### Segunda rodada: custos por script durante as explosões

Um build de QA (não versionado) cronometrou cada `Update`, `FixedUpdate`, `LateUpdate`,
`Awake`, `OnEnable`, `OnDisable` e gatilho 2D, e depois as etapas do plantio e da
detonação. Nos quadros lentos apareceram:

- O crescimento do pool de explosões durante o pavio: 3 clones por quadro custavam 3–5 ms
  (~1,1 ms cada, quase todo no clone nativo com corpo físico e renderers).
- `CameraFollowClamp2D`: fora das salas do mundo 3, `FindObjectsByType` de minecarts a
  cada 0,1 s, 2–3 ms por busca.
- `FrameObjectCache<MovementController>.Active()`: uma busca na cena inteira por quadro,
  0,4–2,4 ms para quem chamava primeiro (minas invisíveis, inimigos, peças de fase).
- A detonação de quatro bombas Full Fire no mesmo quadro: 40–55 ms. As linhas da
  explosão somam 22–41 ms: remover blocos 9–19 ms, chamas visíveis 8–15 ms, hitboxes de
  dano 5–9 ms e o resto em consultas `Physics2D.OverlapBox` por tile.

Mudanças:

- As partes de explosão novas são clonadas sob um objeto inativo e ficam inativas até o
  primeiro uso (sem `Awake`, corpo físico nem registro de renderer). O pool conta as
  instâncias vivas em vez de depender de `OnDestroy`. O crescimento durante o pavio usa um
  orçamento de 0,6 ms por quadro, com no mínimo um clone.
- Toda fase da campanha e do Battle pré-cria 64 partes no carregamento (35–90 ms no R36H).
- A câmera usa o registro de minecarts (`ComSceneObjects`), que já é invalidado no
  `OnEnable`/`OnDisable` deles.
- `MovementController` registra as instâncias de `Awake` a `OnDestroy`, e
  `FrameObjectCache.Active()` filtra esse registro por `activeInHierarchy`. O resultado é o
  mesmo do `FindObjectsByType` (componentes desabilitados incluídos), sem varrer a cena.

Resultados (estresse, 20 s, 80–85 °C, build sem instrumentação):

| Cena | Commit anterior | Agora | Pior quadro |
|---|---:|---:|---:|
| 1-1 | 58,9 | 59,5 | 82 → 69 ms |
| 2-5 | 51,2–53,4 | 51,5 | 59–61 → 63 ms |
| 3-4#2 | 47,5–49,0 | 50,4 | 70–76 → 80 ms |
| Battle 1 | 51,0 | 48,6 e 53,6 | 63 → 54–85 ms |

O grower caiu de 3–5 ms para ~1,0–1,3 ms nos quadros em que roda, e a mina invisível de
0,44 para 0,04 ms por quadro. O que resta é o quadro da própria detonação: ativar ~150
partes com corpo físico e as consultas de física por tile. Reduzir isso exige mudar o que a
IA, os itens e as bombas enxergam como explosão viva, e fica para uma próxima rodada.


## 19/12/2026 — Quadro da detonação e animação de quebra online

Diagnóstico (build com timers por consulta, média por quadro em ms):

- 1-1: linhas 0,18 = chamas 0,07 + hitboxes 0,013 + blocos 0,011 + consultas por tile.
  A ativação das partes (`SetActive(true)`) custava 0,045–0,064, cerca de 30% das linhas, e
  as corrotinas de liberação mais 0,02. Entre as consultas por tile, a do tile destrutível
  (0,013–0,033) era seis a dez vezes as outras: sem `DestructibleTileResolver` na cena (1-1
  e Battle 1), cada dono de bomba refazia a busca na cena a cada quadro de explosão.
- As capturas por onda de quebra (`fps-break-shot.flag`) mostram as animações de quebra
  offline, também nas instâncias reaproveitadas. Online, a apresentação co-op replica cada
  renderer por identidade, e uma instância reaproveitada não voltava a aparecer no cliente.

Mudanças:

- Online, cada quebra cria uma instância nova, como antes do pool; offline mantém o pool e
  pré-cria 32 instâncias por prefab de quebra no carregamento da fase.
- A parte de explosão liberada não é mais desativada: fica ativa com o `Rigidbody2D` fora da
  simulação, renderers desligados e fora do registro `ComSceneObjects` (`IsLive` diz se está
  em uso). Os clones do pré-aquecimento e do crescimento durante o pavio já passam pela
  primeira ativação (`Awake`, corpo físico) e ficam estacionados.
- Um relógio único libera as partes no tempo certo, no lugar de uma corrotina por parte.
- Os resolvers de tile (destrutível, chão, indestrutível) são compartilhados entre os donos de
  bomba, e a busca de um resolver ausente se repete no máximo duas vezes por segundo.

Resultados (estresse, 20 s, 80–82 °C, mesmo protocolo do `final1`):

| Cena | FPS antes → agora | Pior quadro com quebras | Explosão (ms/quadro, pior) |
|---|---:|---:|---:|
| 1-1 | 59,4 → 59,1 | 69 → 43 ms | 0,19 / 15,9 → 0,09 / 14,4 |
| 2-5 | 51,4 → 50,2 | — | 0,09 / 12,4 → 0,06 / 4,2 |
| 3-4#2 | 50,3 → 47,4–49,1 | 80 → 47–62 ms | 0,28 / 23,4 → 0,15 / 14,4 |
| Battle 1 | 48,3 → 49,4 | 85 → 62 ms | 0,25 / 26,4 → 0,13 / 15,4 |

O custo da explosão caiu pela metade e os picos de quebra baixaram 20–40 ms, mas a média de
FPS não mudou: a 80 °C a CPU cai para 816 MHz, e 2-5, 3-4#2 e Battle 1 perdem o vsync em
30–45% dos quadros fora das explosões. O próximo ganho de média está no custo fixo por
quadro (IA COM ~4,6 ms no Battle, movimento e física dos jogadores ~1,6 ms, escuridão da
3-4#2), não mais na detonação.

## 19/12/2026 — Preparação da renderização na CPU

Medição: cópia do URP 17.7 embutida só no projeto QA, com cronômetros em cada etapa de
`UniversalRenderPipeline.Render` gravados no `.phases` (estresse, 20 s, ms por quadro na
thread principal):

| Etapa | 1-1 | 2-5 | 3-4#2 | Battle 1 |
|---|---:|---:|---:|---:|
| Total do `Render` | 3,75 | 4,30 | 5,73 | 4,34 |
| `Submit` (nativo) | 1,17 | 1,25 | 1,79 | 1,61 |
| `Cull` (nativo) | 0,66 | 0,75 | 1,42 | 0,80 |
| Gravação do grafo do Renderer2D | 0,51 | 0,57 | 0,61 | 0,56 |
| Execução do render graph | 0,18 | 0,20 | 0,21 | 0,20 |
| Callback de fim de contexto (marcadores de borda) | 0,22 | 0,37 | 0,39 | 0,00 |
| Demais etapas do URP (dados, volume, hash, compilação, limpeza) | ~0,5 | ~0,5 | ~0,5 | ~0,5 |

- As cenas têm só 12–43 renderers ativos. O `Submit` cresce ~22 µs por draw sobre uma base
  de ~0,75 ms, e o `Cull` tem ~0,6 ms fixos: a maior parte é custo fixo do URP, não dos sprites.
- A/B no QA, todos descartados: renderer Universal (forward) no lugar do Renderer2D com o
  mesmo custo; animação dos tilemaps congelada, 0,07–0,1 ms; canvases do HUD ocultos, 0,25 ms
  no Battle e nada na campanha. O A/B do SRP Batcher não rodou (aparelho acima de 80 °C).
- Os marcadores de borda custam ~0,2–0,4 ms só nos quadros com jogador fora da tela (já são
  um único batch GL). O render target agora só é trocado nesses quadros.
- Profiler nativo: a thread principal se chama "Unity Main Thre" (com espaços). Com
  `UA_PROF=250 UA_PROF_THREADS="Unity Main Thre"` num `prof.env` lido pelo lançador do SB6 FPS
  e `touch game/prof.req` durante a partida, o `prof-N.txt` sai em `sb6fps/game`. Os nomes do
  `libunity.so` do build são só os exportados (build id diferente do Release do Editor), então
  os nomes nativos não são confiáveis; os do IL2CPP são.

Mudanças no código do jogo (todas as plataformas, offline e online):

- `MovementController` pintava o retrato do HUD a cada quadro enquanto o jogador pisca com
  duas buscas `FindAnyObjectByType` na cena inteira, uma delas sempre sem resultado (o HUD
  do outro modo). `HudPortraitInGridLayout` e `BattleModeHud` se registram em
  `FrameObjectCache<T>` e os avisos de retrato usam `AnyTracked()`, que não varre a cena.
- Os resolvers de tile se registram do mesmo jeito; a busca de reserva por um resolver
  inativo ou ausente roda no máximo a cada 5 s.
- O log do código Konami só monta a mensagem com os logs ligados.

Resultado no Battle 1: corrotinas 1,00 → 0,34 ms por quadro e `FixedUpdate` 1,30 → 1,05 ms. A
preparação da renderização em si não tem mais folga relevante no código do jogo: o próximo
ganho por quadro está nos scripts (`Update` 2–3 ms na campanha e ~8 ms no Battle com 5 COM,
`FixedUpdate` ~2,5 ms na 2-5 e na 3-4#2, `LateUpdate` 3,4 ms na 3-4#2).

## 20/12/2026 — Animação de quebra fantasma e scripts do jogador

Correção visual: a animação de quebra reaproveitada do pool aparecia de novo sobre um bloco
quebrado antes. O `AnimatedSpriteRenderer` guarda no `Awake` a posição local em que o objeto
começou e devolve o objeto a ela ao desativar e a cada quadro aplicado; uma instância movida
enquanto inativa voltava ao lugar da primeira quebra. `Destructible.Spawn` agora chama
`RebaseVisualPosition()` antes de reativar. As partes de explosão têm `Rigidbody2D`, e o
componente não mexe na posição delas. Validado com capturas da segunda e da terceira onda
de quebra na 1-1: só os tiles atingidos pela chama atual mostram a animação.

Medição dos scripts do jogador (cronômetros por método só no QA, ms por quadro, 4 jogadores
na campanha e 6 no Battle):

| Script | 1-1 | 2-5 | 3-4#2 | Battle 1 |
|---|---:|---:|---:|---:|
| `MovementController.FixedUpdate` | 0,79 | 0,98 | 1,35 | 1,46 |
| `MovementController.Update` (entrada) | 0,51 | 0,49 | 0,62 | 1,09 |
| `InactivityAnimation.Update` | 0,25 | 0,25 | 0,29 | 0,32 |
| `BombController.Update` | 0,18 | 0,19 | 0,22 | 0,34 |
| `NetworkBombFx.LateUpdate` | 0,13 → 0,01 | 0,14 → 0,01 | 0,16 → 0,01 | 0,17 → 0,01 |
| `NetworkMountAnimation.LateUpdate` | 0,06 → 0,00 | 0,08 → 0,01 | 0,11 → 0,01 | 0,11 → 0,01 |
| Esteiras (`BattleMode5ConveyorController.FixedUpdate`) | — | — | 0,48 → 0,18 | — |

- Dentro do `FixedUpdate` do jogador, as sobreposições de física (`GetObstacleHitCount`) somam
  0,26–0,57 ms e são chamadas várias vezes por passo por `IsSolidAt` e `IsBlockedAtPosition`.
  Memorizar essas consultas dentro do passo exige cuidado: um chute dentro da checagem de
  bloqueio muda o mundo no meio do passo.
- Offline, `NetworkBombFx` limpava treze estados de previsão de cliente a cada quadro, e
  `NetworkMountAnimation` fazia buscas de componente que retornavam sem efeito; agora a limpeza
  roda uma vez e o `LateUpdate` sai cedo. Online, o comportamento é o mesmo de antes.
- As esteiras pulam as quatro buscas de habilidade por jogador fora da esteira e sem curva
  pendente (o alvo retornaria falso sem estado para limpar).
- Caches por objeto: habilidade de chute no `ApplyDirectionFromVector`, `SpriteRenderer` do
  próprio objeto no `AnimatedSpriteRenderer`, `StunReceiver` por jogador no `PlayerInputManager`
  (o atordoamento continua lido ao vivo). O Electro não aloca mais o vetor de direções a cada passo.
- O profiler nativo perde a pilha quando o código nativo não tem frame pointer: 53–79% das
  amostras ficam sem origem, e os nomes nativos aparecem trocados. Use os cronômetros por método
  do QA (`PortMasterSceneFps.Scope`) para custos de script.
- Os logs pesados do movimento (`LogCurve`, `LogBombEscape`) têm `[Conditional]` e não custam
  nada no build; nenhum pico das medições teve coleta de GC.

## 20/12/2026 — Reaproveitamento das caixas de colisão do movimento

- O `MovementController` repetia, no mesmo passo, a mesma caixa de `OverlapBox` em várias
  checagens (curva, deslize, bloqueio, bomba). Agora o resultado fica guardado durante um
  `FixedUpdate` ou `Update` do jogador (até 16 caixas, comparação exata de posição e tamanho) e é
  descartado a cada `Rigidbody.position =`, a cada habilidade que trata um bloqueio (chute,
  empurrão) e quando o filtro de obstáculos muda. Fora desse escopo, a consulta é direta como antes.
- Validação no R36H com `fps-probe-verify.flag` (refaz a consulta e compara): 0 divergências em
  1-1, 2-5, 3-3 (três salas), 3-4 sala 2, Battle 1 e Battle 5; cerca de 20% das consultas
  reaproveitadas. `fps-no-probe-cache.flag` desliga o cache para A/B: no Battle 1,
  `PlayerMovement` caiu de 0,81 para 0,71 ms por quadro, e `PlayerPhysicsStep` de 0,83 para 0,78 ms.
- O primeiro build travou (SIGSEGV) porque o invólucro da habilidade chamava a si mesmo. Os testes
  EditMode `MovementProbeCache_*` agora cobrem esse caminho com uma habilidade que tira o bloco da
  frente, além de rotas com pilares e curvas no meio do tile, comparando posição a posição com o
  cache desligado.
- Matriz de colisão 2D: `Explosion` não gera mais contato com `Explosion` nem com `Stage`. Nenhum
  objeto dessas camadas tem `OnTrigger*`/`OnCollision*` que reaja ao outro; as consultas por
  camada (`OverlapBox`, raycasts) não usam a matriz. `Physics2DFixedUpdate` na 3-4 sala 2 caiu de
  1,22 para 1,01 ms por quadro; no Battle 1 ficou igual.
- O FPS médio continua limitado pela temperatura (~52 na 3-4 sala 2, 50–55 no Battle 1 com cinco
  COM Hard); o ganho aparece em ms por quadro. No Battle, a IA dos COM (`ComUpdate` ~4,5 ms) segue
  sendo o maior custo de script.

## 2-5 apagada: furos de luz por grade (20/12/2026)

Na 2-5 o escuro é uma `Image` de UI com `UI/SpotlightMask`; cada explosão registra cinco furos e o
fragment shader percorria todos os furos em cada pixel da tela. No PortMaster e no Android,
`SpotlightMaskGrid` divide a imagem em 16×14 células, e cada célula leva por vértice (`TEXCOORD1`,
sem interpolação) os até quatro furos que a alcançam, com a mesma borda suave; célula com mais de
quatro volta ao laço completo. O resultado visual é o mesmo e o caminho só muda quando a lista de
furos muda. Clientes online passam por `PresentNetworkBlackout` → `FlushSpotlightsToShader`, então
usam a mesma grade.

| Stress da 2-5 (4P, Pierce + Full Fire) | p95 | p99 | > 25 ms | FPS |
|---|---:|---:|---:|---:|
| 8e1b1ce | 33,0 ms | 41,1 ms | 20 | 56,3 |
| Com a grade (2 execuções) | 28,1 / 22,6 ms | 39,3 / 26,9 ms | 19 / 5 | 56,8 / 59,1 |

- `fps-real-flow.flag` roda as fases como o jogador as começa (1 jogador, caminhada da introdução).
- 2-3: molas, barco, submarino e porta de saída estavam em Default/0, empatados com os tilemaps de
  chão, água e blocos fixos. Com o empate, o Unity 6000.7 passou a desenhá-los por baixo; no R36H
  eles estavam ativos e dentro da câmera, mas sumidos. Agora usam a ordem 1, acima do chão e abaixo
  dos jogadores (4–5). A correção vem do prefab e da cena, então vale offline e online. Conferido
  pelo jogador no slot `SB6 Teste`.
- Em 26/12/2026 o Ripple da 3-3 deixou de existir: a água agora é um desenho repetido de luz sobre a
  cena, sem a cópia da tela. Ainda não foi medido no R36H.
