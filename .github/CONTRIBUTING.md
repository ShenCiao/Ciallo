# Ciallo Contributing Guide

## How to build

Install Git LFS and the .NET SDK selected by `Ciallo/global.json`. macOS also needs Xcode command-line tools for the native Metal bridge. From the repository root:

```sh
git lfs pull
cd Ciallo
dotnet restore Ciallo.sln
dotnet run --project Ciallo.csproj
```

Open the repository root (the folder containing `README.md` and `.vscode/`) in VS Code. Press `F5` with **Debug** to build and launch the app, or use **Tasks: Run Test Task** to run the tests. The checked-in local NuGet feed supplies the native geometry and patched Avalonia packages; see [native geometry](../docs/native-geometry.md). For supported GPUs see [rendering](../docs/rendering.md). For application switches see [command line](../docs/command-line.md).

### MCP

Use Zafiro for UI inspection. On a fresh checkout, run `dotnet tool restore` in `Ciallo/`
to install the MCP server from the repository's tool manifest.

1. Call `list_apps`. To inspect an existing Ciallo session, connect to its PID if needed.
2. To launch the current source, call `launch_app` with the following arguments.
   Set `projectPath` to the absolute path of `Ciallo.csproj` in your checkout.

   ```json
   {
     "projectPath": "C:/dev/Ciallo/Ciallo/Ciallo.csproj",
     "configuration": "Debug",
     "build": true,
     "appArgs": ["--no-activate", "--factory-startup"]
   }
   ```

3. Once connected, call `get_snapshot`. When finished, close your own launch
   with `close_app` and the `launchId` returned by `launch_app`.

`--no-activate` preserves foreground focus on Windows. `--factory-startup` uses
built-in preferences and the default dock layout, without reading or writing either.
The last edited workspace is saved in `WorkspaceLayout.json` in the user data directory,
separately from projects and other preferences. To test persistence,
replace `--factory-startup` with `--user-data-dir` and an absolute scratch
folder path as two separate entries in `appArgs`.

## Making a contribution

Ciallo uses `dev` for daily integration and `main` for formal releases.

1. Create a feature branch from `dev` using `<your-name>/<feature-topic>`, for example `alice/brush-preview`.
2. Try the changed behavior in Ciallo and run the relevant [tests](#testing).
3. Open a PR targeting `dev`. Describe what changed and how you checked it.

Urgent fixes to the latest stable release follow the [hotfix procedure](../docs/releases.md#hotfix-releases).

## Architecture

The Frent document model, undo history, tool interactions and renderer live under `Ciallo/`. See [document data](../docs/document-data.md), [commands](../docs/commands.md), [canvas tools](../docs/tools.md) and [rendering](../docs/rendering.md).

## Testing and sharing builds

See [tests](../docs/testing.md) and [distribution workflows](../docs/releases.md).
