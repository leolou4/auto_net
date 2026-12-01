"""Packaging helpers must run on the oldest supported system Python."""
import os
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from build_package import write


class PackagingTests(unittest.TestCase):
    def test_write_launcher_with_utf8_lf_and_executable_mode(self):
        with tempfile.TemporaryDirectory() as folder:
            target = Path(folder) / 'bin' / 'launcher'
            write(target, '#!/usr/bin/python3\n# 校园网\n', 0o755)
            self.assertEqual(target.read_bytes(), '#!/usr/bin/python3\n# 校园网\n'.encode('utf-8'))
            if os.name == 'posix':
                self.assertEqual(target.stat().st_mode & 0o777, 0o755)


if __name__ == '__main__':
    unittest.main()
