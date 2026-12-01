# Ubuntu 20.04 compatibility

Goal: provide a Linux package that installs with Ubuntu 20.04's Python 3.8 and desktop libraries, while preserving Ubuntu 24.04 support. Windows stays at v0.1.9; the Linux compatibility release is v0.1.10.

- Reproduce the existing package's dependency rejection in an isolated Ubuntu 20.04 environment. Test tray creation with the legacy AppIndicator binding before changing the implementation.
- Add the legacy tray fallback, lower the Python dependency only after runtime tests, and use Python 3.8-compatible file writing. Use xz compression for Debian package compatibility.
- Test core behavior, desktop startup, autostart, single-instance activation and the disposable keyring on Ubuntu 20.04 and 24.04. Test installation of the actual package and upgrade from the unconfigured old package.
- Publish the Linux v0.1.10 deb and source archive with checksums. Keep download and repair instructions prominent in README. Exclude separate changelog and logging documents from the new archives.

Review focus: missing tray libraries must retain the visible-window fallback; legacy and current indicator bindings must both work; existing account data must remain readable; keyring checks must use disposable data; package installation must not replace the system Python.
