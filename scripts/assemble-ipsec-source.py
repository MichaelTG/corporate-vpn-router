"""Unpack the published IPsec bridge source archive and overlay the current bridge files.

    assemble-ipsec-source.py SOURCE_ZIP DEST

The archive (release v0.3.19-ipsec-test) holds the full snx-rs workspace with the
bridge in apps/cvr-ipsec, isakmp and every Cargo dependency vendored. Its SHA-256 is
checked against docs/releases/0.3.19.json. Files in ThirdParty/ipsec-bridge that
are newer than the archive replace their copies, and each difference is printed.
DEST/WORKSPACE receives the path of the Cargo workspace root.
"""
import difflib
import hashlib
import json
import shutil
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
BRIDGE = ROOT / 'ThirdParty/ipsec-bridge'


def main():
    if len(sys.argv) != 3:
        raise SystemExit(__doc__)
    archive, dest = Path(sys.argv[1]), Path(sys.argv[2])
    expected = json.loads((ROOT / 'docs/releases/0.3.19.json').read_text())['artifacts'][
        'Corporate-VPN-Router-0.3.19-IPsec-source.zip']['sha256']
    actual = hashlib.sha256(archive.read_bytes()).hexdigest()
    if actual != expected:
        raise SystemExit(f'Hash mismatch: {actual} != {expected}')
    shutil.rmtree(dest, ignore_errors=True)
    dest.mkdir(parents=True)
    with zipfile.ZipFile(archive) as source:
        for member in source.infolist():
            target = (dest / member.filename).resolve()
            if not target.is_relative_to(dest.resolve()):
                raise SystemExit('Unsafe path in archive: ' + member.filename)
        source.extractall(dest)
    roots = [path.parent for path in dest.rglob('Cargo.toml')
             if '[workspace]' in path.read_text(encoding='utf-8', errors='replace')
             and (path.parent / 'apps/cvr-ipsec').is_dir()]
    if len(roots) != 1:
        raise SystemExit(f'Expected one snx-rs workspace, found {roots}')
    workspace = roots[0]
    print('workspace:', workspace.relative_to(dest))
    print('top level:', sorted(item.name for item in workspace.iterdir()))

    app = workspace / 'apps/cvr-ipsec'
    overlays = {BRIDGE / 'Cargo.toml': app / 'Cargo.toml'}
    for path in (BRIDGE / 'src').rglob('*.rs'):
        overlays[path] = app / 'src' / path.relative_to(BRIDGE / 'src')
    marker = 'Corporate VPN Router packet transport'
    tuns = [path for path in workspace.rglob('tun.rs')
            if marker in path.read_text(encoding='utf-8', errors='replace')]
    print('packet transport file:', [str(path.relative_to(workspace)) for path in tuns])
    if len(tuns) == 1:
        overlays[BRIDGE / 'tun.rs'] = tuns[0]
    for ours, theirs in overlays.items():
        new = ours.read_text(encoding='utf-8').splitlines()
        old = theirs.read_text(encoding='utf-8').splitlines() if theirs.exists() else []
        if new != old:
            changed = sum(1 for line in difflib.unified_diff(old, new, lineterm='') if line[:1] in '+-')
            print(f'overlay {theirs.relative_to(workspace)}: {changed} changed lines')
            theirs.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(ours, theirs)
    (dest / 'WORKSPACE').write_text(str(workspace), encoding='utf-8')


if __name__ == '__main__':
    main()
