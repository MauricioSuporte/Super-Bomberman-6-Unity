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
