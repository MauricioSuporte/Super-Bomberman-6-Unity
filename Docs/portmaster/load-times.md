# Tempo de carga das fases

Investigação de 18–19/12/2026 no R36H Pro Max (PortMaster, ligado ao carregador, temperatura inicial
abaixo de 80 °C). As correções valem para todas as plataformas, online incluído. O aparelho só torna o
custo visível.

## Como medir

`SceneLoadProfiler` escreve linhas `[SceneLoad]` no log do player em qualquer plataforma com vídeo.
Servidores headless ficam de fora.

- `blocked_ms` mede do último frame antes da carga até `sceneLoaded`: descarga, leitura, Awake e OnEnable.
- `start_ms` mede de `sceneLoaded` até o primeiro frame (Start e o primeiro Update).
- `audio_ms` soma os `LoadAudioData` síncronos dentro da janela. Clipes acima de 50 ms aparecem em
  uma linha `audio clip=`.
- `settle` resume os dois segundos seguintes: maior frame e excedente acima de 33 ms.
- `boot` sai uma vez por processo, no primeiro frame: idade do processo (via `/proc`, que no PortMaster
  inclui o host) em SubsystemRegistration, BeforeSceneLoad, `sceneLoaded` e primeiro frame. Sem `/proc`,
  os tempos contam a partir de SubsystemRegistration.

Só nos builds de diagnóstico (`SB6_PORTMASTER_FPS` ou Development), `SceneLoadLoopBreakdown` nomeia os
subsistemas do PlayerLoop de qualquer frame acima de 250 ms após a carga. `LoadProbe.Mark` marca trechos
dentro de um frame e some do build normal.

No R36H, use o diagnóstico de [fps.md](fps.md) com `quick` e leia `r36h.log`. O harness carrega as cenas
pelo mesmo `SceneManager.LoadScene` síncrono do jogo. Antes de cada fase ele pede a pré-carga das skins,
como fazem o mapa e o menu de batalha, e espera até 8 s, o equivalente ao tempo de menu. `setup_s`
continua incluindo a introdução da fase até os jogadores poderem se mover.

## Resultados (`quick`, setup_s)

| Build | Stage_1-1 | BattleMode_1 |
|---|---:|---:|
| Base 7b092fd (somente instrumentação) | 12,96 s | 9,86 s |
| Música em segundo plano | 8,28 s | 8,64 s |
| + folhas de skin STORED no APK (teste só de empacotamento) | 5,57 s | 6,39 s |
| + todas as entradas STORED (teste só de empacotamento, APK de 1,5 GB) | 5,57 s | 6,39 s |
| Cache e pré-carga de skins, APK normal | 8,21 s | 7,93 s |
| + sprites montados pelo catálogo de layouts (entrega) | 5,26 s | 6,24 s |

Arquivos em `D:/SB6-Local/Archive/loadopt-*` (CSV, `r36h.log`, sensores).

## Causas encontradas

1. **Música decodificada inteira na thread principal.** As 89 músicas (20 s ou mais) usavam Decompress On
   Load sem Load In Background. `GameMusicController.PreloadDefaultMusic` decodificava introdução, loop,
   morte e todas as salas no Awake. Na Stage_1-1 eram 3,3 s + 1,4 s de Vorbis. Na batalha, 1,0 s do tema.
   No mundo 3, várias salas somavam ainda mais.
   - Agora todas carregam em segundo plano. No Android usam Compressed In Memory, o mesmo formato que o
     pacote PortMaster já aplicava às músicas de batalha. O desktop mantém Decompress On Load, que a
     calibração de volume do Editor exige.
   - `GameMusicController` repete o `Play` quando os dados chegam e só conta a introdução depois disso.
     Assim um loop não começa antes da hora.
