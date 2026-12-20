<!-- libtmux-logo -->
<div align="center">
  <picture>
    <source srcset="assets/logo.svg" type="image/svg+xml">
    <img src="assets/logo.png" width="128" height="128" alt="libtmux for .NET Psmux">
  </picture>
</div>
<!-- /libtmux-logo -->

# LibTmux.Psmux

[![LibTmux.Psmux](https://img.shields.io/nuget/v/LibTmux.Psmux?label=LibTmux.Psmux)](https://www.nuget.org/packages/LibTmux.Psmux)
[![libtmux.org](https://img.shields.io/badge/docs-libtmux.org-0b7285)](https://libtmux.org/en/csharp/)

A bounded, query-only Windows and WSL preview facade over [LibTmux](https://www.nuget.org/packages/LibTmux) for one audited `psmux.exe` build.

## Quick start

```console
$ dotnet add package LibTmux.Psmux
```

<!-- snippet: QueryPsmux usings: LibTmux.Psmux -->
```csharp
using LibTmux.Psmux;

using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(30));
CancellationToken cancellationToken = cancellation.Token;

string executable = Environment.GetEnvironmentVariable("LIBTMUX_PSMUX_BINARY")
    ?? throw new InvalidOperationException("LIBTMUX_PSMUX_BINARY is required.");
string dataDirectory = Environment.GetEnvironmentVariable("PSMUX_DATA_DIR")
    ?? throw new InvalidOperationException("PSMUX_DATA_DIR is required.");
string namespaceName = Environment.GetEnvironmentVariable("LIBTMUX_PSMUX_NAMESPACE")
    ?? throw new InvalidOperationException("LIBTMUX_PSMUX_NAMESPACE is required.");

PsmuxServer server = await PsmuxServer.ConnectAsync(
    new PsmuxConnectionOptions(
        executablePath: executable,
        expectedBinarySha256: PsmuxServer.SupportedBinarySha256,
        dataDirectory: dataDirectory,
        namespaceName: namespaceName),
    cancellationToken);
PsmuxSession session = await server.GetSessionAsync(cancellationToken);

Console.WriteLine($"{session.Id} {session.Name}");
foreach (PsmuxWindow window in await session.GetWindowsAsync(cancellationToken))
{
    Console.WriteLine($"  {window.Id} {window.Index}: {window.Name}");
    foreach (PsmuxPane pane in await window.GetPanesAsync(cancellationToken))
    {
        IReadOnlyList<string> lines = await pane.CaptureAsync(
            new PsmuxCaptureOptions(joinWrappedLines: true),
            cancellationToken);
        Console.WriteLine($"    {pane.Id} {pane.Width}x{pane.Height}");
        foreach (string line in lines)
        {
            Console.WriteLine($"      {line}");
        }
    }
}
```
<!-- endsnippet -->

## What it leaves out

- Targets one pinned Windows x64 `psmux.exe` release (`v3.3.8`) in an isolated, single-session `-L` namespace.
- Verifies executable SHA-256 and build markers before every launch and checks the exact banner.
- Rejects mutations, lifecycle changes, command chains, control mode, waits, streaming, and multiple sessions.

See the [psmux preview guide](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/psmux.md) for trust boundaries, artifact hashes, and the manual Windows/WSL smoke harness.

## Support and status

- **Posture:** experimental pre-1.0 preview targeting `net10.0` and `net11.0`.
- **Verification:** CI does not run `psmux.exe`; Windows and WSL checks use the manual smoke harness in the [psmux preview guide](https://github.com/libtmux/libtmux-dotnet/blob/master/docs/psmux.md).

## Changelog and license

- [Changelog](https://github.com/libtmux/libtmux-dotnet/blob/master/src/LibTmux.Psmux/CHANGELOG.md)
- [MIT License](https://github.com/libtmux/libtmux-dotnet/blob/master/LICENSE)
