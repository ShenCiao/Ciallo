# Command line

Open one `.ciallo` file using its path or `--open FILE`. Use `--help` for the complete list of switches and subcommands. From `Ciallo/`:

```sh
dotnet run --project Ciallo.csproj -- "drawings/My sketch.ciallo"
dotnet run --project Ciallo.csproj -- --help
```

`--factory-startup` uses built-in preferences, brushes and workspace without reading or saving those settings; `--user-data-dir DIR` selects a separate profile. For renderer tracing see [diagnostics](diagnostics.md).

`--debug-info` prints the configuration, execution mode, packaged GC, Zafiro status and graphics device when the desktop window opens. The GC label describes the build, not a measurement of the running collector.

`render` exports one PNG. `--frame N` selects the timeline frame; `--benchmark-iterations N` additionally times repeated renders of that frame. See [rendering](rendering.md) for sequence and gallery export.
