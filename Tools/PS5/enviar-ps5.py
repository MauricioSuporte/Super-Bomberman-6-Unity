"""Envia a pasta do Super Bomberman 6 para o PS5 por FTP.  Uso: python enviar-ps5.py IP_DO_PS5 [porta]
A pasta app/FAKE66006 fica ao lado deste arquivo.
Pode ser interrompido e repetido: arquivos que ja chegaram com o mesmo tamanho sao pulados.
Depois de trocar arquivos do app por outros do mesmo tamanho, use --tudo."""
import ftplib, os, posixpath, sys

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "app", "FAKE66006")
REMOTE = "/data/homebrew/FAKE66006"


def sizes(ftp, folder):
    lines, found = [], {}
    ftp.cwd(folder)
    ftp.retrlines("LIST", lines.append)
    for line in lines:
        part = line.split(None, 8)
        if len(part) == 9 and part[0].startswith("-"):
            found[part[8]] = int(part[4])
    return found


def main():
    args = [a for a in sys.argv[1:] if a != "--tudo"]
    everything = "--tudo" in sys.argv
    if not args:
        sys.exit(__doc__)
    ftp = ftplib.FTP(encoding="utf-8")
    ftp.connect(args[0], int(args[1]) if len(args) > 1 else 2121, timeout=30)
    ftp.login()
    # O ftpsrv mostra programas assinados ja abertos, com outro tamanho: desliga esse modo.
    try:
        if "enabled" in ftp.sendcmd("SELF"):
            ftp.sendcmd("SELF")
    except ftplib.error_perm:
        pass  # outro servidor FTP, sem esse modo
    ftp.voidcmd("TYPE I")
    total = sum(os.path.getsize(os.path.join(d, f)) for d, _, fs in os.walk(ROOT) for f in fs)
    done = 0
    try:
        ftp.mkd(posixpath.dirname(REMOTE))
    except ftplib.error_perm:
        pass  # ja existe
    for folder, folders, files in os.walk(ROOT):
        folders.sort()
        relative = os.path.relpath(folder, ROOT).replace("\\", "/")
        remote = REMOTE if relative == "." else posixpath.join(REMOTE, relative)
        try:
            ftp.mkd(remote)
        except ftplib.error_perm:
            pass  # ja existe; o cwd abaixo confirma
        have = sizes(ftp, remote)
        for name in sorted(files):
            path = os.path.join(folder, name)
            size = os.path.getsize(path)
            if everything or have.get(name) != size:
                with open(path, "rb") as stream:
                    ftp.storbinary("STOR " + name, stream, 1 << 20)
            # O PS5 recusa programas e modulos sem permissao de execucao.
            if name == "eboot.bin" or name.endswith((".prx", ".elf")):
                try:
                    ftp.sendcmd("SITE CHMOD 755 " + name)
                except ftplib.all_errors as error:
                    print("\nAVISO: sem permissao de execucao em", remote + "/" + name, error)
            done += size
            print(f"\r{done * 100 // total:3d}%  {done >> 20} de {total >> 20} MB", end="", flush=True)
        for name, size in sizes(ftp, remote).items():
            local = os.path.join(folder, name)
            if name in files and size != os.path.getsize(local):
                sys.exit(f"\nTamanho diferente no PS5: {remote}/{name}. Rode de novo.")
    ftp.quit()
    print("\nPronto. No PS5, rode o ShadowMountPlus para instalar o Super Bomberman 6.")


main()
