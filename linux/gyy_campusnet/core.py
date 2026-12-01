"""Portal protocol, bounded direct HTTP and check state machine. No GUI imports."""
from __future__ import annotations
import errno
import http.cookiejar
import json
import logging
import logging.handlers
import os
import socket
import ssl
import threading
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid
from dataclasses import asdict, dataclass
from enum import Enum
from pathlib import Path

from . import VERSION

PAGE = 'http://2.2.2.3/ac_portal/20210120210326/pc.html'
LOGIN = 'http://2.2.2.3/ac_portal/login.php'
PROBES = (('http://www.msftconnecttest.com/connecttest.txt', 'Microsoft Connect Test'),
          ('http://connect.rom.miui.com/generate_204', ''))
# Match JavaScript/jQuery trim, including BOM; Python str.strip differs.
JS_SPACE = '\u0009\u000a\u000b\u000c\u000d\u0020\u00a0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200a\u2028\u2029\u202f\u205f\u3000\ufeff'

def trim_password(value):
    return value.strip(JS_SPACE)

def units(value):
    data = value.encode('utf-16-le', errors='surrogatepass')
    return [data[i] | (data[i + 1] << 8) for i in range(0, len(data), 2)]

def encrypt(password, key):
    key = units(key)
    if not key:
        raise ValueError('Empty key')
    box = list(range(256)); j = 0
    for i in range(256):
        j = (j + box[i] + key[i % len(key)]) % 256
        box[i], box[j] = box[j], box[i]
    a = b = 0; result = []
    for ch in units(trim_password(password)):
        a = (a + 1) % 256; b = (b + box[a]) % 256
        box[a], box[b] = box[b], box[a]
        result.append(format(ch ^ box[(box[a] + box[b]) % 256], '02x'))
    return ''.join(result)

class State(str, Enum):
    ONLINE = 'Online'
    NEED_LOGIN = 'NeedLogin'
    UNKNOWN = 'Unknown'

@dataclass
class Settings:
    user: str = ''
    interval: int = 60
    terms: bool = False
    remember: bool = True

@dataclass
class Response:
    status: int
    body: str
    location: str = ''

@dataclass
class LoginResult:
    accepted: bool
    stop_retry: bool
    message: str

@dataclass
class Outcome:
    state: State
    message: str
    delay: int = 60
    blocked: bool = False

def has_page(body):
    return all(marker in body for marker in ('password_submitBtn', 'onPwdLogin', 'password_disclaimer'))

def is_portal(url):
    try:
        parts = urllib.parse.urlsplit(url)
        return parts.scheme == 'http' and parts.hostname == '2.2.2.3' and parts.port in (None, 80) and not parts.username and not parts.password
    except ValueError:
        return False

def classify(response, expected):
    if (expected and response.status == 200 and response.body.strip() == expected) or (not expected and response.status == 204 and not response.body and not response.location):
        return State.ONLINE
    if (300 <= response.status < 400 and is_portal(response.location)) or (response.status == 200 and has_page(response.body)):
        return State.NEED_LOGIN
    return State.UNKNOWN

def parse_login(body):
    try:
        value = json.loads(body)
        if not isinstance(value, dict) or type(value.get('success')) is not bool:
            return LoginResult(False, True, '认证响应格式未知，请使用网页登录')
        if not value['success']:
            return LoginResult(False, True, '认证被拒绝，请检查账号密码或使用网页登录')
        if value.get('forms') is not None:
            return LoginResult(False, True, '需要额外认证，请使用网页登录')
        if value.get('pop') in (1, '1', True, 'True'):
            return LoginResult(False, True, '服务器要求网页保活，请使用网页登录')
        if value.get('action') == 'changePwd':
            return LoginResult(False, True, '服务器要求修改密码，请使用网页登录')
        if value.get('action') not in (None, '', 'location', 'logout'):
            return LoginResult(False, True, '需要额外网页操作，请使用网页登录')
        return LoginResult(True, False, '服务器已接受认证')
    except (ValueError, TypeError):
        return LoginResult(False, True, '无法解析认证响应，请使用网页登录')

