# Benchmarks

Recorded runs, each naming the tmux, host, runtime and commit that produced it.
Nothing here is a promise about your machine. A record is dated by the UTC
day it was collected on, so an evening run in the Americas carries the next
day's date.

## Runs

| Collected | tmux | Library | Record |
|---|---|---|---|
| 2026-08-16 | 3.7b | `0.0.0-alpha.3` | [record](runs/2026-08-16-tmux-3.7b.md) |
| 2026-09-27 | 3.7d | `0.0.0-alpha.16` + F# branch | [five-mode workload](runs/2026-09-27-tmux-3.7d-workload.md), [linked topology](probes/2026-09-27-tmux-3.7d-topology.json), [control stream](probes/2026-09-27-tmux-3.7d-stream.json) |
| 2026-10-03 | 3.7d | `0.0.0-alpha.17` + F# branch | [F# query, pushdown, fold and task costs](runs/2026-10-03-tmux-3.7d-fsharp.md) |
| 2026-10-03 | 3.7c | `0.0.0-alpha.18` + F# branch, hosted runner | [F# costs including the pane watch and mirror](runs/2026-10-03-tmux-3.7c-fsharp.md) |
| 2026-10-04 | 3.7c | `0.0.0-alpha.18` + F# branch, hosted runner | [F# costs including the pane flood and wait latency](runs/2026-10-04-tmux-3.7c-fsharp.md) |
| 2026-12-19 | 3.8 | `v0.2.0` (`48f859ec45e0`) | [mode benchmarks with shared control client](runs/2026-12-19-tmux-3.8.md) |

## Why a record rather than a number

The recorded process-transport runs start a process per command, and that cost
is not a stable quantity. The same machine, commit and tmux measured a
one-shot command at 3.3 ms and at 4.7 ms in two runs an hour apart, and at 19 ms
while a build was running. Any single millisecond figure quoted without its
conditions is quoting the conditions.

So each run records the whole distribution — min, median, mean, p90, p95, p99,
max — and the conditions that produced it. The command-count run below uses
100 samples per case; other benchmarks state their own counts. A claim that
holds at the p95 of a recorded run is a claim about the library. A claim that
holds only at the mean is a claim about that afternoon.

## What is comparable and what is not

**Comparable across machines:** the shape of the recorded workload. Its
process-transport baseline grows with each process, while a chain shares one.
The five-mode workload holds the command count fixed and checks the same
results through each route.

**Not comparable across machines:** the milliseconds, and the crossover between
chaining and control mode. Which of the two wins at fifty commands depends on
what a process start costs relative to a round trip, and that ratio is a
property of the host. Both orders have been measured here.

**Compare allocations within one workload and runtime.** The records include
allocated bytes alongside timing; changing the workload changes that count.

**Read each F# record's conditions before comparing two.** A record says
whether the host was a virtual machine, how many cores the run could use, the
CPU governor where Linux exposes one, and the load averages when it was
recorded; the 5- and 15-minute figures span the run. A run under load reads
slower, and the spread between median and p95 shows how much.

## Reproducing

```console
$ dotnet run \
    --project benchmarks/LibTmux.Benchmarks \
    --configuration Release \
    --framework net10.0 \
    -- --filter '*ModeBenchmarks*' --artifacts artifacts/benchmarks
```

The project multi-targets, so the framework has to be named; the recorded runs
are `net10.0`. To measure a specific tmux rather than whatever is on the path,
set `LIBTMUX_TEST_TMUX` to its binary.

Turn the result into a record:

```console
$ uv run python scripts/benchmarks/record_modes.py \
    --report artifacts/benchmarks/results/LibTmux.Benchmarks.ModeBenchmarks-report-full.json \
    --tmux-version 3.7b \
    --collected 2026-08-16 \
    --out docs/benchmarks/runs
```

## F# captured-field cost

[`FSharpCapturedFieldBenchmarks`](../../benchmarks/LibTmux.Benchmarks/FSharpCapturedFieldBenchmarks.cs)
compares a direct C# read of `Pane.CurrentPath` with the F# `Pane.currentPath`
option for the same captured pane. It checks both values before measuring and
uses present and absent paths. This isolates the option conversion; it does
not run tmux or compare execution modes.

