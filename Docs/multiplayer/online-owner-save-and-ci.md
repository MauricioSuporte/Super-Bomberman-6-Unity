# Online com save do dono e publicação automática

O dono é o primeiro participante da sala. Start Game envia uma cópia do seu
save para a sessão do servidor: slots, progresso, desbloqueios, configurações
de Battle Mode e recordes. Controles, idioma, vídeo e layout de toque não são
transmitidos nem substituídos. O servidor continua responsável pela simulação.

## Fluxos

- Normal Game: lobby → SkinSelect → SaveFileMenu → WorldMap → fase escolhida.
  O dono pode criar um jogo ou continuar um dos seus três slots, com a dificuldade
  e as fases disponíveis nesse save. A quantidade de humanos vem da sala.
- Boss Rush: lobby → SkinSelect → BossRush → chefe. A dificuldade e o loadout
  vêm do menu nativo, respeitando desbloqueios e recordes do dono.
- Battle Mode: lobby → BattleModeMenu → arena. A configuração inicial vem do
  dono; jogadores conectados ocupam slots Man e os COM salvos são preservados.

Somente o dono controla os menus de configuração, save, mapa e dificuldade.
Cada participante controla a própria seleção de personagem, na sua vez, usando
os comandos locais de P1. Na partida, cada máquina continua usando seus próprios
bindings, associados ao seu slot da sala. Não se importam controles do dono.

O progresso recebido do servidor é salvo no computador do dono. Os convidados
recebem uma cópia temporária para apresentar as mesmas telas e regras; ao sair,
seus saves originais são restaurados. A VM não grava o save do dono no disco.
Sair da sala, ou perder a conexão de um participante registrado, encerra a sala
para todos e retorna os clientes à TitleScreen. Não há transferência de dono.

O protocolo atual é 14 e inclui a identidade do build na autenticação.
Servidor, API e clientes devem ser recompilados juntos, mesmo mantendo 0.5.0.

## Runner Windows

Runner registrado: `SB6-Mauricio-Windows`, label `sb6-unity`. Está instalado em
`%USERPROFILE%\.sb6-actions-runner`, fora do checkout de desenvolvimento. A tarefa
do Windows `SB6 GitHub Actions Runner` inicia o listener ao entrar na conta.
O PC precisa estar ligado, com a conta conectada, Unity licenciado e Tailscale
conectado para acessar `mauricio@100.64.0.46`. O runner usa o SSH já configurado
nessa conta; nenhuma chave privada é colocada no repositório ou nos artefatos.

Verificação e controle pelo PowerShell:

```powershell
Get-ScheduledTask -TaskName 'SB6 GitHub Actions Runner'
Start-ScheduledTask -TaskName 'SB6 GitHub Actions Runner'
Stop-ScheduledTask -TaskName 'SB6 GitHub Actions Runner'
```

O workflow `.github/workflows/online-release.yml` é executado em pushes feitos
por `MauricioSuporte` na branch real `v0.5.0`, ou por disparo manual nessa branch (quando o workflow também estiver na branch
padrão, `main`, como exigido pelo GitHub).
Não é executado em pull requests. Ele usa um checkout próprio dentro do runner,
sem abrir, fechar ou modificar o Editor/checkout usados para desenvolvimento.
Compila o SHA que disparou a execução; alterações locais não commitadas não entram.

1. Executa os testes Python; no perfil full também executa a suíte online Unity.
2. Gera Linux Dedicated Server release e cliente Windows.
3. Publica artefatos Windows no GitHub Actions, identificados pelo SHA do commit.
4. Envia o release Linux, hashes e o supervisor correspondente para staging na VM.
5. Ativa a versão validada sem aguardar salas vazias; as partidas atuais são desconectadas.
6. Testa boot/KCP interno, verifica manifesto e ausência dos helpers Development,
   publica e confere health/protocolo. Conserva os três últimos rollbacks criados
   pelo CI; backups manuais com outros nomes ficam preservados.

