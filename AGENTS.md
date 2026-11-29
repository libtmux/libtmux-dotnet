# Agent instructions

Follow the existing project conventions and keep changes narrowly scoped to
what was asked for.

## Change discipline

These apply to every change, whatever it touches:

- Make the smallest coherent change that solves the verified problem. Keep
  unrelated cleanup out of it.
- Reuse an existing file, helper, API, or test before adding a new one.
- Keep a new type or member internal until a caller outside the assembly needs
  it. PublicApiAnalyzers owns declaration baselines; compiler metadata supplies
  documentation identities and project policy checks.
- Add a file only for a durable boundary — a distinct responsibility or
  independent reuse — not for a single-use helper or a one-line re-export.
- A passing gate is evidence only once it has been shown capable of failing.
  Pair a new test with a deliberate break that proves it bites.

## Which policy applies

This file routes; it does not restate. Read the one that governs the change
being made:

- For changes to documentation or user-facing prose — `README.md`,
  `CHANGELOG.md` (the root file and the one beside each package), release
  notes, commit messages, CLI and help text, error messages, XML documentation,
  or source comments — follow
  [`.github/WRITING.md`](.github/WRITING.md).
- Support scripts: what may stay, their language, layout and checks:
  [`.github/SCRIPTS.md`](.github/SCRIPTS.md). It gives the commands that run
  `scripts/run_checks.py`: format, lint, types and tests.
- For building, testing, the gates, pull requests, and releases, follow
  [`.github/CONTRIBUTING.md`](.github/CONTRIBUTING.md).
- To report a vulnerability, open a private
  [GitHub security advisory](https://github.com/libtmux/libtmux-dotnet/security/advisories/new).

Each is the single home for its subject. Where a rule appears to be stated
twice, the file listed above governs.

## Python typing

Give callers the most precise signature that covers supported behavior. Use
`object` for a parameter only when every value is valid or when the function
accepts unknown input for validation. Narrow unknown values before using them.
Reserve `Any` for an inherently dynamic interface where Python cannot express
the input contract. Explain the reason there and keep unchecked values out of
the rest of the API.

Before weakening a type, inspect real callers and try a precise alternative.
A union can describe known alternatives, a protocol can name the operations a
caller must provide, and a type parameter can preserve the relationship between
an input and its result. Try both a supported call and a plausible misuse with
ty. Check what downstream callers infer, whether the error is understandable,
and whether existing valid calls still work. Never widen a type, cast a value,
or suppress a diagnostic solely to make the checker pass.