```console
$ dotnet run \
    --project benchmarks/LibTmux.Benchmarks \
    --configuration Release \
    --framework net10.0 \
    -- \
    --filter '*FSharpCapturedFieldBenchmarks*' \
    --artifacts artifacts/benchmarks/fsharp-fields
```

## Five-mode live workload

[`ModeWorkloadBenchmarks`](../../benchmarks/LibTmux.Benchmarks/ModeWorkloadBenchmarks.cs)
runs eight inputs against one owned pane. Each input prints a unique marker,
captures the pane, and lists its pane ID. Every mode sends the same three tmux
commands and checks each marker, captured lines, and pane ID by input index.
The process chain checks exact combined output bytes at every input boundary.

| Mode | Processes per timed pass | Attached control clients | Concurrent inputs |
|---|---:|---:|---:|
| Serial process | 24 | 0 | 1 |
| Concurrent process | 24 | 0 | 4 maximum |
| Process chain | 1 | 0 | 1 |
| Serial control | 0 | 1 | 1 |
| Concurrent control | 0 | 1 | 4 maximum |

Setup seeds and captures the pane before timing. A live preflight checks the
results and actual process and client counts for each mode. The timed pass also
checks every result. Control replies are lines while process replies retain raw
bytes; comparison removes only empty lines at the end of a pane capture.
Setup operations use a 30-second cancellation budget; each preflight and
timed pass uses a 10-second budget. Each preflight logs its source commit and
whether the checkout was clean.

```console
$ mise exec -- dotnet run \
    --project benchmarks/LibTmux.Benchmarks \
    --configuration Release \
    --framework net10.0 \
    -- \
    --filter '*ModeWorkloadBenchmarks*' \
    --artifacts artifacts/benchmarks/mode-workload
```

The config requests five warmup and twenty measured passes per mode. Set
`LIBTMUX_BENCH_SMOKE=1` for one measured pass without warmups. Keep the full
BenchmarkDotNet JSON and run log. On a committed tree, record them together:

```console
$ uv run python scripts/benchmarks/record_modes.py \
    --report artifacts/benchmarks/mode-workload/results/LibTmux.Benchmarks.ModeWorkloadBenchmarks-report-full.json \
    --tmux-version 3.7d \
    --collected 2026-09-27 \
    --out docs/benchmarks/runs
```

The recorder uses the sole matching BenchmarkDotNet log beside the report;
pass `--run-log` when that directory contains several runs. It rejects missing
cases, samples, preflight counts, or a source commit that differs from the
current clean checkout. It keeps the older `Commands` record
format unchanged. BenchmarkDotNet runs these modes as
separate cases, so this run alone does not establish an interleaved comparison.
The pane-ID lookup is a tmux query, not an F# `Query.matching` filter; wrapper
query costs need their own measurement.

## Interleaved topology workload

[`TopologyModeProbe`](../../benchmarks/LibTmux.Benchmarks/TopologyModeProbe.cs)
rotates the five modes above across one physical window, four windows linked
eight times, and sixteen windows linked thirty-two times. Each sample runs the
same eight marker, capture, and pane-ID queries. The probe checks the output,
query rows, process counts, and actual concurrency before writing the sample.
One control client stays attached through all five modes, so the results
measure operation cost with that client already present.

Set `LIBTMUX_TEST_TMUX` to an absolute tmux binary path as described above, then
write a full NDJSON run:

```console
$ dotnet run \
    --project benchmarks/LibTmux.Benchmarks \
    --configuration Release \
    --framework net10.0 \
    -- \
    --topology-probe artifacts/benchmarks/topology.ndjson
```

The run uses five warmup and twenty measured rounds per topology. It rotates
mode order each round and records source identity, host, runtime, tmux binary
hash, setup time, and every sample. `--topology-probe-smoke` writes one
diagnostic round without distribution statistics.

On a clean committed tree, validate the full run and retain its median, p95,
and p99 distributions:

```console
$ uv run python scripts/benchmarks/record_topology.py \
    --input artifacts/benchmarks/topology.ndjson \
    --output artifacts/benchmarks/topology.record.json
```

The recorder rejects missing or reordered samples, incorrect workload counts,
and dirty source. Use `--exploratory` with equal before and after source-tree
fingerprints for an uncommitted run; its record remains exploratory evidence.

## F# query and task cost

