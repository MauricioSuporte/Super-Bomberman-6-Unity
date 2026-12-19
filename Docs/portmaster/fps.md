# Medição rápida de FPS no PortMaster

Extraia o ZIP de diagnóstico na pasta de ports e abra **SB6 FPS** pelo menu do aparelho. O diretório
`sb6fps` é independente de `superbomberman6`. Não copie o APK de diagnóstico sobre o jogo.
O teste sai ao terminar. Use Select + Start para interromper. Evite tocar nos controles durante a amostra.

Em `sb6fps/game/data/external/fps-scenes.txt`, use uma das opções abaixo.

- `quick` é o padrão. Mede Stage_1-1 e BattleMode_1.
- `gameplay` percorre campanha e arenas na ordem da build, com 50 medições.
- `campaign` percorre as 21 cenas Stage_ habilitadas e gera 35 amostras, incluindo o hall.
- `rooms` mede as 18 salas do mundo 3 e os combates `Stage_3-7` e `Stage_3-8`. Cada combate recarrega o hall e inicia a sequência de entrada correspondente. Só conta quando o duelo está ativo. Use `Stage_3-4` para as três salas ou `Stage_3-4#2` para a segunda.
- `battle` percorre as 15 arenas BattleMode_ habilitadas.
- `Stage_3-3,BattleMode_2` mede apenas essas cenas. Use nomes exatos separados por vírgulas.
- `all` inclui também menus e demais cenas em repouso, sem conectar ao lobby.

A campanha usa quatro jogadores locais humanos com equipamento inicial e proteção contra dano
para evitar perder participantes antes de chegar à terceira sala. Outras causas de morte podem invalidar
a medição. As transições internas usam o fluxo do jogo com fades encurtados e sem exigir a abertura
da saída. A medição exclui essas transições. No mundo 2 e nas salas do mundo 3, o teste dá à câmera
um alvo sintético no extremo da área de movimento. A câmera mantém a velocidade e os limites do jogo.
A coluna pan indica se há rolagem prevista e travel_px registra o maior deslocamento desde a posição
inicial em pixels de referência (16 por unidade). Menos de um pixel quando pan vale 1 invalida a linha.
O teste mede o custo da rolagem sem exigir que os jogadores atravessem a fase.

Na batalha, P1 é humano e P2 a P6 usam a IA Hard do jogo. O hall mantém os quatro jogadores em repouso.
Nas fases e arenas, o teste simula comandos nos slots humanos, muda a direção a cada
750 ms e solicita uma bomba aos 750 ms. Não confirma o deslocamento nem a explosão.

Cada linha de `fps-*.csv` na mesma pasta registra uma cena. O arquivo .done contém a quantidade
de cenas processadas. Confira a lista com o leitor, pois cenas desconhecidas são ignoradas no aparelho.
O carregamento e a espera pelos controles ficam em setup_s. Após a carga, o teste espera 250 ms,
procura jogadores disponíveis e aguarda mais 350 ms de aquecimento. O limite de espera é de
25 segundos desde o início da carga. A amostra mede 2,25 segundos de intervalos entre frames da Unity.
Mudança de cena, morte, pausa ou composição incorreta invalidam a amostra de jogo.
O diagnóstico não impõe corte de temperatura.

Execute `python Tools/PortMaster/check_fps.py caminho.csv quick` com a seleção usada no aparelho.
Para repetir só as cenas lentas, inválidas ou ausentes, acrescente `--retry fps-scenes.txt` e copie o
arquivo gerado para a pasta do relatório no aparelho. Se todas passarem, o leitor mantém o arquivo
existente. Para restaurar o teste curto, escreva `quick` no arquivo.
O código de saída é diferente de zero para relatório incompleto, inválido ou lento. O critério inicial
é média de pelo menos 59,5 FPS, p99 de até 20 ms e nenhum quadro acima de 25 ms. A coluna
over_budget conta intervalos acima de 1000/60 ms, inclusive pequenas oscilações do relógio.
Esses limites servem para triagem. Repita a quente e valide partidas completas no hardware para
avaliar estabilidade, apresentação no painel, carga prolongada, explosões simultâneas e temperatura.
Registre modelo, build, condições térmicas e CSV. Testes unitários do leitor usam dados simulados.

## Gerar em cópia isolada

Use a versão de ProjectVersion.txt com Android Build Support, identidade Git disponível e
`-batchmode -quit -projectPath <projeto> -buildTarget Android -executeMethod OnlineClientBuild.BuildPortMasterFps -logFile <log>`.
Com UnityPy==1.25.4 instalado, execute `python Tools/PortMaster/package_fps.py <projeto> <novo.zip>` na raiz do repositório correspondente.
Apenas esse player recebe SB6_PORTMASTER_FPS e usa fps-saves. O empacotamento verifica identidade,
runtime e conteúdo do ZIP. Rode `python -m unittest discover -s Tools/PortMaster -p test_fps.py` para o leitor.

Para tempo de carga, leia as linhas `[SceneLoad]` de `r36h.log` conforme [load-times.md](load-times.md).
