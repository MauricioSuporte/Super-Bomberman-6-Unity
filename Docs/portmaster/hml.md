# PortMaster no canal HML do SB6

## Instalação

Use o arquivo SB6-PortMaster-<commit>.zip da release privada correspondente ao servidor. Extraia na pasta de ports. O resultado deve ser Super Bomberman 6.sh e a pasta superbomberman6 lado a lado. Para migrar uma instalação de laboratório, saia do jogo, guarde uma cópia integral e mantenha game/data/external/SaveData, game/data/files e game/data/shared_prefs. Não reutilize as bibliotecas ou a pasta il2cpp de outra versão.

O pacote inclui o runtime ARM64 ua_host64 de wild1walker e sua licença MIT. A partir do Unity 6000.7 o APK não traz mais libmain.so; o empacotador inclui o carregador libmain.so do Unity 6000.6 (Tools/PortMaster/runtime, SHA-256 fixo), que o ua_host64 ainda usa para iniciar a libunity. O layout do pacote não mudou, então instalações existentes aceitam a atualização no jogo. Requer PortMaster, Bash, Python 3.9 ou posterior com zipfile, bibliotecas compatíveis com o runtime e acesso HTTPS ao canal HML. O launcher solicita 60 FPS e respeita a configuração de vídeo do jogador. Não altera o sistema operacional.

## Jogar e atualizar

O menu de título consulta o mesmo manifesto dos outros clientes. Escolha Atualizar jogo quando houver nova versão. A tela online também oferece o atualizador quando a versão não corresponde ao servidor. Aguarde o download e o reinício automático. Reserve espaço para o ZIP, a nova pasta do jogo e os saves. O ZIP e os binários contêm dados do canal privado e não devem ser publicados em artefatos públicos ou logs.

O jogo valida URL, commit e SHA-256, grava um marcador e fecha. O launcher confere novamente o SHA-256, extrai apenas arquivos conhecidos em uma pasta separada, copia os dados locais e mantém game.previous. O primeiro título carregado confirma a troca pela identidade do cliente. Se a inicialização for interrompida antes da confirmação, a próxima abertura recupera a versão anterior. Em caso de falha de instalação, consulte log.txt antes de abrir novamente. Os arquivos do launcher e o próprio runtime ficam fora da troca interna. Uma mudança de formato ou runtime exige nova instalação do ZIP completo.

## Publicação

A workflow private-hml.yml compila servidor, Windows, Android e o player do PortMaster no mesmo checkout. O cliente Linux saiu da HML por não ter testadores; continua disponível em `release.py linux` e no build local. Só o APK de PortMaster usa AndroidBlitType.Never. O empacotamento exige a identidade do servidor e o canal no APK, inclui as bibliotecas ARM64 e prepara o contêiner alinhado. publish_hml.py verifica os pacotes (e o Linux, se presente), o protocolo, o servidor ativo e o teste com dois clientes antes de avançar release.json. O servidor exige igualdade de versão, protocolo e identidade. Esse fluxo não publica no catálogo comunitário do PortMaster. As tags seguem `hml-AAAAMMDD-HHMMSS-<commit>` com o horário do build (UTC-4). Como todas apontam para o mesmo commit do repositório de distribuição, o GitHub ordena as releases pelo nome da tag, e a mais recente fica no topo.

A validação automatizada de dois clientes Windows não comprova entrada pelo portátil. Para validar o crossplay, abra uma sala no PC da mesma release, entre pelo portátil como segundo jogador e confira movimento, bombas, fim de rodada e retorno ao lobby. Repita com Android, incluindo reconexão. Para validar o atualizador de ponta a ponta, comece com uma versão do launcher compatível e ofereça uma segunda release pelo fluxo HML. Verifique o save e a identidade após o reinício.
