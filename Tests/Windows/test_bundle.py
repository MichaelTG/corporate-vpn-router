"""Checks a packaged Windows app on a clean Windows machine (CI).

Usage: python test_bundle.py "path\\to\\Corporate VPN Router"
The engine must start from the bundled runtime, refuse without the Check Point
client instead of weakening the gateway check, and Router.exe must stay up.
"""
import json
import os
import subprocess
import sys
import tempfile
import time
from pathlib import Path


def main():
    app = Path(sys.argv[1])
    python = app / 'Runtime/python.exe'
    session = app / 'Engine/session.py'
    for path in (app / 'Router.exe', python, session, app / 'Engine/ocproxy.exe', app / 'Engine/cpyvpn/client.py'):
        assert path.is_file(), path

    # The same minimal environment PythonEngineLauncher gives the engine.
    data = Path(tempfile.mkdtemp())
    env = {key: os.environ[key] for key in ('SYSTEMROOT', 'WINDIR', 'SYSTEMDRIVE', 'USERPROFILE', 'USERNAME', 'TEMP', 'TMP', 'APPDATA') if key in os.environ}
    env.update(LOCALAPPDATA=str(data), PATH=os.path.join(os.environ['SYSTEMROOT'], 'System32'))
    probe = subprocess.run([str(python), '-I', '-B', '-c',
                            'import ssl, asyncio, ctypes, winreg, sqlite3; print(ssl.OPENSSL_VERSION)'],
                           capture_output=True, text=True, env=env, timeout=60)
    assert probe.returncode == 0, probe.stderr
    print('runtime:', probe.stdout.strip())

    def engine():
        result = subprocess.run([str(python), '-I', '-B', '-u', str(session)], stdin=subprocess.DEVNULL,
                                capture_output=True, text=True, env=env, timeout=120)
        lines = [json.loads(line) for line in result.stdout.splitlines() if line.startswith('{')]
        failed = [line for line in lines if line.get('stage') == 'failed']
        assert failed, (result.stdout, result.stderr)
        return failed[-1]['code']

    assert engine() == 'INVALID_DOMAINS'
    folder = data / 'Corporate VPN Router'
    folder.mkdir(parents=True, exist_ok=True)
    (folder / 'work-sites.json').write_text(json.dumps(
        {'version': 1, 'sites': [{'domain': 'corp.example', 'scope': 'tree'}], 'beforeLogin': [], 'ports': [443]}))
    code = engine()
    assert code == 'OFFICIAL_CLIENT_MISSING', code
    print('engine refuses without Check Point:', code)

    report = data / 'checkpoint.json'
    result = subprocess.run([str(python), '-I', '-B', str(app / 'Engine/checkpoint_windows_diagnostic.py'), str(report)],
                            capture_output=True, text=True, env=env, timeout=180)
    assert result.returncode == 0, result.stderr
    found = json.loads(report.read_text(encoding='utf-8'))
    assert found['official'] == {'trac': 'OFFICIAL_CLIENT_MISSING'}, found['official']
    assert found['installs'] == [] and 'accepted_cn' in found, found
    print('Check Point report on a clean machine:', found['official'])

    process = subprocess.Popen([str(app / 'Router.exe')])
    try:
        time.sleep(10)
        assert process.poll() is None, 'Router.exe exited with %s' % process.returncode
        print('Router.exe stays up')
    finally:
        process.kill()
        process.wait()


if __name__ == '__main__':
    main()
