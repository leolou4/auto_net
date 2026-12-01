import base64
import json
import sys
import tempfile
import threading
import unittest
from unittest.mock import patch
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from gyy_campusnet.core import (Settings, Response, Client, Engine, State, encrypt,
                                parse_login, classify, Log, Store, Transport)

class FakeTransport:
    def __init__(self, responses):
        self.responses = list(responses)
        self.requests = []

    def request(self, url, data=None, headers=None):
        self.requests.append((url, data))
        value = self.responses.pop(0)
        if isinstance(value, Exception):
            raise value
        return value

class CoreTests(unittest.TestCase):
    def test_original_js_vectors(self):
        fixture = Path(__file__).resolve().parents[2] / 'tests' / 'fixtures.tsv'
        for line in fixture.read_text(encoding='utf-8-sig').splitlines():
            password, tag, expected = line.split('\t')
            self.assertEqual(encrypt(base64.b64decode(password).decode(), tag), expected)

    def test_strict_responses(self):
        self.assertEqual(classify(Response(200, 'Microsoft Connect Test'), 'Microsoft Connect Test'), State.ONLINE)
        self.assertEqual(classify(Response(204, ''), ''), State.ONLINE)
        self.assertEqual(classify(Response(200, ''), ''), State.UNKNOWN)
        self.assertEqual(classify(Response(302, '', 'http://2.2.2.3/ac_portal/'), ''), State.NEED_LOGIN)
        self.assertEqual(classify(Response(302, '', 'http://evil.invalid/'), ''), State.UNKNOWN)
        self.assertEqual(classify(Response(503, 'password_submitBtn onPwdLogin password_disclaimer'), ''), State.UNKNOWN)

    def test_login_parse(self):
        self.assertTrue(parse_login('{"success":true}').accepted)
        for data in ('{"success":"true"}', '{"success":false}', '{"success":true,"forms":{}}', '{"success":true,"pop":1}', '{"success":true,"action":"changePwd"}', '<html>SECRET</html>'):
            result = parse_login(data)
            self.assertFalse(result.accepted)
            self.assertTrue(result.stop_retry)
            self.assertNotIn('SECRET', result.message)

    def test_fallback_and_no_credentials_on_unknown(self):
        fake = FakeTransport([TimeoutError(), Response(204, '')])
        self.assertEqual(Client(fake).probe(), State.ONLINE)
        self.assertEqual(len(fake.requests), 2)
        fake = FakeTransport([TimeoutError(), TimeoutError()])
        result = Engine(Client(fake)).check(Settings(user='SECRET', terms=True), lambda: 'SECRET')
        self.assertEqual(result.state, State.UNKNOWN)
        self.assertTrue(all(data is None for _, data in fake.requests))

    def test_unverified_gateway_never_receives_password(self):
        fake = FakeTransport([Response(302, '', 'http://evil.invalid/')])
        self.assertFalse(Client(fake).login('SECRET', 'SECRET').accepted)
        self.assertEqual(len(fake.requests), 1)
        self.assertIsNone(fake.requests[0][1])

    def test_login_and_post_validation(self):
        fake = FakeTransport([Response(302, '', 'http://2.2.2.3/'), Response(200, 'password_submitBtn onPwdLogin password_disclaimer'), Response(200, '{"success":true}'), Response(200, 'Microsoft Connect Test')])
        result = Engine(Client(fake), settle_seconds=0).check(Settings(user='demo', terms=True), lambda: 'SECRET')
        self.assertEqual(result.state, State.ONLINE)
        posts = [(url, data) for url, data in fake.requests if data is not None]
        self.assertEqual(len(posts), 1)
        self.assertEqual(posts[0][0], 'http://2.2.2.3/ac_portal/login.php')
        self.assertNotIn(b'SECRET', posts[0][1])

    def test_cancelled_check_never_authenticates(self):
        stop = threading.Event(); stop.set()
        fake = FakeTransport([])
        result = Engine(Client(fake)).check(Settings(user='demo', terms=True), lambda: 'SECRET', stop=stop)
        self.assertEqual(result.state, State.UNKNOWN)
        self.assertEqual(fake.requests, [])

    def test_cancel_after_page_verification_before_post(self):
        stop = threading.Event()
        class CancelLog(Log):
            def event(self, stage, **fields):
                if stage == 'auth_submit' and fields.get('event') == 'start':
                    stop.set()
        fake = FakeTransport([Response(200, 'password_submitBtn onPwdLogin password_disclaimer')])
        result = Client(fake, CancelLog(), stop).login('demo', 'SECRET')
        self.assertFalse(result.accepted)
        self.assertEqual(len(fake.requests), 1)

    def test_storage_and_log_privacy(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            store = Store(root)
            store.save(Settings(user='demo', remember=False, terms=True))
            self.assertEqual(store.load().user, 'demo')
            self.assertNotIn('password', (root / 'settings.json').read_text())
            log = Log(root / 'activity.log')
            log.error('probe', TimeoutError('SECRET URL password'))
            content = (root / 'activity.log').read_text()
            self.assertNotIn('SECRET', content)
            self.assertIn('category=Timeout', content)
            log.close()

    def test_trickling_body_hits_elapsed_deadline(self):
        class Stream:
            def __enter__(self): return self
            def __exit__(self, *_): pass
            def read1(self, size): return b'x'
        transport = Transport()
        with patch.object(transport.opener, 'open', return_value=Stream()), patch('gyy_campusnet.core.time.monotonic', side_effect=[0, 0, 11]):
            with self.assertRaises(TimeoutError):
                transport.request('http://example.invalid/')

if __name__ == '__main__':
    unittest.main()
