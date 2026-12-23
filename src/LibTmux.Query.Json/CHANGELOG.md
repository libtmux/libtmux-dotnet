# Changelog

Notable changes to `LibTmux.Query.Json`.

Pre-1.0 releases use `0.x.y` alpha versions. The API is not
settled: any release may change or remove exported identifiers, and this
changelog marks each break. Pin an exact version to avoid one. Releases before
0.1.0 were alphas numbered `0.0.0-alpha.N`.

The packages share one version, so every release since this package first
shipped has a section here. Changes that span packages, such as documentation,
CI, tests and release tooling, are in the [main changelog](../../CHANGELOG.md).
`0.0.0-alpha.11` and `0.0.0-alpha.13` were tagged but never published; the
changes under each shipped in the release after.

## [Unreleased]

### Added

### Fixed

### Changed

### Removed

## [0.5.1] — 2026-12-23

No entries for `LibTmux.Query.Json`.

## [0.5.0] — 2026-12-20

No entries for `LibTmux.Query.Json`.

## [0.4.4] — 2026-12-19

No entries for `LibTmux.Query.Json`.

## [0.4.3] — 2026-12-19

No entries for `LibTmux.Query.Json`.

## [0.4.2] — 2026-12-19

No entries for `LibTmux.Query.Json`.

## [0.4.1] — 2026-12-19

No entries for `LibTmux.Query.Json`.

## [0.4.0] — 2026-12-19

No entries for `LibTmux.Query.Json`.

## [0.3.3] — 2026-12-19

No entries for `LibTmux.Query.Json`.

## [0.3.2] — 2026-12-19

No entries for `LibTmux.Query.Json`.

## [0.3.1] — 2026-12-19

No entries for `LibTmux.Query.Json`.

## [0.3.0] — 2026-12-19

No entries for `LibTmux.Query.Json`.

## [0.2.1] — 2026-12-19

No entries for `LibTmux.Query.Json`. (`0.2.0` was tagged without publishing; its
changes ship in `0.2.1`.)

## [0.2.0] — 2026-12-19

No entries for `LibTmux.Query.Json`.

## [0.1.4] — 2026-12-18

No entries for `LibTmux.Query.Json`.

## [0.1.3] — 2026-12-18

No entries for `LibTmux.Query.Json`.

## [0.1.2] — 2026-11-29

No entries for `LibTmux.Query.Json`.

## [0.1.1] — 2026-11-01

No entries for `LibTmux.Query.Json`.

## [0.1.0] — 2026-10-25

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.24] — 2026-10-25

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.23] — 2026-10-24

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.22] — 2026-10-19

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.21] — 2026-10-11

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.20] — 2026-10-04

### Changed

- **Query documents accept schema v2 exclusively.** Recreate v1 documents with
  the current translator and replace `QueryJsonLimits.V1` with
  `QueryJsonLimits.Default`. (#34)

## [0.0.0-alpha.19] — 2026-10-04

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.18] — 2026-10-03

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.17] — 2026-09-27

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.16] — 2026-09-26

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.15] — 2026-09-20

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.14] — 2026-09-20

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.13] — 2026-09-19

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.12] — 2026-09-12

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.11] — 2026-09-07

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.10] — 2026-08-30

### Changed

- **`LibTmux.Query.Json` now reads and writes the canonical `libtmux-query` v1
  shape shipped in its schema.** Regenerate or migrate documents emitted by
  earlier alpha builds before upgrading; unknown or duplicate members and
  invalid fields or operators now fail at the boundary. (#18)

## [0.0.0-alpha.9] — 2026-08-22

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.8] — 2026-08-22

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.7] — 2026-08-16

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.6] — 2026-08-16

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.5] — 2026-08-16

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.4] — 2026-08-16

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.3] — 2026-08-16

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.2] — 2026-08-15

No entries for `LibTmux.Query.Json`.

## [0.0.0-alpha.1] — 2026-08-15

- `LibTmux.Query.Json` — `System.Text.Json` for query documents.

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
[0.1.4]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.1.4
[0.1.3]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.1.3
[0.1.2]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.1.2
[0.1.1]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.1.1
[0.1.0]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.1.0
[0.0.0-alpha.24]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.24
[0.0.0-alpha.23]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.23
[0.0.0-alpha.22]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.22
[0.0.0-alpha.21]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.21
[0.0.0-alpha.20]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.20
[0.0.0-alpha.19]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.19
[0.0.0-alpha.18]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.18
[0.0.0-alpha.17]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.17
[0.0.0-alpha.16]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.16
[0.0.0-alpha.15]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.15
[0.0.0-alpha.14]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.14
[0.0.0-alpha.13]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.13
[0.0.0-alpha.12]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.12
[0.0.0-alpha.11]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.11
[0.0.0-alpha.10]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.10
[0.0.0-alpha.9]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.9
[0.0.0-alpha.8]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.8
[0.0.0-alpha.7]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.7
[0.0.0-alpha.6]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.6
[0.0.0-alpha.5]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.5
[0.0.0-alpha.4]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.4
[0.0.0-alpha.3]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.3
[0.0.0-alpha.2]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.2
[0.0.0-alpha.1]: https://github.com/libtmux/libtmux-dotnet/releases/tag/v0.0.0-alpha.1
