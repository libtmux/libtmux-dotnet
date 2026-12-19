# Changelog

Notable changes to `LibTmux.Psmux`.

## [Unreleased]

### Added

### Fixed

### Changed

### Removed

## [0.3.1] — 2026-12-19

### Added

### Fixed

### Changed

- `PsmuxServer`, `PsmuxSession`, `PsmuxWindow`, and `PsmuxPane` document why
  each file scopes `#pragma warning disable CA1416` over `LibTmux`'s
  Unix-annotated core. (#266)

### Removed

## [0.3.0] — 2026-12-19

No entries for `LibTmux.Psmux`.

## [0.2.1] — 2026-12-19

No entries for `LibTmux.Psmux`. (`0.2.0` was tagged without publishing; its
changes ship in `0.2.1`.)

## [0.2.0] — 2026-12-19

### Added

- `LibTmux.Psmux` hosts the bounded Windows and WSL psmux query preview
  (`PsmuxServer`, `PsmuxSession`, `PsmuxWindow`, `PsmuxPane`,
  `PsmuxConnectionOptions`, `PsmuxCaptureOptions`, and their internal dialect,
  policy, router, binary-trust, compatibility, target-grammar, and WSL
  environment helpers), extracted from `LibTmux`. (#283)

[Unreleased]: https://github.com/libtmux/libtmux-dotnet/compare/v0.3.1...HEAD
[0.3.1]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.3.1
[0.3.0]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.3.0
[0.2.1]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.2.1
[0.2.0]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.2.0
