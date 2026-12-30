# Tools

Executables: the editor, the cook, the exporter, the MCP host, the crash collector.

## Diligent.Tools.CrashServer: the crash collector

Every tool here runs under the crash watcher. A watched program writes its log to `Logs/` in the
user data folder (`%LOCALAPPDATA%\Diligent` on Windows, `~/.local/share/Diligent` on Linux), and
when it crashes the watcher writes, beside the dump in `Crashes/`, a report (`.report.txt`: how it
ended, the unhandled exception with its stack and crash note, the crashed thread's frames on Linux,
and the log's first and last lines) and its metadata (`.crash.json`).

The collector keeps the reports of every machine on the local network in one place. Run it on one
machine:

```
dotnet Bin/bin/Diligent.Tools.CrashServer/debug/Diligent.Tools.CrashServer.dll [--port 7406] [--data <dir>]
```

It prints the line each sending machine puts in `crash-server.json` in its user data folder,
`{"server": "<host>:7406", "token": "<token>"}`; `DILIGENT_CRASH_SERVER=<host>:<port>` with
`DILIGENT_CRASH_TOKEN` does the same for one run, and `DILIGENT_CRASH_SERVER=off` sends nothing.
A machine that names no collector sends nothing. After a crash the watcher sends the report and the
dump, gzipped, and a report it could not send goes on the next start; a `.sent` file beside a report
names its id at the collector. The page, `http://<host>:7406/`, lists the crashes newest first and
groups them by signature (the program, how it ended, the exception's type and its top frames).

It speaks plain HTTP and serves its pages to anyone who can reach it: a local network only, and the
port opened in the collecting machine's firewall for that network alone.

## perf-scenes.sh: the renderer's measured scenes

`Code/Tools/perf-scenes.sh <label>` runs the stress scenes the performance pass compares
(`Documentation/Specs/performance-pass.md`) in the Release build and prints a table of frame and
GPU time, the recording scopes, draws and binds: unique, shared, masked and multi-material spheres,
skinned characters, each on the retained mesh scene and on per frame extraction, and one run with
GPU validation. Build `Diligent.Samples.RenderStressTest` and `Diligent.Samples.AnimStressTest` in
Release first; results land in `.test-scratch/perf/<label>/`. `PAUSE=30` waits that many seconds
before each scene, for a machine that runs hot.
