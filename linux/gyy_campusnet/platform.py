"""Linux desktop integration; secrets never enter JSON or command arguments."""
import os
from pathlib import Path

class CredentialUnavailable(Exception):
    pass

class Secrets:
    def _open(self):
        import secretstorage
        connection = secretstorage.dbus_init()
        try:
            # Do not create a collection or prompt for unlock in background checks.
            collection = secretstorage.Collection(connection)
            if collection.is_locked():
                raise CredentialUnavailable('KeyringLocked')
            return connection, collection
        except Exception:
            connection.close()
            raise

    def get(self, user):
        connection, collection = self._open()
        try:
            for item in collection.search_items({'application': 'gyy-campusnet', 'account': user}):
                return item.get_secret().decode('utf-8')
            return ''
        finally:
            connection.close()

    def set(self, user, password):
        connection, collection = self._open()
        try:
            collection.create_item('高研院校园网自动登录助手', {'application': 'gyy-campusnet', 'account': user}, password.encode('utf-8'), replace=True)
        finally:
            connection.close()

    def delete(self, user):
        connection, collection = self._open()
        try:
            for item in collection.search_items({'application': 'gyy-campusnet', 'account': user}):
                item.delete()
        finally:
            connection.close()

def autostart_path():
    return Path(os.environ.get('XDG_CONFIG_HOME') or Path.home() / '.config') / 'autostart' / 'gyy-campusnet.desktop'

def set_autostart(enabled):
    path = autostart_path()
    if enabled:
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text('[Desktop Entry]\nType=Application\nName=高研院校园网自动登录助手\nExec=gyy-campusnet --background\nIcon=gyy-campusnet\nTerminal=false\nX-GNOME-Autostart-enabled=true\n', encoding='utf-8')
    else:
        path.unlink(missing_ok=True)

def state_directory():
    return Path(os.environ.get('XDG_STATE_HOME') or Path.home() / '.local/state') / 'gyy-campusnet'
