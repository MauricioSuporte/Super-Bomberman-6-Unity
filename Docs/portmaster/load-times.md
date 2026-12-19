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
