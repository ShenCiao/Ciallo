# Command line

Open one `.ciallo` file using its path or `--open FILE`. Use `--help` for the complete list of switches and subcommands. From `Ciallo/`:

```sh
dotnet run --project Ciallo.csproj -- "drawings/My sketch.ciallo"
dotnet run --project Ciallo.csproj -- --help
```

`--factory-startup` skips reading and writing user preferences; `--user-data-dir DIR` selects a separate profile. For renderer tracing see [diagnostics](diagnostics.md).
