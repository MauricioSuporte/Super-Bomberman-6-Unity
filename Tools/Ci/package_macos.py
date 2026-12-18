"""Zip the macOS .app with Unix permissions plus a one-click launcher for testers.

Usage: python Tools/Ci/package_macos.py "<app>" <output.zip> <commit>
"""
import os, sys, zipfile, stat
from pathlib import Path
app = Path(sys.argv[1]); out = Path(sys.argv[2]); commit = sys.argv[3]
root = 'Super Bomberman 6 (macOS teste)'
launcher = '''#!/bin/bash
# Prepara e abre o Super Bomberman 6 (build de teste, sem assinatura Apple).
cd "$(dirname "$0")"
APP="Super Bomberman 6.app"
echo "Preparando $APP ..."
xattr -cr "$APP" 2>/dev/null
chmod +x "$APP"/Contents/MacOS/*
codesign --force --deep --sign - "$APP" >/dev/null 2>&1 || echo "Aviso: codesign falhou (instale as Command Line Tools: xcode-select --install)"
open "$APP"
'''
readme = f'''Super Bomberman 6 - build de teste para macOS
Commit: {commit}

COMO ABRIR (só na primeira vez):
1. Descompacte o zip (duplo clique) e entre na pasta "{root}".
2. Clique com o botão DIREITO em "Abrir Super Bomberman 6.command" e escolha "Abrir".
   Na janela de aviso, clique em "Abrir" de novo.
   (No macOS 15 ou mais novo, se só aparecer "Concluído": vá em Ajustes do Sistema >
   Privacidade e Segurança, role até o fim e clique em "Abrir Mesmo Assim".)
3. O script libera e abre o jogo. Nas próximas vezes, abra direto o "Super Bomberman 6.app".

Se preferir o Terminal, rode dentro da pasta:
  xattr -cr "Super Bomberman 6.app" && codesign --force --deep --sign - "Super Bomberman 6.app" && open "Super Bomberman 6.app"

Requer macOS 12 (Monterey) ou mais novo; Intel ou Apple Silicon. Em macOS 10.13-11 não abre (mínimo do Unity 6.7). Build de teste: não tem assinatura nem notarização da Apple.
'''
def add(z, name, data=None, path=None, mode=0o644):
    info = zipfile.ZipInfo(f'{root}/{name}')
    info.create_system = 3
    info.external_attr = (stat.S_IFREG | mode) << 16
    info.compress_type = zipfile.ZIP_DEFLATED
    z.writestr(info, data if data is not None else path.read_bytes())
with zipfile.ZipFile(out, 'w', compresslevel=6) as z:
    add(z, 'Abrir Super Bomberman 6.command', launcher.encode(), mode=0o755)
    add(z, 'LEIA-ME.txt', readme.replace('\n', '\r\n').encode('utf-8'))
    for f in sorted(app.rglob('*')):
        if f.is_file():
            rel = f.relative_to(app.parent).as_posix()
            exe = '/Contents/MacOS/' in '/' + rel or f.suffix in ('.dylib', '.so', '.bundle')
            add(z, rel, path=f, mode=0o755 if exe else 0o644)
print(out, round(out.stat().st_size / 2**20), 'MB')
