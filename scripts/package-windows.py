"""Assemble the Windows app and, on Windows, its per-user installer.

Layout next to Router.exe (see Platforms/Windows/src/Router.Windows/EngineLayout.cs):
  Runtime/python.exe   pinned python-build-standalone CPython
  Engine/              Backend, cpyvpn and ocproxy.exe
  Licenses/

Usage: python package-windows.py OCPROXY_EXE OUT_DIR [--installer]
"""
import hashlib
import json
import os
import shutil
import subprocess
import sys
import tarfile
import tempfile
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
TP = ROOT / 'ThirdParty'
CACHE = ROOT / '.build/deps'
RUNTIME_URL = ('https://github.com/astral-sh/python-build-standalone/releases/download/20261026/'
               'cpython-3.13.18%2B20261026-x86_64-pc-windows-msvc-install_only.tar.gz')
RUNTIME_SHA = 'ebe90cc1dce2dd2d7afa1f0aa9b6c269c7c0174aeabdc6a801381602b7283424'
APP = ROOT / 'Platforms/Windows/src/Router.App/Router.App.csproj'
ISS = ROOT / 'Platforms/Windows/installer/Router.iss'
SKIP_STDLIB = {'test', 'tests', 'ensurepip', 'idlelib', 'site-packages', 'tkinter', 'turtledemo',
               '__pycache__', '_pyrepl', 'venv', 'lib2to3', 'pydoc_data'}
# macOS-only parts of the engine: the selective TUN controller and its route helper.
# Only the address parser of «Доступы» is kept from Selective.
SKIP_ENGINE = ('__pycache__', 'Selective')
SELECTIVE = ('analyze.py', 'domain_map.py', 'helper_client.py')


def check(path, expected):
    if hashlib.sha256(path.read_bytes()).hexdigest() != expected:
        raise RuntimeError('Hash mismatch: ' + path.name)


def version():
    text = (ROOT / 'Platforms/Windows/src/Directory.Build.props').read_text()
    return text.split('<Version>', 1)[1].split('</Version>', 1)[0].strip()


def runtime(dest):
    archive = CACHE / 'runtime-windows-x64.tar.gz'
    if not archive.exists():
        CACHE.mkdir(parents=True, exist_ok=True)
        urllib.request.urlretrieve(RUNTIME_URL, archive)
    check(archive, RUNTIME_SHA)
    with tempfile.TemporaryDirectory() as tmp:
        with tarfile.open(archive) as tar:
            tar.extractall(tmp, filter='data')
        source = Path(tmp) / 'python'
        for path in source.rglob('*'):
            relative = path.relative_to(source)
            if path.is_dir() or relative.parts[0] in ('include', 'libs', 'Scripts', 'tcl'):
                continue
            if relative.parts[0] == 'Lib' and any(part in SKIP_STDLIB for part in relative.parts):
                continue
            if relative.parts[0] == 'DLLs' and relative.name.startswith(('_tkinter', 'tcl', 'tk')):
                continue
            target = dest / relative
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(path, target)
    if not (dest / 'python.exe').is_file():
        raise RuntimeError('python.exe missing from the runtime')


def publish(dest):
    subprocess.run(['dotnet', 'publish', str(APP), '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
                    '-p:PublishSingleFile=false', '-p:DebugType=none', '-o', str(dest)], check=True)


def engine(dest, ocproxy):
    shutil.copytree(ROOT / 'Backend', dest, ignore=shutil.ignore_patterns(*SKIP_ENGINE))
    (dest / 'Selective').mkdir()
    for name in SELECTIVE:
        shutil.copy2(ROOT / 'Backend/Selective' / name, dest / 'Selective' / name)
    shutil.copytree(TP / 'cpyvpn', dest / 'cpyvpn', ignore=shutil.ignore_patterns('__pycache__'))
    shutil.copy2(ocproxy, dest / 'ocproxy.exe')
    # As in every macOS release (scripts/prepare-connection-resilience.py): one TLS control
    # channel per sign-in and a second TCP dial within 10 s. Without it each gateway request
    # opens a new connection.
    (dest.parent / 'ConnectionResilience.json').write_text(json.dumps(
        {'schema': 1, 'variant': 'resilience.1', 'maxTcpDials': 2, 'tcpBudgetSeconds': 10,
         'discoveryBudgetSeconds': 12, 'requestReplay': False}), encoding='utf-8')


def installer(stage, out):
    compiler = shutil.which('iscc') or next((str(p) for p in (
        Path(os.environ.get('ProgramFiles(x86)', r'C:\Program Files (x86)')) / 'Inno Setup 6/ISCC.exe',
        Path(os.environ.get('ProgramFiles', r'C:\Program Files')) / 'Inno Setup 6/ISCC.exe') if p.is_file()), None)
    if not compiler:
        raise RuntimeError('Inno Setup 6 (ISCC.exe) not found')
    subprocess.run([compiler, '/Qp', f'/DSourceDir={stage}', f'/DAppVersion={version()}', f'/O{out}', str(ISS)], check=True)


def main():
    if len(sys.argv) not in (3, 4) or (len(sys.argv) == 4 and sys.argv[3] != '--installer'):
        raise SystemExit(__doc__)
    ocproxy, out = Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve()
    if ocproxy.read_bytes()[:2] != b'MZ':
        raise SystemExit('OCPROXY_EXE is not a Windows executable')
    stage = out / 'Corporate VPN Router'
    if stage.exists():
        shutil.rmtree(stage)
    publish(stage)
    engine(stage / 'Engine', ocproxy)
    runtime(stage / 'Runtime')
    shutil.copytree(TP / 'licenses', stage / 'Licenses')
    if len(sys.argv) == 4:
        installer(stage, out)
    print(stage)


if __name__ == '__main__':
    main()
