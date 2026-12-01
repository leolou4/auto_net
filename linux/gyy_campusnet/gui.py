"""GTK desktop frontend. All network work is confined to one worker at a time."""
import os
import shutil
import sys
import threading
import time
from dataclasses import replace
from pathlib import Path
import gi
gi.require_version('Gtk', '3.0')
from gi.repository import Gtk, Gio, GLib, Gdk
from . import VERSION
from .core import Client, Engine, Log, Settings, State, Store, trim_password
from .platform import Secrets, autostart_path, set_autostart, state_directory

NAME = '高研院校园网自动登录助手'

class App(Gtk.Application):
    def __init__(self, smoke=False, screenshot=None):
        super().__init__(application_id='cn.gyy.CampusNet' + ('.Smoke' if smoke else ''), flags=Gio.ApplicationFlags.HANDLES_COMMAND_LINE)
        self.add_main_option('background', 0, GLib.OptionFlags.NONE, GLib.OptionArg.NONE, 'Start in the tray when available', None)
        self.smoke = smoke; self.screenshot = screenshot
        self.window = None; self.tray = None; self.busy = False; self.paused = False
        self.stopping = False; self.next_check = 0; self.generation = 0
        self.stop_event = threading.Event(); self.memory_password = ''
        self.store = Store(); self.secrets = Secrets()
        self.log_path = state_directory() / 'activity.log'
        self.log = Log(self.log_path)
        self.engine = Engine(Client(log=self.log))
        self.settings = Settings(); self.load_error = False
        try:
            self.settings = self.store.load()
        except Exception as error:
            self.log.error('settings_load', error); self.load_error = True
        self.log.event('startup', version=VERSION, platform='linux', smoke=smoke, python=sys.version.split()[0])

    def do_command_line(self, command_line):
        background = command_line.get_options_dict().contains('background') or '--background' in command_line.get_arguments()
        if self.window is None:
            self.build_window()
            self.hold()
            GLib.timeout_add_seconds(1, self.tick)
            if self.smoke:
                GLib.timeout_add(700, self.finish_smoke)
        if not background or not self.tray_available() or not self.settings.user or not self.settings.remember or self.load_error:
            self.reveal()
        return 0

    def reveal(self, *_):
        self.window.show_all()
        self.window.present()

    def tray_available(self):
        if self.tray is None:
            return False
        try:
            bus = Gio.bus_get_sync(Gio.BusType.SESSION, None)
            result = bus.call_sync('org.freedesktop.DBus', '/org/freedesktop/DBus', 'org.freedesktop.DBus', 'NameHasOwner', GLib.Variant('(s)', ('org.kde.StatusNotifierWatcher',)), None, Gio.DBusCallFlags.NONE, 1000, None)
            return result.unpack()[0]
        except Exception:
            return False

    def build_window(self):
        self.window = Gtk.ApplicationWindow(application=self, title=NAME + ' · Linux')
        self.window.set_default_size(620, 530)
        self.window.set_resizable(False)
        self.window.set_position(Gtk.WindowPosition.CENTER)
        self.window.connect('delete-event', self.close_window)
        self.window.set_icon_name('network-wireless')
        provider = Gtk.CssProvider()
        provider.load_from_data(b'window {background:#f7f7f5;} .card {background:#ffffff;border-radius:12px;padding:16px;} .heading {font-size:23px;font-weight:bold;} .muted {color:#666666;} entry {padding:7px;} button {padding:7px 14px;} .primary {background:#252525;color:white;}')
        Gtk.StyleContext.add_provider_for_screen(Gdk.Screen.get_default(), provider, Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION)
        outer = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=15, margin=22)
        self.window.add(outer)
        heading = Gtk.Label(label=NAME, xalign=0); heading.get_style_context().add_class('heading'); outer.pack_start(heading, False, False, 0)
        version = Gtk.Label(label='Linux · v' + VERSION + ' Beta', xalign=0); version.get_style_context().add_class('muted'); outer.pack_start(version, False, False, 0)
        self.status = Gtk.Label(label='配置读取失败，请重新保存设置' if self.load_error else '等待首次检查', xalign=0)
        self.status.set_line_wrap(True); self.status.get_style_context().add_class('card'); outer.pack_start(self.status, False, False, 0)
        grid = Gtk.Grid(column_spacing=18, row_spacing=12); grid.get_style_context().add_class('card'); outer.pack_start(grid, False, False, 0)
        self.user = Gtk.Entry(text=self.settings.user); self.user.set_hexpand(True)
        self.password = Gtk.Entry(); self.password.set_visibility(False); self.password.set_placeholder_text('已保存到密钥环时，留空保持不变')
        self.remember = Gtk.CheckButton(label='使用系统密钥环记住密码'); self.remember.set_active(self.settings.remember)
        self.startup = Gtk.CheckButton(label='登录桌面后自动启动'); self.startup.set_active(autostart_path().exists())
        if not shutil.which('gyy-campusnet'):
            self.startup.set_sensitive(False)
            self.startup.set_tooltip_text('安装 deb 后可启用自启动')
        self.interval = Gtk.SpinButton.new_with_range(30, 1800, 30); self.interval.set_value(self.settings.interval)
        for row, (label, widget) in enumerate((('校园网账号', self.user), ('登录密码', self.password), ('检查间隔（秒）', self.interval))):
            grid.attach(Gtk.Label(label=label, xalign=0), 0, row, 1, 1); grid.attach(widget, 1, row, 1, 1)
        grid.attach(self.remember, 1, 3, 1, 1); grid.attach(self.startup, 1, 4, 1, 1)
        hint = Gtk.Label(label='密钥环不可用时，可取消“记住密码”，仅在本次运行中使用。', xalign=0); hint.set_line_wrap(True); hint.get_style_context().add_class('muted'); outer.pack_start(hint, False, False, 0)
        self.terms = Gtk.CheckButton(label='我已阅读并同意校园网认证页面的条款'); self.terms.set_active(self.settings.terms); outer.pack_start(self.terms, False, False, 0)
        row = Gtk.Box(spacing=8); outer.pack_start(row, False, False, 0)
        self.save_button = Gtk.Button(label='保存设置'); self.save_button.get_style_context().add_class('primary'); self.save_button.connect('clicked', self.save); row.pack_end(self.save_button, False, False, 0)
        for label, action in [('立即检查', lambda *_: self.check(True)), ('查看日志', self.show_log), ('使用说明', self.help)]:
            button = Gtk.Button(label=label); button.connect('clicked', action); row.pack_start(button, False, False, 0)
        bottom = Gtk.Box(spacing=8); outer.pack_start(bottom, False, False, 0)
        self.pause_button = Gtk.Button(label='暂停自动登录'); self.pause_button.connect('clicked', self.toggle_pause); bottom.pack_start(self.pause_button, False, False, 0)
        quit_button = Gtk.Button(label='退出程序'); quit_button.connect('clicked', self.exit_app); bottom.pack_end(quit_button, False, False, 0)
        self.tray_hint = Gtk.Label(xalign=0); self.tray_hint.set_line_wrap(True); self.tray_hint.get_style_context().add_class('muted'); outer.pack_start(self.tray_hint, False, False, 0)
        self.create_tray()
        self.update_tray_hint()

    def create_tray(self):
        try:
            try:
                gi.require_version('AyatanaAppIndicator3', '0.1')
                from gi.repository import AyatanaAppIndicator3 as Indicator
            except (ImportError, ValueError):
                # Ubuntu 20.04 provides the original AppIndicator binding.
                gi.require_version('AppIndicator3', '0.1')
                from gi.repository import AppIndicator3 as Indicator
            self.tray = Indicator.Indicator.new('gyy-campusnet', 'network-wireless', Indicator.IndicatorCategory.APPLICATION_STATUS)
            self.tray.set_status(Indicator.IndicatorStatus.ACTIVE)
            menu = Gtk.Menu()
            self.tray_status = Gtk.MenuItem(label='等待首次检查'); self.tray_status.set_sensitive(False); menu.append(self.tray_status)
            for label, action in [('打开设置', self.reveal), ('立即检查并登录', lambda *_: self.check(True)), ('暂停/恢复自动登录', self.toggle_pause), ('查看日志', self.show_log), ('退出', self.exit_app)]:
                item = Gtk.MenuItem(label=label); item.connect('activate', action); menu.append(item)
            menu.show_all(); self.tray.set_menu(menu)
        except (ImportError, ValueError):
            self.log.event('tray', available=False)

    def update_tray_hint(self):
        available = self.tray_available()
        self.tray_hint.set_text('关闭窗口后仍在托盘运行。' if available else '当前桌面未提供托盘：关闭窗口将退出程序。')
        if not available and not self.window.get_visible() and not self.stopping:
            self.window.show_all()
        return available

    def close_window(self, *_):
        if self.tray_available():
            self.window.hide()
        else:
            self.exit_app()
        return True

    def set_status(self, text, state=State.UNKNOWN):
        self.status.set_text(text)
        if self.tray:
            self.tray_status.set_label(text)
            self.tray.set_icon_full('network-transmit-receive' if state == State.ONLINE else 'network-error', text)

    def tick(self):
        if self.stopping:
            return False
        self.update_tray_hint()
        if not self.smoke and not self.paused and not self.busy and time.monotonic() >= self.next_check:
            self.check(False)
        return True

    def check(self, manual):
        if self.busy or self.stopping or self.smoke:
            return
        if not self.settings.user or not self.settings.terms:
            self.set_status('请先保存账号密码并同意校园网条款'); self.next_check = time.monotonic() + self.settings.interval; return
        self.busy = True; self.save_button.set_sensitive(False)
        self.stop_event = threading.Event(); generation = self.generation
        snapshot = replace(self.settings); memory = self.memory_password
        self.set_status('正在检查网络…')
        def work():
            provider = (lambda: self.secrets.get(snapshot.user)) if snapshot.remember else (lambda: memory)
            result = self.engine.check(snapshot, provider, manual, self.stop_event)
            GLib.idle_add(self.completed, result, generation, manual)
        threading.Thread(target=work, name='campusnet-check', daemon=True).start()

    def completed(self, result, generation, manual=False):
        self.busy = False
        if self.stopping:
            return False
        self.save_button.set_sensitive(True)
        if generation == self.generation:
            self.next_check = time.monotonic() + result.delay
            if not self.paused or manual:
                self.set_status(result.message + ' · ' + time.strftime('%H:%M:%S') + (' · 自动登录已暂停' if self.paused else ''), result.state)
        else:
            self.next_check = 0
        return False

    def toggle_pause(self, *_):
        self.paused = not self.paused; self.generation += 1
        self.stop_event.set(); self.next_check = 0
        self.pause_button.set_label('恢复自动登录' if self.paused else '暂停自动登录')
        self.set_status('已暂停自动登录' if self.paused else '自动登录已恢复')
        self.log.event('user_action', paused=self.paused)

    def message(self, text):
        dialog = Gtk.MessageDialog(transient_for=self.window, modal=True, message_type=Gtk.MessageType.INFO, buttons=Gtk.ButtonsType.OK, text=text)
        dialog.run(); dialog.destroy()

    def save(self, *_):
        if self.busy:
            return
        user = self.user.get_text(); password = self.password.get_text()
        remember = self.remember.get_active()
        if not user.strip() or len(user) > 95:
            self.message('请输入有效账号（最多95个字符）。'); return
        if not self.terms.get_active():
            self.message('请先阅读校园网认证页条款并勾选同意。'); return
        if password and not trim_password(password):
            self.message('密码不能仅包含空白字符。'); return
        try:
            if not password:
                if user != self.settings.user:
                    self.message('首次设置或更换账号时，请输入密码。'); return
                password = self.secrets.get(user) if self.settings.remember else self.memory_password
            if not password:
                self.message('请输入密码。'); return
            if remember:
                self.secrets.set(user, password)
            elif self.settings.remember and self.settings.user:
                try:
                    self.secrets.delete(self.settings.user)
                except Exception as error:
                    self.log.error('credentials_delete', error)
                    self.message('无法删除系统密钥环中的旧密码，请稍后在系统密码管理器中删除。此次将仅使用内存中的密码。')
            settings = Settings(user, self.interval.get_value_as_int(), True, remember)
            self.store.save(settings)
            set_autostart(self.startup.get_active())
            self.settings = settings; self.load_error = False
            self.memory_password = '' if remember else password
            self.password.set_text(''); self.generation += 1
            self.engine.blocked = False; self.engine.failures = 0; self.next_check = 0
            self.log.event('settings', event='saved', interval=settings.interval, remember=remember, autostart=self.startup.get_active())
            self.set_status('设置已保存，等待检查' + ('；密码仅供本次运行使用' if not remember else ''))
        except Exception as error:
            self.log.error('settings_save', error)
            self.message('保存失败。请确认系统密钥环已解锁；也可取消“记住密码”并重新输入，仅在本次运行使用。')

    def show_log(self, *_):
        try:
            Gio.AppInfo.launch_default_for_uri(self.log_path.as_uri(), None)
        except Exception as error:
            self.log.error('open_log', error); self.message('日志位置：' + str(self.log_path))

    def help(self, *_):
        self.message('v' + VERSION + ' Beta\n\n保存账号后，程序默认每60秒检查。确认需要认证才自动登录；未知故障不自动发送密码。\n\n密钥环用于保存密码；未记住的密码仅供本次运行。自启动在登录桌面后生效。\n\n探测和认证直连，不修改系统代理；TUN/VPN 路由仍可能影响连接。\n\n反馈时提供故障时间和 activity.log，必要时附 .1、.2、.3。请勿发送密码。\n\n作者：达芬缇')

    def finish_smoke(self):
        self.set_status('离线界面检查 · 未进行网络请求')
        if self.screenshot:
            window = self.window.get_window()
            if window:
                pixbuf = Gdk.pixbuf_get_from_window(window, 0, 0, self.window.get_allocated_width(), self.window.get_allocated_height())
                pixbuf.savev(self.screenshot, 'png', [], [])
        self.exit_app(); return False

    def exit_app(self, *_):
        if self.stopping:
            return
        self.stopping = True; self.stop_event.set(); self.memory_password = ''
        self.log.event('shutdown', busy=self.busy)
        self.quit()

def main():
    if '--smoke-test' in sys.argv:
        screenshot = os.environ.get('GYY_SMOKE_SCREENSHOT')
        app = App(True, screenshot)
        return app.run([sys.argv[0]])
    return App().run(sys.argv)