class Log:
    def __init__(self, path=None):
        self.session = uuid.uuid4().hex[:12]
        self.check_id = '-'
        self.logger = logging.Logger('gyy-' + self.session)
        if path:
            path = Path(path); path.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
            handler = logging.handlers.RotatingFileHandler(path, maxBytes=512000, backupCount=3, encoding='utf-8')
            os.chmod(path, 0o600)
            handler.setFormatter(logging.Formatter('%(asctime)s %(message)s'))
            self.logger.addHandler(handler)
        else:
            self.logger.addHandler(logging.NullHandler())

    def event(self, stage, **fields):
        # Only call with code-owned constants, booleans and numeric values.
        values = ' '.join(f'{key}={value}' for key, value in fields.items())
        self.logger.info(f'session={self.session} check={self.check_id} stage={stage} {values}')

    def close(self):
        for handler in self.logger.handlers:
            handler.close()

    def error(self, stage, error, **fields):
        root = error.reason if isinstance(error, urllib.error.URLError) and isinstance(error.reason, Exception) else error
        category = ('DnsFailure' if isinstance(root, socket.gaierror) else
                    'Timeout' if isinstance(root, (TimeoutError, socket.timeout)) else
                    'TlsFailure' if isinstance(root, ssl.SSLError) else
                    'AccessDenied' if isinstance(root, PermissionError) else
                    'ConnectFailure' if isinstance(root, ConnectionError) else 'RequestFailure')
        code = getattr(root, 'errno', None)
        self.event(stage, event='error', category=category, error=type(root).__name__, errno=code if isinstance(code, int) else '-', **fields)

class Store:
    def __init__(self, directory=None):
        self.directory = Path(directory) if directory else Path(os.environ.get('XDG_CONFIG_HOME') or Path.home() / '.config') / 'gyy-campusnet'
        self.path = self.directory / 'settings.json'

    def load(self):
        if not self.path.exists():
            return Settings()
        value = json.loads(self.path.read_text(encoding='utf-8'))
        if not isinstance(value, dict) or not isinstance(value.get('user', ''), str):
            raise ValueError('Invalid settings')
        interval = value.get('interval', 60)
        if type(interval) is not int:
            raise ValueError('Invalid interval')
        return Settings(value.get('user', ''), max(30, min(1800, interval)), value.get('terms') is True, value.get('remember', True) is True)

    def save(self, settings):
        self.directory.mkdir(parents=True, exist_ok=True, mode=0o700)
        temp = self.path.with_suffix('.tmp')
        fd = os.open(temp, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600)
        with os.fdopen(fd, 'w', encoding='utf-8') as stream:
            json.dump(asdict(settings), stream, ensure_ascii=False)
        os.chmod(temp, 0o600)
        os.replace(temp, self.path)

class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None

class Transport:
    def __init__(self):
        self.opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect(), urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
        self.stop = threading.Event()

    def request(self, url, data=None, headers=None):
        if self.stop.is_set():
            raise InterruptedError('Cancelled')
        deadline = time.monotonic() + 10
        request = urllib.request.Request(url, data=data, headers={'User-Agent': 'GYY-CampusNet/' + VERSION, **(headers or {})})
        try:
            response = self.opener.open(request, timeout=10)
        except urllib.error.HTTPError as error:
            response = error  # Inspect redirects and HTTP failures without following them.
        with response:
            chunks = []; size = 0
            while True:
                if self.stop.is_set():
                    raise InterruptedError('Cancelled')
                if time.monotonic() >= deadline:
                    raise TimeoutError('ResponseDeadline')
                # read1 returns after one underlying read, so trickling bodies cannot
                # keep resetting the socket timeout and bypass elapsed-time checks.
                chunk = response.read1(min(65536, 1024 * 1024 + 1 - size))
                if time.monotonic() >= deadline:
                    raise TimeoutError('ResponseDeadline')
                if not chunk:
                    break
                chunks.append(chunk); size += len(chunk)
                if size > 1024 * 1024:
                    raise ValueError('ResponseTooLarge')
            raw = b''.join(chunks)
            charset = response.headers.get_content_charset() or 'utf-8'
            try:
                body = raw.decode(charset, errors='replace')
            except LookupError:
                body = raw.decode('utf-8', errors='replace')
            return Response(response.code, body, response.headers.get('Location', ''))

