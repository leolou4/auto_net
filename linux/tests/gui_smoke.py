"""Run in an isolated XDG and D-Bus session; no real HTTP or secrets."""
import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from gyy_campusnet.core import Settings, Store, Outcome, State
from gyy_campusnet.gui import App, GLib

Store().save(Settings(user='offline-fixture', terms=True))

class BackgroundApp(App):
    def tray_available(self):
        return True

    def finish_smoke(self):
        try:
            assert not self.window.get_visible(), 'background should start hidden with a tray'
            self.reveal()
            assert self.user.get_visible(), 'opening tray settings must reveal child widgets'
            assert self.password.get_visible()
            self.toggle_pause()
            assert self.paused and self.stop_event.is_set()
            self.completed(Outcome(State.ONLINE, '已联网'), self.generation, True)
            assert '已联网' in self.status.get_text() and '已暂停' in self.status.get_text()
            print('PASS: background tray reveal, visible controls, pause cancellation, manual result while paused, no network')
        except Exception as error:
            self.failure = str(error)
        self.exit_app()
        return False

app = BackgroundApp(smoke=True)
app.run([sys.argv[0], '--background'])
if getattr(app, 'failure', ''):
    raise SystemExit(app.failure)
