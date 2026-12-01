"""Run with Xvfb and an isolated D-Bus/XDG session; never authenticate."""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from gyy_campusnet.gui import App
from gyy_campusnet.platform import autostart_path, set_autostart


class DesktopCompatibilityApp(App):
    def finish_smoke(self):
        try:
            assert self.tray is not None, 'Installed desktop indicator must create a tray'
            assert self.window.get_visible(), 'Manual launch must show the window'
            set_autostart(True)
            assert 'Exec=gyy-campusnet --background' in autostart_path().read_text()
            set_autostart(False)
            assert not autostart_path().exists()
            print('PASS: desktop indicator, visible window and autostart on Python ' + sys.version.split()[0])
        except Exception as error:
            self.failure = str(error)
        self.exit_app()
        return False


app = DesktopCompatibilityApp(smoke=True)
app.run([sys.argv[0]])
if getattr(app, 'failure', ''):
    raise SystemExit(app.failure)