class Client:
    def __init__(self, transport=None, log=None, stop=None):
        self.transport = transport or Transport()
        self.log = log or Log()
        self.stop = stop or threading.Event()

    def request(self, url, data=None, headers=None):
        if self.stop.is_set():
            raise InterruptedError('Cancelled')
        if isinstance(self.transport, Transport):
            self.transport.stop = self.stop
        return self.transport.request(url, data, headers)

    def probe(self, phase='before_login'):
        for index, (url, expected) in enumerate(PROBES):
            if self.stop.is_set():
                return State.UNKNOWN
            host = urllib.parse.urlsplit(url).hostname
            start = time.monotonic()
            self.log.event('probe', event='start', phase=phase, host=host, timeoutSeconds=10, proxy=False)
            try:
                response = self.request(url + '?campusnet=' + str(time.time_ns()))
                state = classify(response, expected)
                reason = ('ExpectedResponse' if state == State.ONLINE else 'PortalDetected' if state == State.NEED_LOGIN else 'HttpError' if response.status >= 400 else 'UnexpectedRedirect' if 300 <= response.status < 400 else 'UnexpectedResponse')
                self.log.event('probe', event='response', phase=phase, host=host, HTTP=response.status, state=state.value, reason=reason, chars=len(response.body), elapsedMs=int((time.monotonic() - start) * 1000))
                if state != State.UNKNOWN:
                    return state
            except Exception as error:
                self.log.error('probe', error, phase=phase, host=host, elapsedMs=int((time.monotonic() - start) * 1000))
            if index == 0:
                self.log.event('probe', event='fallback')
        return State.UNKNOWN

    def login(self, user, password):
        stage = 'portal_page'; start = time.monotonic()
        try:
            if self.stop.is_set():
                return LoginResult(False, False, '检查已取消')
            self.log.event(stage, event='start')
            page = self.request(PAGE)
            confirmed = page.status == 200 and has_page(page.body)
            self.log.event(stage, event='response', HTTP=page.status, confirmed=confirmed)
            if not confirmed:
                return LoginResult(False, False, '未确认认证页面，暂不提交密码')
            if self.stop.is_set():
                return LoginResult(False, False, '检查已取消')
            stage = 'auth_submit'; start = time.monotonic()
            tag = str(time.time_ns() // 1000000)
            data = urllib.parse.urlencode({'opr': 'pwdLogin', 'userName': user, 'pwd': encrypt(password, tag), 'auth_tag': tag, 'rememberPwd': '0'}).encode()
            self.log.event(stage, event='start')
            response = self.request(LOGIN, data, {'Content-Type': 'application/x-www-form-urlencoded', 'Referer': PAGE, 'Origin': 'http://2.2.2.3', 'X-Requested-With': 'XMLHttpRequest'})
            self.log.event(stage, event='response', HTTP=response.status, elapsedMs=int((time.monotonic() - start) * 1000))
            if response.status != 200:
                return LoginResult(False, True, '认证返回异常 HTTP 状态，请使用网页登录确认')
            result = parse_login(response.body)
            self.log.event('auth_parse', accepted=result.accepted, stopRetry=result.stop_retry, message=result.message)
            return result
        except Exception as error:
            self.log.error(stage, error, elapsedMs=int((time.monotonic() - start) * 1000))
            return LoginResult(False, False, '认证请求失败，稍后重试或查看日志')

class Engine:
    def __init__(self, client=None, settle_seconds=1.5):
        self.client = client or Client()
        self.failures = 0
        self.blocked = False
        self.sequence = 0
        self.settle_seconds = settle_seconds

    def backoff(self, interval):
        self.failures = min(5, self.failures + 1)
        return min(900, interval * 2 ** (self.failures - 1))

    def check(self, settings, password_provider, manual=False, stop=None):
        self.sequence += 1; self.client.log.check_id = str(self.sequence)
        stop = stop or threading.Event(); self.client.stop = stop
        log = self.client.log; started = time.monotonic()
        log.event('check', event='start', trigger='manual' if manual else 'automatic', authBlocked=self.blocked)
        result = Outcome(State.UNKNOWN, '检查已取消', settings.interval, self.blocked)
        try:
            if stop.is_set():
                return result
            state = self.client.probe()
            if stop.is_set():
                return result
            if state == State.ONLINE:
                self.failures = 0
                result = Outcome(state, '已联网', settings.interval, self.blocked)
            elif not settings.user or not settings.terms:
                result = Outcome(state, '请先保存账号并同意校园网条款', settings.interval, self.blocked)
            elif self.blocked and not manual:
                result = Outcome(state, '自动认证已停止，请检查设置或手动重试', settings.interval, True)
            elif state == State.UNKNOWN and not manual:
                result = Outcome(state, '联网暂未确认，未自动提交密码', self.backoff(settings.interval), self.blocked)
            else:
                try:
                    password = password_provider()
                except Exception as error:
                    log.error('credentials', error)
                    password = ''
                if not password or not trim_password(password):
                    result = Outcome(state, '密码不可用，请打开设置输入密码或解锁系统密钥环', settings.interval, self.blocked)
                elif not stop.is_set():
                    login = self.client.login(settings.user, password)
                    password = None
                    self.blocked = login.stop_retry
                    if login.accepted and not stop.wait(self.settle_seconds):
                        state = self.client.probe('after_login')
                        if state == State.ONLINE:
                            self.failures = 0
                            result = Outcome(state, '认证成功，已联网', settings.interval, False)
                        else:
                            result = Outcome(state, '认证已被接受，联网尚未验证', self.backoff(settings.interval), False)
                    else:
                        result = Outcome(State.UNKNOWN, '检查已取消' if stop.is_set() else login.message, self.backoff(settings.interval), self.blocked)
            return result
        except Exception as error:
            log.error('check', error)
            result = Outcome(State.UNKNOWN, '检查异常，请查看日志', self.backoff(settings.interval), self.blocked)
            return result
        finally:
            log.event('check', event='end', state=result.state.value, message=result.message, nextDelaySeconds=result.delay, elapsedMs=int((time.monotonic() - started) * 1000), cancelled=stop.is_set())
