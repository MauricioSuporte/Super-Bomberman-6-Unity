# Pendência: clientes macOS e Linux na pipeline de PRD

Registro de 2026-12-17. A pipeline de PRD ainda não gera clientes macOS nem Linux. O workflow `.github/workflows/private-hml.yml` já gera Linux para o HML. O macOS só foi gerado localmente, para teste.

## Situação do macOS

- Build local gerado do commit `5b6bb891c` com Unity 6000.7.1f1, Mono, binário universal x64 + ARM64.
- Funcionou em um MacBook M5 Pro (Apple Silicon). O teste online não foi confirmado: o HML estava em outro commit (`96740100b`).
- Não abre em macOS 10.13.6. O `UnityPlayer.dylib` do Unity 6.7 exige macOS 12.0 nas duas arquiteturas (`LC_BUILD_VERSION minos 12.0`). Mudar `macOSTargetOSVersion` não resolve. Requisito publicado: **macOS 12 (Monterey) ou mais novo**.
- O app tem cerca de 1,55 GB, quase tudo em `Resources/Data/resources.assets.resS`. Compactado em zip, fica com cerca de 182 MB.

## O que já existe

- `OnlineClientBuild.BuildMac` em `Assets/Editor/OnlineClientBuild.cs` (menu Build > Online Client (macOS)):
  - gera `Build/OnlineClient/macOS/Super Bomberman 6.app`;
  - força a arquitetura universal com `EditorUserBuildSettings.SetPlatformSettings(..., "Architecture", "x64ARM64")`. A API é por string porque `UnityEditor.OSXStandalone` só compila onde o módulo Mac está instalado. Sem essa chamada, o build sai só com ARM64.
  - A checagem de saída do `Build` aceita diretório, porque o `.app` é uma pasta.
- `Tools/Ci/package_macos.py` monta o zip com permissões Unix e inclui:
  - o executável, as `.dylib` e o `.bundle` com modo 755;
  - `Abrir Super Bomberman 6.command`, que remove a quarentena, assina localmente (ad-hoc) e abre o app;
  - `LEIA-ME.txt` com os passos do Gatekeeper.
  - Um zip comum gerado no Windows perde o bit de execução, e o app não abre.
- Linha de comando usada localmente:
  - `Unity -batchmode -nographics -quit -executeMethod OnlineClientBuild.BuildMac -buildTarget OSXUniversal`, chamada pelo `release.unity(...)`;
  - antes de chamar, gravar o commit em `Assets/Resources/OnlineBuildIdentity.txt`, como faz o `prepare_build`.
- O módulo **Mac Build Support (Mono)** está instalado no 6000.7.1f1 desta máquina, que também roda o runner. Comando usado, elevado e com TEMP no C: por falta de espaço no D: (ver `AGENTS.md`/memória):
  - `"Unity Hub.exe" -- --headless install-modules --version 6000.7.1f1 --module mac-mono --childModules`
  - A cada nova versão do Unity, instalar também `mac-mono`, além de `android linux-mono linux-server`.

## Cuidados observados

- O build OSX em batchmode reserializou arquivos rastreados e criou `ProjectSettings/Packages/`:
  - atlas de fontes TMP (esvaziados);
  - `DefaultVolumeProfile`, `SuperBombermanURP`, `UniversalRenderPipelineGlobalSettings`;
  - `MultiplayerManager`, `UnityConnectSettings`.
  - No CI o checkout é limpo a cada run. Localmente, é preciso reverter depois do build. Antes de colocar na pipeline, investigar se isso afeta os builds seguintes no mesmo run, por exemplo atlas de fonte vazio no próximo player.
- Sem assinatura Developer ID nem notarização, a primeira abertura exige clique direito > Abrir, ou "Abrir Mesmo Assim" no macOS 15+. Para PRD:
  - avaliar uma conta Apple Developer e assinar/notarizar;
  - o `rcodesign` permite fazer isso a partir do Windows.

## Passos para a pipeline de PRD

1. **Definir o workflow de PRD.** Hoje só existe o HML. Decidir se o PRD é um novo workflow ou um modo do `release.py`.
2. **Registrar a plataforma `macos`** em `Tools/Ci/release.py`, `PLATFORMS`: `("OnlineClientBuild.BuildMac", "OSXUniversal", "Player")`. Incluir a plataforma na ordem `pending` do `hml_step` e no equivalente de PRD.
3. **Empacotar.** Em `package_platforms`:
   - chamar `package_macos.py`;
   - escrever `build-info.json` (sourceCommit/protocol) dentro do `.app`, como em Windows/Linux;
   - registrar `macPackage`/`macSha256` no manifesto `client-update.json`.
4. **Publicar.** Em `publish_client`, adicionar `macos` ao mapa de nomes estáveis (`SB6-macOS.zip`) e ao laço de plataformas publicadas.
5. **Linux no PRD.** Reaproveitar o fluxo do HML:
   - `OnlineClientBuild.BuildLinux`;
   - `GameUpdater.py` e `client-files.json`;
   - `SB6-Linux.zip` e `linux-release.tar.gz`.
6. **Atualização no jogo para macOS.** Ainda não existe. Definir se o Mac terá auto-update, adaptando o `GameUpdater.py`, que hoje atende o Linux, ou se terá só download manual. Um `.app` atualizado perde a assinatura ad-hoc, e por isso o updater precisaria reassinar.
7. **Testes.**
   - Cobrir em `Tools/Ci/test_release.py` a nova plataforma e as entradas do manifesto.
   - Validar offline e online em um Mac real com o servidor no mesmo commit, conforme o contrato de validação offline/online.
8. **Runner.** Garantir o módulo `mac-mono` instalado e espaço em disco para mais cerca de 1,6 GB de build e o zip.