2. **Folhas de skin.** Cada jogador fazia `Resources.LoadAll<Sprite>` da sua folha (textura 1536×512
   RGBA32, 138 sprites), a cada cena e rodada. No R36H isso custava ~1 s na primeira leitura e ~135 ms
   com a folha já residente. Com quatro jogadores, eram ~3 s parados no primeiro frame.
   - O custo não estava na textura, mas nos 138 objetos `Sprite`: a Unity os grava depois dos 3 MB da
     textura no mesmo arquivo, e cada leitura volta ao meio de uma entrada Deflate (causa 3).
   - Agora o gerador do Editor grava no `BomberSkinCatalog.txt` os retângulos, pivôs e PPU de cada folha
     (12 layouts distintos para 356 folhas). `PlayerBomberSkinController` carrega só a textura e cria os
     sprites com `Sprite.Create` (Full Rect, o mesmo resultado visual com alpha). Isso custa 14–17 ms por folha,
     contra ~1 s antes. Sem layout no catálogo, o `LoadAll` continua como alternativa.
   - O teste EditMode `SkinCatalogLayoutsMatchImportedSprites` compara cada layout com os sprites
     importados. Ao mudar o recorte de uma folha, rode `Tools/Sprites/Refresh Bomber Skin Resource Catalog`.
   - O cache de frames é compartilhado (oito folhas mais recentes), e `PrefetchSheet` lê a textura pela
     thread de carregamento da Unity quando a skin é confirmada, ao abrir o mapa e ao abrir o menu de
     batalha. Sozinho, o cache não bastava: no APK normal a primeira leitura das folhas seguia em ~1 s cada.
3. **Leitura Deflate do host.** O `ua_host64` (wild1walker, MIT) implementa `AAsset`, e a leitura com
   acesso aleatório de uma entrada Deflate do APK fica quadrática. Uma descompressão simples da mesma
   folha leva 30–40 ms no aparelho. Gravar a entrada STORED reduz o `LoadAll` a 44–210 ms.
   - As folhas somam 1078 MB descomprimidas (357 arquivos) e 24 MB comprimidas. Gravá-las STORED levaria
     o `base.apk` de 282 MB para ~1,5 GB, por isso o empacotamento não mudou.
   - O ganho equivalente vem dos sprites montados pelo catálogo, que dispensam essas leituras. Se o tamanho instalado deixar de importar, ou se o
     host passar a manter o estado do inflate entre leituras, isso volta a ser opção (`prepare_runtime_apk.py`).

O travamento após o primeiro frame caiu de ~3,3 s para ~0,4 s na fase e de ~2,3 s para ~0,4 s na batalha.

## Ainda pendente

- O menu de seleção de skin (`BomberSkinSelectMenu`) ainda usa `LoadAll` nas prévias. Ele pode reaproveitar
  o mesmo catálogo.
- `BattleModePrewarm` decodifica ~88 efeitos curtos (1,7 s) ao carregar a arena, de propósito, para que
  o primeiro uso de cada som não trave a partida. Torná-lo assíncrono exige Load In Background nos efeitos
  e validação de latência de áudio.
- Ainda não houve validação online com servidor dedicado e dois clientes, nem da suíte EditMode completa.
  O pedido desta rodada dispensou os testes do jogo. A troca de música e de skin usa o mesmo código offline
  e online, e o servidor headless não executa nenhum dos dois caminhos.
- O teste auditivo das transições introdução → loop com carga em segundo plano está pendente, assim como
  a calibração de volume do Editor com Load In Background.

## Inicialização até o título (20/12/2026)

Medida no R36H com a build instalada (6956e097e) contra a nova (8e1b1ce + mudanças), no slot de
teste `sb6teste`, alternando as variantes. Cada linha do `log.txt` recebeu horário de um leitor
externo. O host grava o log em blocos, então só marcos espaçados são confiáveis. Na abertura fria, o
cache de páginas foi limpo antes de cada execução (`drop_caches`). Esse é o caso real ao abrir pelo
menu. Na abertura aquecida, os arquivos já estavam em memória.

| Trecho (abertura fria, 3 execuções cada) | Instalada | Nova |
|---|---:|---:|
| Áudio iniciado → IL2CPP iniciado | 2,57–2,65 s | 2,29–2,39 s |
| Início da Unity → primeiro frame do título | 6,57–6,65 s | 6,24–6,29 s |
| Leitor → primeiro frame do título | 11,66–11,77 s | 11,35–11,40 s |
| `update.py recover` no launcher (medido à parte) | 0,78–0,89 s (0,52 s aquecido) | omitido sem atualização pendente |

