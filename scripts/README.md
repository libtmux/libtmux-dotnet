# Scripts

Support scripts for CI, releases, generated documents and maintainer tasks.
[SCRIPTS.md](../.github/SCRIPTS.md) says what may stay here. Each script is
typed Python and lives in a directory of its own with a README and tests. Run
one through `uv`; a script with dependencies declares them in a PEP 723 header.

| Directory | Job |
| --- | --- |
| [`actionlint/`](actionlint/README.md) | Run the pinned actionlint over the workflows |
| [`checks/`](checks/README.md) | Repository policy checks that run in `dotnet.yml` |
| [`docs/`](docs/README.md) | Generate and verify the API reference, snippets and example guides |
| [`tmux-plan/`](tmux-plan/README.md) | Decide which tmux versions and lanes a CI run covers |
| [`matrix-evidence/`](matrix-evidence/README.md) | Record the tmux version matrix at a release boundary |
| [`benchmarks/`](benchmarks/README.md) | Turn BenchmarkDotNet output into a record |
| [`mcp-tools/`](mcp-tools/README.md) | Write the MCP tool reference from a running server |
| [`package-review/`](package-review/README.md) | Pack and inspect a prerelease for a downstream review |
| [`psmux-smoke/`](psmux-smoke/README.md) | Check the psmux preview from native Windows and WSL by hand |
| [`example-programs/`](example-programs/README.md) | Build and run the example programs the tmux matrix proves, and the F# quickstart |
| [`rejected-lane/`](rejected-lane/README.md) | Run the minimum-version tests against a tmux below the floor |
| [`release-checks/`](release-checks/README.md) | Check the tag, the SBOM and what nuget.org serves around a release |
| [`wrapped-captures/`](wrapped-captures/README.md) | Regenerate the wrapped-capture test fixture from real tmux |

## Running the checks

`run_checks.py` runs `ruff format --check`, `ruff check`, `ty check` and
`pytest` over this directory, against the dependencies pinned in
`run_checks.py.lock`. `pytest` collects doctests and runs async tests through
`pytest-asyncio`. Pick one check, `format`, `lint`, `types` or `tests`:

```console
$ uv run --locked --python 3.10 --script scripts/run_checks.py tests
```

Arguments after `tests` go through to pytest. A checkout with no build has no
`artifacts/api-inventory.json`, so the tests that read it skip and the run ends
by naming the commands that write it. Build the solution and write the
inventory from the repository root to run them:

```console
$ dotnet build LibTmux.slnx --configuration Release
```

```console
$ dotnet run --project eng/LibTmux.Engineering --configuration Release --no-build -- api-inventory . artifacts/api-inventory.json
```

Under `CI` a missing inventory fails the run instead of skipping. Refresh the
lock deliberately:

```console
$ uv lock --script scripts/run_checks.py
```
