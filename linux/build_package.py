"""Build GYY Linux deb and source archive using an installed dpkg-deb."""
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import tarfile
import tempfile

ROOT = Path(__file__).resolve().parents[1]
VERSION = '0.1.9'
DIST = ROOT / 'dist'

def write(path, text, mode=0o644):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text, encoding='utf-8', newline='\n')
    path.chmod(mode)

def checksum(path):
    digest = hashlib.sha256(path.read_bytes()).hexdigest()
    path.with_name(path.name + '.sha256').write_text(digest + '  ' + path.name + '\n')

def main():
    DIST.mkdir(exist_ok=True)
    artifacts = ROOT / 'artifacts'; artifacts.mkdir(exist_ok=True)
    if not shutil.which('dpkg-deb'):
        raise SystemExit('Build this package on Linux with dpkg-deb installed.')
    # Stage on Linux's native filesystem; Windows-mounted paths cannot always
    # represent the Unix permission bits required by dpkg-deb.
    with tempfile.TemporaryDirectory(prefix='gyy-linux-') as temp:
        package = Path(temp)
        package.chmod(0o755)
        module = package / 'usr/share/gyy-campusnet/gyy_campusnet'
        module.mkdir(parents=True)
        for source in (ROOT / 'linux/gyy_campusnet').glob('*.py'):
            shutil.copyfile(source, module / source.name)
        write(package / 'usr/bin/gyy-campusnet', '#!/usr/bin/python3\nimport sys\nsys.path.insert(0, "/usr/share/gyy-campusnet")\nfrom gyy_campusnet.gui import main\nraise SystemExit(main())\n', 0o755)
        write(package / 'usr/share/applications/gyy-campusnet.desktop', '[Desktop Entry]\nType=Application\nName=高研院校园网自动登录助手\nComment=校园网自动认证与联网检查\nExec=gyy-campusnet\nIcon=gyy-campusnet\nTerminal=false\nCategories=Network;Utility;\nStartupNotify=true\n')
        icon = package / 'usr/share/icons/hicolor/256x256/apps/gyy-campusnet.png'
        icon.parent.mkdir(parents=True)
        # Preserve the provided asset. Desktop icon loaders rescale it as needed.
        shutil.copyfile(ROOT / 'app-icon.png', icon)
        doc = package / 'usr/share/doc/gyy-campusnet'; doc.mkdir(parents=True)
        shutil.copyfile(ROOT / 'linux/README.md', doc / 'README.md')
        shutil.copyfile(ROOT / 'docs/LOGGING.md', doc / 'WINDOWS-LOGGING.md')
        write(package / 'DEBIAN/control', f'Package: gyy-campusnet\nVersion: {VERSION}-1\nSection: net\nPriority: optional\nArchitecture: all\nMaintainer: GYY CampusNet Project\nDepends: python3 (>= 3.10), python3-gi, gir1.2-gtk-3.0, gir1.2-ayatanaappindicator3-0.1, python3-secretstorage\nRecommends: gnome-keyring, fonts-noto-cjk\nDescription: GYY campus network login desktop assistant\n GTK desktop client for the fixed GYY campus authentication portal.\n Includes direct connectivity checks, desktop autostart and private logs.\n')
        for path in package.rglob('*'):
            if path.is_dir():
                path.chmod(0o755)
            elif path.name != 'gyy-campusnet':
                path.chmod(0o644)
        deb = DIST / f'GYY-CampusNet-v{VERSION}-beta-linux.deb'
        subprocess.run(['dpkg-deb', '--build', '--root-owner-group', str(package), str(deb)], check=True)
    source_tar = DIST / f'GYY-CampusNet-v{VERSION}-beta-linux-source.tar.gz'
    prefix = f'GYY-CampusNet-v{VERSION}-beta-linux-source'
    with tarfile.open(source_tar, 'w:gz') as archive:
        for path in sorted((ROOT / 'linux').rglob('*')):
            if path.is_file() and '__pycache__' not in path.parts and path.suffix != '.pyc':
                archive.add(path, arcname=prefix + '/' + path.relative_to(ROOT).as_posix())
        for relative in ('tests/fixtures.tsv', 'app-icon.png', 'docs/LOGGING.md'):
            archive.add(ROOT / relative, arcname=prefix + '/' + relative)
    for result in (deb, source_tar):
        checksum(result); print(result)

if __name__ == '__main__':
    main()
