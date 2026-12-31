# Super Bomberman 6 no PS5 (homebrew)

App próprio (`FAKE66006`) que leva a versão Windows do jogo dentro de um runtime Wine + DXVK + RADV.
Funcionou em um PS5 real com firmware 14.10 em 2026-12-31. Esta pasta tem a receita completa; os
binários (runtime, jogo, payloads) não ficam no Git.

## Por que este caminho

- Não há ferramenta aberta que gere um jogo Unity nativo para PS5. O módulo oficial exige o SDK da Sony.
- O BlackBox é um programa nativo em C, então o método dele não serve para Unity. A instalação é a mesma:
  pasta em `/data/homebrew` registrada pelo ShadowMountPlus.
- [prospero-win](https://github.com/leolobato/prospero-win) (fork usado pelo
  [Playden](https://github.com/leolobato/playden-ps5)) roda jogos Windows de 64 bits com Direct3D 11. O
  suporte ao firmware 14.00-14.42 começou no Playden 0.14.0, com o kit de runtime 0.51.

## Como o app funciona

1. `eboot.bin` é o prospero-win compilado para um único programa, com `prospero-win-sb6.patch`.
2. `lapy.elf` é o auxiliar que libera o acesso a `/data`. Ele vale só para o título `FAKE66006`, vai para o
   `elfldr` (porta 9021) a cada abertura e precisa do ps5-payload-sdk `dfcd88c5` para o firmware 14.x.
3. Na primeira abertura, `pw_app_seed.c` copia o prefixo Windows limpo (cerca de 480 MB; 17 s no console)
   para `/data/super-bomberman-6/prefixes/sb6`. O marcador `.seeded` é gravado por último, então uma cópia
   interrompida recomeça e um prefixo completo, com os saves, nunca é trocado.
4. O perfil `sb6.profile` é regravado a cada abertura. Para mudar algo, editar o que está em `seed/` no app.

## Montar

Precisa de Docker, Python com Pillow e do `playden-kit-0.51.zip` (release v0.14.0 do Playden). `ART` é uma
pasta com `icon.png` e `background.png` (3840x2160). No Git Bash, usar `MSYS_NO_PATHCONV=1`.

```
docker build -t sb6-ps5 Tools/PS5
docker volume create sb6-ps5
docker run --rm -v sb6-ps5:/w -v REPO/Tools/PS5:/recipe:ro -v ART:/art:ro -v OUT:/out sb6-ps5 bash /recipe/build_title.sh
python Tools/PS5/assemble.py --kit playden-kit-0.51.zip --title OUT/title --game PASTA_DO_BUILD_WINDOWS --art ART --out DESTINO/app/FAKE66006
docker run --rm -v sb6-ps5:/w -v REPO/Tools/PS5:/recipe:ro -v DESTINO/app/FAKE66006:/app:ro sb6-ps5 bash /recipe/test_seed.sh
```

`build_title.sh` baixa as revisões exatas e é reproduzível. Resultado esperado (SHA-256):

- `eboot.bin` `79a84b947e6d72ebebd57ed25d2934b87c7ce9625f6b72857fbc182153ff57f6`
- `lapy.elf` `9899689eeda1238a014cc788b34a6a6ca5a526831ed412342600a8b4300d2beb`

## Instalar

1. No console: kstuff do firmware (14.x precisa do build 14xx), ShadowMountPlus, um servidor FTP e, por
   último, `elfldr`. O Payload Manager pode carregar todos.
2. No PC, copiar `enviar-ps5.py` para `DESTINO` e rodar `python enviar-ps5.py IP_DO_PS5`. São 2,8 GB; se
   cair, rodar de novo.
3. O ícone aparece sozinho. O ShadowMountPlus espera a pasta parar de mudar antes de registrar.

Para atualizar só o jogo, trocar a pasta `game/` e enviar com `--tudo`.

Logs: `/data/super-bomberman-6/logs/session-N.log`. Fechar o jogo: Options + Create por 3 segundos.

## Descobertas que custaram tempo

- **"Failed to initialize graphics" com DirectX 11:** `graphics = dxvk` não basta. O perfil precisa de
  `dll_overrides = d3d8,d3d9,d3d10core,d3d11,dxgi=n`; sem isso o Wine carrega o D3D11 dele, que não funciona
  no console. No log, `dxgi.dll ... builtin` indica o problema. `test_seed.sh` cobre essa linha.
- **Tamanho errado no FTP:** o `ftpsrv` mostra programas assinados já abertos, com outro tamanho e conteúdo.
  O comando `SELF` alterna esse modo. O script desliga antes de comparar.
- **Permissão:** `eboot.bin`, `.prx` e `.elf` precisam de `chmod 755`, senão o console recusa.
- **Maiúsculas:** `/data/homebrew` e `/data/Homebrew` são pastas diferentes.
- **Online:** o Wine no PS5 recusa buffers de socket grandes em vez de reduzir (visto em outro jogo Unity 6
  com Mirror). `kcp2k.Common.TrySetBufferSize` reduz o pedido pela metade até o sistema aceitar.
- **Build idêntico:** a ordem de link depende do idioma do sistema; usar `en_US.UTF-8`.

## Estado da validação

- Feito: título reconstruído do zero com hashes iguais; cópia da primeira abertura e perfil testados com
  ASan/UBSan; envio conferido arquivo por arquivo; o jogo abriu no console, confirmado pelo usuário.
- Correção do kcp2k: compilada a partir das fontes da v0.5.0 e testada fora do Unity com um servidor e dois
  clientes em loopback.
- **Pendente:** gate EditMode do Unity para essa correção; servidor dedicado com dois clientes reais;
  partida online, desempenho e sessão longa no PS5.

## Publicação

Não publicar um pacote feito com o build HML: ele leva o canal privado de atualização. Para uma loja,
montar com um build público e manter `LICENSES/` e `SOURCES/` no pacote. `FAKE66006` é um ID de homebrew.