Linha do tempo aquecida da build instalada: launcher ~1,7 s, host ~0,8 s (vídeo e ffmpeg), Unity ~5,2 s
até o primeiro frame. Na abertura fria, o trecho antes da Unity sobe para ~5,1 s. `control.txt` do
PortMaster custa 2,6 s frio, e as bibliotecas do host também pesam. Nenhum dos dois é código do jogo.

Mudanças (todas as plataformas, offline e online iguais, porque não envolvem rede):

1. **Pós-processamento do URP fora da build.** Nenhuma câmera liga pós-processamento, mas o Renderer 2D
   referenciava o `PostProcessData` padrão. Com `m_PostProcessData` nulo (o toggle oficial do Renderer 2D) e
   *Strip Unused Post Processing Variants and Resources* ligado, o URP deixa de incluir film grain, SMAA,
   blue noise e 16 shaders de pós. O `globalgamemanagers.assets`, lido inteiro no boot, caiu de 14,3 MB
   para 2,5 MB, com −0,34 s na abertura fria. Na aquecida, a diferença ficou dentro do ruído. Todos os
   caminhos do Renderer2D já exigem `m_PostProcess != null` e `postProcessEnabled`, e o calor e a água do
   mundo 3 (`StageHeatDistortionRendererFeature`) já tratam o caso sem pós. `StageDistortionTablesTests`
   com GPU: 6/6.
2. **Launcher sem Python a cada abertura.** `update.py recover` só roda quando há algo a recuperar: pasta
   `game` ausente, `sb6-pending` ou `sb6-first-boot`. São os mesmos estados que `recover()` trata, e
   `test_launcher_runs_recover_whenever_it_has_work` mantém os dois alinhados. O launcher fica fora da
   troca interna, então só chega a quem instalar o ZIP completo.
3. **Fontes do sistema.** O título e o menu de controles procuravam 13 fontes do sistema a cada atualização
   do menu, sem guardar a falta. Eram 65 buscas e 65 linhas de log com stack trace por abertura no
   PortMaster. Agora a busca pula fontes que já desenham o caractere e usa um cache por processo
   (`LocalizedTmpFontFallback.FindOsFallback`). O log caiu para zero buscas, mas o tempo não mudou.
   O travamento de ~0,6 s no título, nos dois primeiros segundos, continua, e a causa não foi isolada
   (não são as fontes). `SceneLoadLoopBreakdown`, num build de diagnóstico, é o próximo passo.
4. **Folhas de skin geradas com um sprite só.** O `ResourceManager` tinha 64.223 entradas, das quais
   54 mil eram sprites das folhas de skin (138 sub-assets cada). Um A/B no aparelho com o índice reduzido
   a uma entrada por folha (edição binária, só para medir) cortou ~0,7 s da Unity em abertura aquecida, e o
   arquivo caiu de 8,7 MB para 4,3 MB. Agora as 329 folhas geradas além da paleta 1 importam como
   `Single`; a paleta 1 de cada pasta continua fatiada, porque o `Player.prefab` usa os quadros dela e o
   catálogo copia o layout dela para as outras paletas da pasta (`BomberSkinCatalog.txt` não mudou).
   Jogadores, prévias do menu de skins e disfarce do Chameleon montam os quadros com `Sprite.Create`
   pelo layout (`PlayerBomberSkinController.GetSheetFrames`), o mesmo caminho que os jogadores já
   usavam na partida, com o mesmo cache e prefetch; não há `LoadAll` novo na partida nem na seleção.
   Online, o catálogo co-op da 1-3 guarda um sprite por folha como base de textura (de 4,2 MB para
   268 KB) e o cliente recria os quadros pelo retângulo enviado, como antes. O gerador converte novas
   folhas no pré-build e `GeneratedSkinSheetsImportOneSpriteAndShareTheSlicedLayout` protege o formato.

Pendente:

- `global-metadata.dat` sem compressão no APK não mudou nada: o IL2CPP lê a cópia extraída em
  `data/external/il2cpp`.
- A linha `boot` da build medida usava `realtimeSinceStartup`, que saiu fora de ordem no host. A versão
  final usa o Stopwatch para todos os marcos e ainda não rodou no aparelho.
- Não houve validação com servidor dedicado e dois clientes. As mudanças não tocam rede nem gameplay,
  mas a conferência visual da build nova no portátil ficou com o jogador (slot `SB6 Teste`).