[`FSharpQueryBenchmarks`](../../benchmarks/LibTmux.Benchmarks/FSharpQueryBenchmarks.cs)
checks that C# and F# filters produce the same document and matches before
measuring construction, compilation, cached predicates, and materialization
over 128 captured panes. No tmux process runs in those cases.
[`FSharpTaskForwardingBenchmarks`](../../benchmarks/LibTmux.Benchmarks/FSharpTaskForwardingBenchmarks.cs)
compares `Pane.CaptureAsync` with `Pane.capture` against the same completed
injected transport. Both calls must forward the same token and return the same
lines.

```console
$ dotnet run \
    --project benchmarks/LibTmux.Benchmarks \
    --configuration Release \
    --framework net10.0 \
    -- \
    --filter '*FSharpQueryBenchmarks*' \
    --artifacts artifacts/benchmarks/fsharp-query
```

```console
$ dotnet run \
    --project benchmarks/LibTmux.Benchmarks \
    --configuration Release \
    --framework net10.0 \
    -- \
    --filter '*FSharpTaskForwardingBenchmarks*' \
    --artifacts artifacts/benchmarks/fsharp-task
```

## F# control fold cost

[`FSharpControlFoldBenchmarks`](../../benchmarks/LibTmux.Benchmarks/FSharpControlFoldBenchmarks.cs)
compares direct C# `await foreach` with `Control.foldWhile` over the same
synthetic control event source. Both stop after 64 of 128 notifications and
compute the same checksum through the same prebuilt, task-returning folder.
Setup verifies the result, event-read count, reader disposal, and cancellation
token before timing. No tmux client runs. The folder is a C# adapter to the
F# function type and both paths invoke it, isolating the consumption loop.
This does not measure F# source syntax.

```console
$ dotnet run \
    --project benchmarks/LibTmux.Benchmarks \
    --configuration Release \
    --framework net10.0 \
    -- \
    --filter '*FSharpControlFoldBenchmarks*' \
    --artifacts artifacts/benchmarks/fsharp-control-fold
```

## F# query pushdown

[`FSharpQueryPushdownBenchmarks`](../../benchmarks/LibTmux.Benchmarks/FSharpQueryPushdownBenchmarks.cs)
builds a server of 64 sessions with 4 windows each, where one pane in 64 runs
`tail`, and finds those panes, and the sessions holding them, three ways: a
query tmux narrows with `-f`, a full listing filtered locally, and a snapshot
filtered locally. Every route must return the same objects before timing. The
full listing filtered locally is how Python libtmux filters: `server.panes`
lists every pane, and `QueryList.filter` checks them in Python.

In the [2026-10-03 record](runs/2026-10-03-tmux-3.7d-fsharp.md) the pane query
took a median of 39 ms pushed down against 254 ms for a full listing and
497 ms for a snapshot, allocating 26 times less than the listing. The session
query, a relation, took 163 ms pushed down against 428 ms and more for the
local routes, allocating 10 times less: tmux evaluates the relation once per
session, and only the matching sessions are captured. Two identical local
routes for that query differ by half, which is the run-to-run noise of a
process start under load.

The [hosted record](runs/2026-10-04-tmux-3.7c-fsharp.md), from a GitHub
runner with tmux 3.7c, keeps the order with tighter spreads: the pane query
took 10.5 ms pushed down against 90 ms for a full listing and 189 ms for a
snapshot, and the session query 41 ms against 189 ms and 187 ms. Its two
local session routes agree within 2%, where the workstation's differed by
half.

```console
$ dotnet run \
    --project benchmarks/LibTmux.Benchmarks \
    --configuration Release \
    --framework net10.0 \
    -- \
    --filter '*FSharp*' \
    --artifacts artifacts/benchmarks-fsharp
```

```console
$ uv run python scripts/benchmarks/record_fsharp.py \
    --reports artifacts/benchmarks-fsharp/results \
    --tmux-version 3.7d \
    --collected 2026-10-03 \
    --out docs/benchmarks/runs
```

## F# pane watch

[`FSharpPaneWatchBenchmarks`](../../benchmarks/LibTmux.Benchmarks/FSharpPaneWatchBenchmarks.cs)
reads 256 output events spread over eight panes from a synthetic client and
keeps one, two or eight panes' output, once by filtering `Control.events` by
hand and once through `Control.watchPanes`. Both must count the same output
before timing. The watch also lists the client's session's panes when it
starts, to check each watched pane is there; the synthetic client answers at
once and sends no layout change, and against a real server that listing is
one tmux round trip whatever the number of panes.