Não há dois deploys desse workflow em paralelo. Falha em testes/build impede
publicação; falha na ativação restaura binário e supervisor anteriores. Os logs
das salas ficam fora da pasta substituída. Um commit posterior não altera os
artefatos de um commit anterior.

## Artefatos para a equipe

No GitHub, abra Actions → Online release v0.5.0 → execução → Artifacts:

- `SB6-Windows-<data-hora>`: extrair tudo, abrir a pasta Super Bomberman 6 v<versão> e executar Super Bomberman 6.exe.
- `SB6-Validation-<data-hora>`: relatórios de testes, logs de compilação e publicação,
  manifesto. O pacote Linux é enviado somente à VM. Retenção configurada em 14 dias.

O servidor Windows é um player release iniciado em headless para testes locais;
a produção usa o subtarget Linux Dedicated Server. A publicação automática não
cria tags ou GitHub Releases: "release" aqui é o build sem Development/debug.

Documentação oficial usada na configuração:
[runners próprios](https://docs.github.com/en/actions/how-tos/manage-runners/self-hosted-runners/add-runners)
e [download de artefatos](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/download-workflow-artifacts).


## Validação desta integração

- 54 testes Unity passaram, inclusive na execução com save vazio e isolado.
- Cinco testes do supervisor e quatro testes de ativação CI passaram.
- Dois clientes Development completos, sem render, passaram pelos fluxos Normal
  e Boss Rush. Normal continuou o segundo slot Hard do dono através do mapa;
  Boss Rush escolheu HARD no menu nativo e iniciou Stage_1-6 com dois jogadores.
- Nos dois casos, o save foi gravado no arquivo isolado do dono, o convidado não
  recebeu essa progressão no seu arquivo, e a saída do convidado levou ambos
  à TitleScreen desconectados. Nenhum erro ou aviso de servidor foi registrado.
- Artefatos locais: `Build/Validation/OwnerFlowNormalR2`, `OwnerFlowBossR1` e
  `OwnerSaveFlowSandboxTests.xml`. Testes batch usam `SB6_SAVE_DIRECTORY` por
  processo, evitando os arquivos pessoais. A configuração de dificuldade Boss
  Rush também não grava PlayerPrefs quando está nesse sandbox.

Para repetir, gerar Tools → Super Bomberman 6 → Online → Build Performance Test
Player e usar nomes de saída novos:

```powershell
python Tools/RoomDirectory/smoke_owner_flow.py --binary Build/ServerBenchmark/Windows/SB6.exe --mode NormalGame --output Build/Validation/OwnerNormalNovo
python Tools/RoomDirectory/smoke_owner_flow.py --binary Build/ServerBenchmark/Windows/SB6.exe --mode BossRush --output Build/Validation/OwnerBossNovo
```

Para jogar no público, distribua artefatos de uma execução cujo deploy terminou
com sucesso. Artefatos de uma compilação cujo deploy falhou podem ser usados nos
servidores locais correspondentes, mas não demonstram compatibilidade com o
release que permaneceu na VM. A inspeção gráfica, controles humanos e campanha
completa até o final continuam sendo validações manuais.


## Preparação de checkout limpo no Windows

O workflow habilita `git config --global core.longpaths true` na conta do runner
antes do checkout, necessário pelos caminhos longos do pacote Mirror embutido.
A primeira execução revelou também dois metadados inválidos já existentes:
`BirdRobotBlue 1.prefab.meta` continha somente bytes NUL e não tinha GUID
recuperável no AssetDatabase; recebeu metadados válidos e GUID próprio.
`SnowBall.mp3.meta` terminava sem a linha final esperada pelo parser Unity;
o terminador foi corrigido preservando seu GUID e os parâmetros de áudio.
Os arquivos de prefab/áudio não foram removidos ou substituídos.


O runner conserva `Library/`, `Build/LinuxServer/` e `Build/OnlineClient/Windows/`
entre execuções para reaproveitar importação e builds incrementais.
Antes do checkout, remove arquivos não versionados e saídas antigas da sua cópia
isolada; o checkout força os arquivos versionados para o commit solicitado.
Isso evita reimportar todos os assets em cada correção e não conserva código
extra em Assets. O caminho é verificado contra o workspace do runner antes da
limpeza. Os painéis nativos mantêm os rebuilds de layout no servidor e deixam
as atualizações gráficas de Canvas para os clientes, evitando pedir shaders
removidos do Linux Dedicated Server.


## Iteração rápida em v0.5.0

O push usa o perfil quick: compila servidor Linux e cliente Windows, executa
os testes Python e preserva as verificações de integridade e o preflight Linux.
O servidor Windows continua disponível pelo menu do Editor para testes locais,
mas não faz parte da publicação. workflow_dispatch oferece full para também
executar OnlineRoomEditModeTests no Unity. O perfil rápido não executa esses
testes; uma compilação bem-sucedida não comprova comportamento em jogo.
Este workflow continua limitado a v0.5.0; não publica automaticamente main.

Library, Build/LinuxServer e Build/OnlineClient/Windows ficam no checkout
isolado do runner para reaproveitamento incremental. O empacotamento Linux usa
gzip nível 1 e o artefato Windows usa compressão nível 1. Os comandos
registram duração, e o log Unity separa os tempos do servidor e do cliente.

A ativação não espera salas vazias. Depois de validar a nova versão, para o
serviço com KillMode=control-group, desconecta as salas e inicia a nova versão.
Falha anterior à ativação preserva a versão em execução; falha após a troca
aciona a restauração prevista no script.

O CI grava o SHA do commit em Assets/Resources/OnlineBuildIdentity.txt
(ignorado pelo Git) antes de importar o projeto no Unity. Cliente e servidor
recebem o mesmo identificador. A alocação de salas exige protocolo e build;
a autenticação Mirror exige também a versão do jogo. Dois builds 0.5.0 de
commits diferentes não podem jogar juntos. Builds manuais sem esse arquivo
usam local-development e não se conectam a uma release carimbada pelo CI.

IPs, portas e caminhos de instalação estão presentes no repositório; a chave
SSH usada para publicar permanece na conta Windows do runner. SB6_DEPLOY_SSH
permite configurar o destino por ambiente, mantendo o destino existente como
padrão. Isso não remove informações já existentes no histórico do Git.


## Lobby, distribuição e apresentação online

Os nomes dos artefatos usam yyyy-MM-dd_HH-mm-ss no fuso America/Cuiaba.
O SHA continua no build-info.json e na autenticação, para garantir compatibilidade.
O ZIP Windows contém uma pasta Super Bomberman 6 com os arquivos do jogo,
incluindo Super Bomberman 6.exe. Executáveis antigos do cache são excluídos da cópia.

No lobby, cima/baixo selecionam uma linha, esquerda/direita trocam o modo ou a
visibilidade. Salas privadas usam seis dígitos: esquerda/direita selecionam o
dígito, cima/baixo alteram o valor, A confirma e B cancela. O servidor valida a
senha mesmo em conexões diretas; a listagem expõe somente requiresPassword,
sem senha ou hash. O processo recebe um verificador com salt via ambiente.
Tentativas incorretas são limitadas por endereço. Sair da sala volta à listagem;
voltar da listagem abre TitleScreen.

A música intro/loop é temporizada no dispositivo de áudio do cliente. O servidor
headless não usa AudioSource.isPlaying para antecipar a troca do loop. Reenvios
do mesmo estado musical não reiniciam o áudio.

A animação do jogador replica offsets verticais e é apresentada na mesma linha
do tempo da posição interpolada. A proteção silenciosa de montar/desmontar é
replicada separadamente da proteção com blink. Esses ajustes ainda exigem
validação visual entre peers; compilação não comprova fluidez ou timing.

Para diagnosticar movimento, abrir Start-Online-Diagnostics.cmd na pasta do jogo.
Após jogar, enviar OnlineMotion.log, criado nessa mesma pasta. O parâmetro
-online-motion-logs registra RTT, buffers, posição e animação uma vez por segundo,
sem registrar senhas.

Animações de atores do co-op enviam a sequência e os tempos de cada frame uma vez por configuração. O cliente reproduz a fase entre snapshots, incluindo ping-pong, frames com duração própria e congelamento. Posições e animações usam a linha de apresentação do Mirror; bombas mantêm seu NetworkTransform e recebem a fase visual, enquanto explosões do Battle aguardam essa mesma linha antes de aparecer.


O lobby pede um nome de 1 a 16 caracteres antes de criar ou entrar em uma sala. Teclado permite digitar e apagar; controles e mobile usam as setas para escolher posição e letra. O servidor normaliza os nomes e reserva cada um durante a autenticação, rejeitando vazios, caracteres inválidos e duplicados sem distinguir maiúsculas/minúsculas. O nome aparece na lista de jogadores e, durante a partida, acima da cabeça em branco com contorno cinza, ambos com alpha de 60%.

O ZIP inclui GameUpdater.exe, compilado com o .NET Framework do Windows. Na primeira vez, baixe e extraia o cliente manualmente; depois, com o jogo fechado, execute o atualizador. Ele consulta a pré-release online-v0.5.0, baixa o ZIP que corresponde ao último servidor publicado com sucesso, valida SHA-256 e o commit, guarda backup e desfaz as alterações se a cópia falhar. Só remove arquivos antigos presentes no manifesto do pacote anterior; arquivos pessoais não listados são preservados. O updater não contém token e não exige login no GitHub. A publicação usa o GITHUB_TOKEN somente no runner, com permissão contents:write; os artefatos do Actions continuam disponíveis como alternativa. Falhas no upload não alteram o ponteiro público para o último cliente.

Inputs de menus e gameplay são enviados também nas mudanças de direção/estado, com heartbeat de 60 Hz. Snapshots de menu são capturados após Update, e mudanças de pause são enviadas imediatamente após a lógica nativa. O servidor continua validando e executando ações. A interpolação física extra de bombas fica desligada no cliente, mantendo o NetworkTransform como responsável pela apresentação de chutes, socos, arremessos e transporte. Inimigos mantêm suas durações e offsets por frame: CrazyCup/Fooler usam sequências de 2 segundos e Springer usa 1 segundo, sem impor o intervalo do RedRobot.

O botão Edit Name substitui Refresh Rooms; a lista continua atualizando automaticamente. O nome salvo aparece no topo, aceita até 16 caracteres e só é editado pela opção dedicada. A validação de build consulta /health e oferece Run Game Updater, iniciando GameUpdater.exe e aguardando o jogo fechar antes da atualização. O estado de personagens usa o catálogo dinâmico e um int completo na replicação, preservando IDs gerados que excedem um byte. Discord identifica Online Lobby e diferencia busca de salas e espera por jogadores.

Validação desta correção: GeneratedOnlineCharacterIdsSurviveSelectionAndReplication passou no Unity EditMode (1 teste, 0 falhas), além das 22 verificações Python do pipeline/updater e das compilações C# e Unity. A apresentação visual do lobby e o Discord precisam de conferência no cliente gráfico.

## Menus online: envio incremental

O servidor verifica mudanças a 60 Hz nos menus, mas envia apenas os campos alterados, por conexão. Campos nulos preservam o estado anterior e textos vazios limpam a tela. Cada participante recebe um snapshot completo ao entrar ou trocar de cena; sem alterações, recebe apenas um heartbeat por segundo. Configurações são reenviadas junto de alterações do progresso para preservar a cópia temporária do save.

Clientes reutilizam o estado já interpretado do Battle Mode e evitam reaplicar estados idênticos na seleção de skins e Save File Menu. Os painéis do Battle Mode deixam de ser desativados e reativados a cada atualização. Sons, cursores e fades continuam associados às mudanças do servidor.

Validação local: compilação C# e compilação Unity concluídas; 17 casos direcionados de envio incremental e compatibilidade aprovados no Edit Mode; 15 testes do CI e 7 do diretório de salas aprovados. Desempenho no computador do participante e navegação com dois clientes ainda dependem do teste após a publicação.

## Atualizador: progresso e idioma

GameUpdater.exe mostra progresso independente de0a100% e tempo restante estimado por etapa: consulta, download, verificação SHA-256, extração e instalação. O download também mostra a velocidade média emB/s, KiB/s, MiB/s ou GiB/s. O relógio da estimativa reinicia em cada etapa; sem tamanho conhecido ou dados suficientes, informa que está calculando. Extração e instalação atualizam o progresso durante a cópia de arquivos grandes.100% só aparece após concluir com sucesso a etapa, incluindo flush, integridade e validações aplicáveis; download incompleto, pacote inválido ou instalação com rollback não são anunciados como concluídos.

Ao iniciar pelo lobby, o jogo passa --language com o idioma selecionado; o processo auxiliar conserva esse argumento. Ao abrir diretamente, o atualizador lê language no SaveData/save.dat local (ou em SB6_SAVE_DIRECTORY). Inglês, japonês, espanhol e português são suportados. Save ausente ou inválido usa inglês.

O lobby exige uma resposta /health compatível antes de listar, criar ou entrar em salas. Detectada uma identidade de build ou protocolo incorreto, encerra as consultas, limpa a lista e bloqueia essas ações durante a sessão, exibindo a orientação para executar GameUpdater.exe. Retornar ao lobby não desfaz essa rejeição.

Validação: compilação C# e Unity aprovadas; atualizador compilado com avisos tratados como erros; 17 testes das ferramentas CI (incluindo 8 do atualizador) e 2 casos Edit Mode de bloqueio por protocolo/build aprovados. A apresentação visual no cliente e o download da publicação real ainda exigem validação manual.


## Homologação rápida e diagnóstico de deploy

O push normal continua com `quick` + `both`: gera cliente Windows e servidor Linux
com o mesmo protocolo e identidade de commit. Para testar sem esperar pelo cliente:

- No Actions, abra **Online release v0.5.0 > Run workflow**, selecione a branch
  **v0.5.0**, `target=server` e `profile=quick`.
- Alternativamente, inclua **[server-only]** na mensagem do commit enviado para
  v0.5.0. Esse push compila e publica apenas o servidor. Em disparo manual,
  a escolha `target` tem prioridade sobre a mensagem do commit.
- Teste pelo Unity Editor **no mesmo commit**; o Editor já atualiza a identidade
  ao entrar em Play Mode. O modo server não altera o atualizador Windows.
  Clientes antigos continuam exigindo o build correspondente e podem ser
  rejeitados após esse deploy. Para disponibilizar um cliente compatível aos
  outros jogadores, execute `both`.

O modo server não compila Windows, não gera atualizador, pasta de distribuição
ou ZIP de cliente, nem faz seus uploads. Abre o Unity diretamente em Linux Server
para evitar uma importação Windows antes de trocar de plataforma. Não muda para
Development Build e mantém o preflight de boot/KCP, hashes e rollback. Na execução
inspecionada, o cliente Windows sozinho levou 193 segundos; esse trabalho é
eliminado no modo server. O ganho real varia com o cache e a alteração.

O alvo both ativa o servidor antes dos uploads do cliente. O artefato Actions
reaproveita o ZIP do atualizador com compressão externa zero; ao baixar o artefato,
extraia também o ZIP SB6-Windows que ele contém. Isso evita comprimir novamente
centenas de arquivos já empacotados. Alterações somente em Markdown não disparam
build. `full` continua disponível para executar os testes Unity além dos testes
Python dos dois perfis.

A verificação inicial valida protocolo jogo/supervisor e acesso SSH antes de abrir
Unity. SSH usa `-n -T`, stdin nulo, BatchMode, host conhecido e keepalive. Cada
comando tem deadline total: preparação 40s, cada upload até 300s e ativação até 480s.
O keepalive detecta uma sessão sem resposta, além do ConnectTimeout de 10s.
Não há repetição automática de ativação, pois uma perda de conexão pode deixar a
transação ainda em execução no servidor. O helper remoto tem limite de 360s e
operações de serviço limitadas a 35s. Os processos Unity têm limite de 30 minutos.

Os logs mostram duração dos comandos e progresso a cada 10 segundos. Transferências
e ativação também gravam relatórios em Build/CI; a ativação remota roda Python sem
buffer para mostrar extração, smoke test, parada, troca e retomada do serviço.
O resumo do Actions distingue servidor publicado de passos posteriores de upload.
A fila permanece serializada para não interromper uma troca de versão no meio.
Execuções antigas #23/#24 foram canceladas durante a correção; nenhuma delas
havia iniciado a transferência do servidor.


### Editor debug compatibility

Play Mode checks the deployed wire protocol and uses the directory build identity
for allocation/authentication when the protocol matches. The local checkout identity
remains in diagnostics. A warning identifies local versus deployed commits. This
Editor-only path permits testing local changes; gameplay must remain compatible
with the authoritative server. It cannot bridge different wire protocols.

During deployment, the Editor polls again instead of permanently latching the
mismatch. It shows a deployment message and hides the executable updater button.
Release players retain exact build matching and the updater workflow.


## Canal privado de homologação em sb6.kyvora.dev

A build de homologação usa `https://sb6.kyvora.dev` para o diretório de salas.
O servidor continua anunciando o endereço público KCP para a conexão UDP.
Testadores recebem um pacote pronto. O jogo consulta o manifesto pelo HTTPS
da VPS, e mantém o fluxo existente de confirmar a instalação no menu.

O arquivo indicado por `SB6_HML_CHANNEL_FILE` permanece fora do Git e contém
o endereço completo do canal privado que a VPS disponibiliza aos pacotes de
HML. Quem repassar um pacote também repassa o acesso a esse canal. Nunca
publicar esses pacotes pela rotina de release pública.

Em checkout isolado e limpo, com o canal configurado, usar
`python Tools/Ci/release.py preflight` e `python Tools/Ci/release.py build`
com `SB6_RELEASE_PROFILE=full`. Depois, `python Tools/Ci/publish_hml.py`
confere o repositório privado, os hashes, o servidor ativo e a entrada de dois
clientes reais Windows antes de trocar o manifesto HTTPS. Esse teste de
publicação cobre autenticação e lobby, sem substituir playtests de partida.
Os pacotes permanecem disponíveis nas releases privadas para o mantenedor.

O push de MauricioSuporte na branch `v0.5.0` agora aciona o workflow
`private-hml.yml`. O runner Windows roda o perfil completo, verifica a
assinatura Android da primeira HML e só avança o canal após confirmar a
VPS e dois clientes reais. Os pacotes ficam nas Releases do repositório
privado. O workflow publica apenas relatórios de validação como artefatos
do Actions do repositório de código.

O runner usa sua autenticação GitHub local, seu acesso SSH administrativo
à VPS e o arquivo `.sb6-actions-runner/hml-channel.txt` no perfil do
usuário. A chave de assinatura Android de HML fica no perfil do runner e
o certificado é conferido antes de publicar, para permitir atualização
por cima das instalações de HML existentes.
