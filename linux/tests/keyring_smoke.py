"""Use only in an isolated D-Bus/XDG session, with a disposable keyring."""
import subprocess
import sys
import os
import tempfile
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from gyy_campusnet.platform import Secrets

if '--worker' not in sys.argv:
    with tempfile.TemporaryDirectory(prefix='gyy-keyring-') as folder:
        env = dict(os.environ)
        for key, name in (('XDG_RUNTIME_DIR', 'run'), ('XDG_DATA_HOME', 'data'), ('XDG_CONFIG_HOME', 'config')):
            directory = Path(folder) / name
            directory.mkdir(mode=0o700)
            env[key] = str(directory)
        result = subprocess.run(['dbus-run-session', '--', sys.executable, __file__, '--worker'], env=env, timeout=20)
        raise SystemExit(result.returncode)

# The test keyring password and test credential are synthetic and never used
# for campus authentication. The invoking script isolates XDG_DATA_HOME.
subprocess.run(['gnome-keyring-daemon', '--unlock'], input=b'gyy-disposable-test-keyring', check=True, stdout=subprocess.DEVNULL)
store = Secrets()
store.set('offline-test-account', 'offline-test-secret')
assert store.get('offline-test-account') == 'offline-test-secret'
store.set('offline-test-account', 'offline-test-updated')
assert store.get('offline-test-account') == 'offline-test-updated'
store.delete('offline-test-account')
assert store.get('offline-test-account') == ''
print('PASS: Secret Service save, read, replace and delete in disposable keyring')
