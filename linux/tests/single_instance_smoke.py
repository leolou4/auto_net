"""Launch inside dbus-run-session + Xvfb with isolated XDG paths."""
import os
from pathlib import Path
import subprocess
import sys
import time
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

if '--worker' in sys.argv:
    from gyy_campusnet.gui import App, GLib
    class InstanceApp(App):
        calls = 0
        def finish_smoke(self):
            return False
        def do_command_line(self, command):
            result = super().do_command_line(command)
            self.calls += 1
            Path(os.environ['GYY_INSTANCE_MARKER']).write_text(str(self.calls))
            if self.calls == 2:
                GLib.timeout_add(100, lambda: self.exit_app() or False)
            return result
    raise SystemExit(InstanceApp(smoke=True).run([sys.argv[0]]))

marker = Path(os.environ['XDG_CONFIG_HOME']) / 'instance-count'
marker.parent.mkdir(parents=True, exist_ok=True); marker.unlink(missing_ok=True)
env = dict(os.environ, GYY_INSTANCE_MARKER=str(marker))
command = [sys.executable, __file__, '--worker']
primary = subprocess.Popen(command, env=env)
try:
    deadline = time.monotonic() + 5
    while not marker.exists() and time.monotonic() < deadline:
        time.sleep(0.05)
    assert marker.exists(), 'first process failed to initialize'
    subprocess.run(command, env=env, check=True, timeout=5)
    primary.wait(timeout=5)
    assert marker.read_text() == '2', 'second launch did not reach the first instance'
    print('PASS: second launch activates existing GTK instance')
finally:
    if primary.poll() is None:
        primary.terminate(); primary.wait(timeout=3)