In the [hosted record](runs/2026-10-04-tmux-3.7c-fsharp.md) the filter took
1.4 to 1.7 µs for every count of panes, and the watch 6.0 µs for one pane,
7.0 µs for two and 12.2 µs for eight. The watch passes on 32, 64 or 256 of
the events where the filter only counts them, so its cost grows with what it
yields: about 28 ns for each event, on top of a fixed 5.1 µs.

## F# pane flood

[`FSharpPaneFloodBenchmarks`](../../benchmarks/LibTmux.Benchmarks/FSharpPaneFloodBenchmarks.cs)
has a shell print 1,000 or 20,000 numbered lines and a marker, and reads a
real control client's events until the marker arrives: once by keeping the
pane's output by hand, and once through `Control.watchPane`. It measures how
fast output crosses tmux, the control client and the reader, and what the
watch adds under a flood. Setup fails unless both routes see every line, and
the [regression gate](#regression-gate) bounds the watch at 1.6 times reading
by hand.

In the [hosted record](runs/2026-10-04-tmux-3.7c-fsharp.md) reading 1,000
lines took 6.64 ms by hand and 6.69 ms through the watch, 1.01 times, and
20,000 lines 26.9 ms and 25.8 ms, 0.96 times. The two routes allocated within
2% of each other, so the watch adds a filter, not a copy of the output.

## F# wait latency

[`FSharpWaitLatencyBenchmarks`](../../benchmarks/LibTmux.Benchmarks/FSharpWaitLatencyBenchmarks.cs)
types a command into a shell and returns once its output is on the pane,
printed at once or after 250 ms. `Pane.sendAndWait` sleeps on the pane's
output through a control client it attaches for the wait, or through one
`Session.holdWaitClient` keeps attached across waits. The baseline
captures the screen every 50 ms until the output shows, as Python libtmux's
`retry_until` does by default; Python libtmux has no wait of its own.

A wait pays a fixed cost a poll does not: it attaches a control client before
reading the screen, and reads the pane through that client, three round trips
each time it wakes. Output already printed is a poll's best case, found by its
first capture. A poll pays instead for every interval the output takes: a capture,
which is a tmux process, every 50 ms, and up to 50 ms of latency after the
output appears. Delayed output sleeps 250 to 290 ms in turn, so the polls land
at every point of their interval, as they do against output nothing
synchronizes with them.

In the [hosted record](runs/2026-10-04-tmux-3.7c-fsharp.md), output already
printed took 6.3 ms by polling, 11.2 ms through a wait, and a median of 5.9 ms
through a wait whose client was held. Delayed output took a median of 323 ms
by polling, 283 ms through a wait and 277 ms with the client held; the waits
started no tmux process while they slept, where the poll started one every
50 ms. `Pane.run`, which also returns the exit status, took 34 ms for a
command that printed at once and 306 ms for one that printed late. Read the
screen once with `Pane.capture` when the output is already there, wait when
it is still to come, and hold the client for a series of waits.

## F# live mirror

[`FSharpMirrorBenchmarks`](../../benchmarks/LibTmux.Benchmarks/FSharpMirrorBenchmarks.cs)
mirrors a server of one or sixteen sessions with four windows each, renames a
window, and waits with `Mirror.waitUntil` until a view shows the new name. The
baseline captures the same server to pane depth, which is what the mirror does
on each announcement. The difference between the two is the command, tmux's
announcement and the publish; the capture is the part that grows with the
server. Setup fails unless the mirror publishes a renamed window, and the
[regression gate](#regression-gate) bounds the rename at 1.65 captures.

In the [hosted record](runs/2026-10-04-tmux-3.7c-fsharp.md) a rename seen
through the mirror took 16.9 ms against 13.2 ms for a capture of one session,
1.28 captures, and 57.1 ms against 56 ms for sixteen sessions, 1.02. The
capture allocated 2.4 MB for one session and 18 MB for sixteen, so a busy
large server spends most of a mirror's cost on captures.

## Hosted runs

The `benchmarks` workflow runs every F# class on a GitHub-hosted runner
against a tmux built from source, records the run with
`scripts/benchmarks/record_fsharp.py`, and uploads the record for comparison with
those under `runs/`. It runs when a push changes what is measured or how it
is recorded, and on dispatch for a chosen tmux version:

```console
$ gh workflow run benchmarks.yml -f tmux=3.3a
```

## Regression gate

Absolute timings are not gated in CI: the same case moves by more than half
between runs on one machine, so a threshold loose enough to pass would catch
nothing. Four things are gated instead:

- An integration test counts the tmux processes a pushed-down query starts and
  the rows tmux returns through the connection interceptor, and fails when a
  listing stops narrowing.
- The `benchmarks` workflow compares routes measured in the same run: pushdown
  must be at least three times as fast as listing everything and filtering
  locally, and allocate less managed memory per operation, as BenchmarkDotNet's
  memory diagnoser counts it. Every recorded host clears both by far, 4 to 9
  times as fast with 10 to 30 times fewer bytes allocated, so a failure means
  pushdown stopped narrowing rather than a noisy runner. The rows tmux sends
  are counted by the integration test above, not here.
- The same workflow fails a run in which a rename seen through a mirror costs
  more than 1.65 snapshot captures of the same server. The workstation and
  the hosted runner measured 1.02 to 1.35, since each rebuild is one capture;
  a mirror made to capture twice per change measured 1.86 with sixteen
  sessions and 2.39 with one. Records made before the mirror benchmark carry no mirror
  class and pass this check.
- It also fails a run in which reading a pane's flood through the watch costs
  more than 1.6 times reading every event by hand. The workstation and the
  hosted runner measured 0.95 to 1.13; a watch made to list the panes on each
  output event measured
  2.33 for 20,000 lines and 1.32 for 1,000, too few events to show it. Records
  made before the flood benchmark pass this check.

Check a record with:

```console
$ uv run scripts/benchmarks/record_fsharp.py \
    --gate docs/benchmarks/runs/2026-10-04-tmux-3.7c-fsharp.json
```

## Control stream probe

[`StreamingProbe`](../../benchmarks/LibTmux.Benchmarks/StreamingProbe.cs)
records raw NDJSON from an owned tmux server. It measures pane-output latency
and throughput for exact payloads between start and end markers. Separate rows
measure notification-buffer overflow and pending-reader disposal. Allocation
and retained-heap figures cover the probe process, not only the stream buffer.
The run row names the source commit and whether the checkout was clean; a
failed Git lookup leaves the commit empty and marks it unclean.

```console
$ dotnet run \
    --project benchmarks/LibTmux.Benchmarks \
    --configuration Release \
    --framework net10.0 \
    -- \
    --stream-probe artifacts/benchmarks/stream.ndjson
```

`--stream-probe-smoke` runs one sample of each scenario. The full probe writes
twenty measured samples for each payload, with two warmups, and five samples
each for overflow and disposal. It has an eight-minute deadline and writes a
failure row for an error during a sample; setup errors stop the run before a
sample row exists. A buffer has a capacity in events, so
the overflow row uses a burst of rename notifications; it is not a pane-output
loss measurement.

Record a complete run with the shared NDJSON recorder:

```console
$ uv run python scripts/benchmarks/record_topology.py \
    --probe stream \
    --input artifacts/benchmarks/stream.ndjson \
    --output artifacts/benchmarks/stream.record.json
```

The record retains the raw file's SHA-256, source commit, clean-tree status,
host and runtime, and median, p95, and p99 for each measured stream metric.
Warmups stay in the raw file but do not enter the distributions. The recorder
rejects failed, missing, or reordered samples. Dirty runs require
`--exploratory` and equal source-tree fingerprints captured before and after
the probe; they remain exploratory evidence. Smoke runs report observations
without percentiles.

## A warning worth keeping

The first version of this benchmark discarded five warmup samples. Cases run in
order, and five was not enough to outlast the runtime tiering up and the tmux
binary reaching the page cache, so the first case to run absorbed the cost. That
made chaining one command measure *slower* than chaining fifty — reproducibly,
across two independent runs, which is exactly what makes an artefact convincing.
It reached the README as a table saying fifty commands were faster than one.

Forty warmup samples fixed it. The lesson is in
[`ModeBenchmarkConfig`](../../benchmarks/LibTmux.Benchmarks/ModeBenchmarkConfig.cs):
a result that cannot be true is not a finding, however many times it reproduces.
