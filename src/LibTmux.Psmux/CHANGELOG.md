# Changelog

Notable changes to `LibTmux.Psmux`.

Pre-1.0 releases use `0.x.y` alpha versions. The API is not
settled: any release may change or remove exported identifiers, and this
changelog marks each break. Pin an exact version to avoid one.

## [Unreleased]

### Added

### Fixed

### Changed

### Removed

## [0.5.1] — 2026-12-23

No entries for `LibTmux.Psmux`.

## [0.5.0] — 2026-12-20

No entries for `LibTmux.Psmux`.

## [0.4.4] — 2026-12-19

No entries for `LibTmux.Psmux`.

## [0.4.3] — 2026-12-19

No entries for `LibTmux.Psmux`.

## [0.4.2] — 2026-12-19

No entries for `LibTmux.Psmux`.

## [0.4.1] — 2026-12-19

No entries for `LibTmux.Psmux`.

## [0.4.0] — 2026-12-19

No entries for `LibTmux.Psmux`.

## [0.3.3] — 2026-12-19

No entries for `LibTmux.Psmux`.

## [0.3.2] — 2026-12-19

### Added

### Fixed

### Changed

- Document the pre-1.0 `0.x.y` alpha versioning note at the top of the
  package changelog. (#266)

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

[Unreleased]: https://github.com/libtmux/libtmux-dotnet/compare/v0.5.1...HEAD
[0.5.1]: https://github.com/libtmux/libtmux-dotnet/compare/v0.5.0...v0.5.1
[0.5.0]: https://github.com/libtmux/libtmux-dotnet/compare/v0.4.4...v0.5.0
[0.4.4]: https://github.com/libtmux/libtmux-dotnet/compare/v0.4.3...v0.4.4
[0.4.3]: https://github.com/libtmux/libtmux-dotnet/compare/v0.4.2...v0.4.3
[0.4.2]: https://github.com/libtmux/libtmux-dotnet/compare/v0.4.1...v0.4.2
[0.4.1]: https://github.com/libtmux/libtmux-dotnet/compare/v0.4.0...v0.4.1
[0.4.0]: https://github.com/libtmux/libtmux-dotnet/compare/v0.3.3...v0.4.0
[0.3.3]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.3.3
[0.3.2]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.3.2
[0.3.1]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.3.1
[0.3.0]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.3.0
[0.2.1]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.2.1
[0.2.0]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.2.0
