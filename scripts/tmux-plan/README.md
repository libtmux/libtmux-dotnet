# tmux-plan

`plan.py` decides which tmux versions, target frameworks and lanes a
`dotnet-tmux` run covers, from `eng/tmux/versions.json` and the triggering
event. The `build` job in `dotnet-tmux.yml` runs it, runs default `edges` legs
inline against the unpacked release archive, and publishes the matrix for
`full` and `custom` runs, so the workflow lists no version.

Print the plan for a push:

```console
$ uv run scripts/tmux-plan/plan.py --event push
```

Scopes are `edges` (diagonal endpoints: oldest on `net10.0` and newest on
`net11.0`, run inline inside `build`), `full` (endpoints on both frameworks,
non-retired intermediates on `net11.0`, consolidated unsupported-daemon
refusals, `exact_3_7`, and tmux `master`), and `custom` (the refs a dispatch
names). In an `edges` or `full` run, the newest release on the latest target
framework also builds the oldest release to test stopping a daemon across
version changes. [CONTRIBUTING.md](../../.github/CONTRIBUTING.md) describes
each.

Run the tests with the [script runner](../README.md#running-the-checks).
