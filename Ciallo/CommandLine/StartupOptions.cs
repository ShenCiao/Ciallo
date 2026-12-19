using System.CommandLine;
using System.Globalization;
using Avalonia;
using Ciallo.Data;
using Ciallo.Imaging;
using Ciallo.UserData;

namespace Ciallo.CommandLine;

internal sealed record StartupOptions(bool FactoryStartup = false,
    bool DebugInfo = false, string? Language = null, Size? WindowSize = null, bool NoActivate = false,
    string? DocumentPath = null, bool Dx11Validation = false, bool Dx11BreakOnError = false)
{
    public static int Invoke(string[] args, Func<StartupOptions, int> run)
    {
        var directory = new Option<string?>("--user-data-dir")
        {
            Recursive = true, HelpName = "DIR", Description = "Use DIR for user data (created if needed)."
        };
        directory.Validators.Add(result =>
        {
            if (result.Tokens.Count != 1) return; // Arity errors are reported by the parser.
            var path = result.Tokens[0].Value;
            if (string.IsNullOrWhiteSpace(path) || (path.StartsWith('-') && !args.Contains($"--user-data-dir={path}")))
                result.AddError("--user-data-dir requires a directory. For names starting with '-', use --user-data-dir=DIR.");
        });
        var trace = new Option<bool>("--trace-render") { Arity = ArgumentArity.Zero, Description = "Trace rendering for 60 seconds." };
        var view = new Option<int>("--trace-viewport") { Description = "Limit render tracing to a viewport ID (0 = all)." };
        var validation = new Option<bool>("--vulkan-validation") { Arity = ArgumentArity.Zero, Description = "Require Vulkan validation and log driver messages." };
        var dx11 = new Option<bool>("--dx11-validation") { Arity = ArgumentArity.Zero,
            Description = "Require D3D11/DXGI debug layers on the Windows desktop and log their messages." };
        var dx11Break = new Option<bool>("--dx11-break-on-error") { Arity = ArgumentArity.Zero,
            Description = "Enable DX11 validation and break on errors/corruption (native debugger required)." };
        view.Validators.Add(result => { if (result.GetValue(view) < 0) result.AddError("Viewport ID cannot be negative."); });
        var factory = new Option<bool>("--factory-startup") { Arity = ArgumentArity.Zero,
            Description = "Use default preferences, brushes and workspace without loading or saving them." };
        var debug = new Option<bool>("--debug-info") { Arity = ArgumentArity.Zero,
            Description = "Print build, runtime, Zafiro and graphics information and keep running." };
        var noActivate = new Option<bool>("--no-activate") { Arity = ArgumentArity.Zero,
            Description = "Show the main window without requesting keyboard focus at startup." };
        var language = new Option<string?>("--language") { HelpName = "CODE",
            Description = "Override the UI language for this run." };
        language.AcceptOnlyFromAmong(StringComparer.OrdinalIgnoreCase, [.. Preference.SupportedLanguages]);
        var size = new Option<Size?>("--window-size") { HelpName = "WxH",
            Description = "Start windowed at this client size in logical pixels.",
            CustomParser = result =>
            {
                var parts = result.Tokens.Single().Value.Split('x', 'X');
                if (parts.Length == 2 && Dimension(parts[0], out var width) && Dimension(parts[1], out var height))
                    return new Size(width, height);
                result.AddError("--window-size requires two positive integers, e.g. 1280x820.");
                return null;
            }
        };
        var file = new Argument<string?>("FILE") { Arity = ArgumentArity.ZeroOrOne, Description = "Document to open at startup." };
        var open = new Option<string?>("--open") { HelpName = "FILE", Description = "Open one document at startup." };
        var command = new RootCommand("Start Ciallo.") { file, open, directory, trace, view, factory, debug, language, size, noActivate };
        if (OperatingSystem.IsWindows())
        {
            command.Options.Add(dx11);
            command.Options.Add(dx11Break);
        }
        else if (!OperatingSystem.IsMacOS()) command.Options.Add(validation);
        command.Validators.Add(result =>
        {
            var positional = result.GetResult(file);
            var named = result.GetResult(open);
            if (positional is { Tokens.Count: > 0 } && named != null)
                result.AddError("Specify one startup document, either FILE or --open FILE.");
            var tokens = named?.Tokens ?? positional?.Tokens;
            if (tokens is not { Count: 1 }) return;
            var path = tokens[0].Value;
            if (string.IsNullOrWhiteSpace(path))
                result.AddError("The startup document path cannot be empty.");
            else if (path.StartsWith('-'))
            {
                int separator = Array.IndexOf(args, "--");
                bool explicitPath = named != null ? args.Contains($"--open={path}") :
                    separator >= 0 && Array.IndexOf(args, path, separator + 1) >= 0;
                if (!explicitPath) result.AddError($"Unexpected option '{path}'. Use './{path}' for a filename starting with '-'.");
            }
        });
        var input = new Argument<string>("project");
        var output = new Argument<string>("png");
        var width = new Option<int>("--width") { DefaultValueFactory = _ => 1024 };
        var height = new Option<int>("--height") { DefaultValueFactory = _ => 1024 };
        var iterations = new Option<int?>("--benchmark-iterations")
        {
            Description = "After exporting, time N renders of the same frame (untiled images only).", HelpName = "N"
        };
        var atFrame = new Option<int?>("--frame") { Description = "Timeline frame (defaults to the saved playhead)." };
        var capture = new System.CommandLine.Command("render", "Render a document to a new transparent PNG using the native graphics backend.") { input, output, width, height, iterations, atFrame, trace, view };
        if (!OperatingSystem.IsMacOS()) capture.Options.Add(validation);
        capture.SetAction(r =>
        {
            int w = r.GetValue(width), h = r.GetValue(height);
            var n = r.GetValue(iterations);
            if (w < 1 || h < 1 || n < 1) { Console.Error.WriteLine("Image dimensions and benchmark iterations must be positive."); return 2; }
            return RenderPng(r.GetValue(input)!, r.GetValue(output)!, w, h, n, r.GetValue(atFrame));
        });
        command.Subcommands.Add(capture);
        var seqProject = new Argument<string>("project"); var folder = new Argument<string>("directory");
        var sw = new Option<int>("--width") { DefaultValueFactory = _ => 1024 }; var sh = new Option<int>("--height") { DefaultValueFactory = _ => 1024 };
        var sequence = new System.CommandLine.Command("render-sequence", "Export the playback range as numbered transparent PNGs.") { seqProject, folder, sw, sh, trace, view };
        if (!OperatingSystem.IsMacOS()) sequence.Options.Add(validation);
        sequence.SetAction(r => r.GetValue(sw)>0 && r.GetValue(sh)>0
            ? RenderPng(r.GetValue(seqProject)!, r.GetValue(folder)!, r.GetValue(sw),r.GetValue(sh),sequence:true) : 2);
        command.Subcommands.Add(sequence);
        var exchangeInput = new Argument<string>("project");
        var exchangeOutput = new Argument<string>("glb2dim");
        var exchange = new System.CommandLine.Command("export-glb2dim", "Export the current frame as a .glb2dim file for the web gallery.") { exchangeInput, exchangeOutput };
        exchange.SetAction(r =>
        {
            var path = r.GetValue(exchangeInput)!; var destination = r.GetValue(exchangeOutput)!;
            if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Exchange output must differ from the input document.");
            using var data = Diagnostics.AppLog.Operation("Document.Open", () => DuckDbProjectSerializer.Load(path));
            Ciallo.Prefab.EntityPrefab.RestoreForExport(data.Document);
            try { Rendering.RenderExchangeExporter.Save(data.Document, destination); return 0; }
            catch (NotSupportedException error) { Console.Error.WriteLine(error.Message); return 1; }
        });
        command.Subcommands.Add(exchange);
        command.SetAction(result =>
        {
            var code = result.GetValue(language);
            return run(new(result.GetValue(factory), result.GetValue(debug),
                Preference.SupportedLanguages.FirstOrDefault(value => value.Equals(code, StringComparison.OrdinalIgnoreCase)),
                result.GetValue(size), result.GetValue(noActivate), result.GetValue(open) ?? result.GetValue(file),
                result.GetValue(dx11) || result.GetValue(dx11Break), result.GetValue(dx11Break)));
        });
        var parsed = command.Parse(args);
        if (parsed.Errors.Count != 0)
        {
            foreach (var error in parsed.Errors) Console.Error.WriteLine(error.Message);
            Console.Error.WriteLine("Try 'Ciallo --help' for usage.");
            return 2;
        }
        if (parsed.Action != parsed.CommandResult.Command.Action)
            return parsed.Invoke();
        var selected = parsed.CommandResult.Command;
        if (selected != command)
        {
            foreach (var option in command.Options)
            {
                if (option.Recursive || selected.Options.Contains(option) || parsed.GetResult(option)?.IdentifierToken == null) continue;
                Console.Error.WriteLine($"{option.Name} is not supported by {selected.Name}.");
                return 2;
            }
            if (parsed.GetResult(file) is { Tokens.Count: > 0 })
            {
                Console.Error.WriteLine($"Place the input document after {selected.Name}.");
                return 2;
            }
        }
        if (OperatingSystem.IsWindows() && selected == command &&
            parsed.GetValue(dx11Break) && !Diagnostics.Dx11Validation.NativeDebuggerAttached())
        {
            Console.Error.WriteLine("--dx11-break-on-error requires a native Windows debugger. Use --dx11-validation alone for logging.");
            return 2;
        }
        try
        {
            if (parsed.GetValue(directory) is { } dir) AppPaths.UseDirectory(dir);
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Console.Error.WriteLine($"Ciallo: {error.Message}");
            return 2;
        }
        Diagnostics.AppLog.Start(AppPaths.UserDataDirectory, parsed.CommandResult.Command == command ? "Desktop" : parsed.CommandResult.Command.Name,
            parsed.GetValue(trace) || parsed.GetValue(view) > 0, parsed.GetValue(view), parsed.GetValue(validation));
        int code = parsed.Invoke(new InvocationConfiguration { EnableDefaultExceptionHandler = false });
        Diagnostics.AppLog.Stop(code);
        return code;
    }

    private static bool Dimension(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;
    private static int RenderPng(string project, string output, int width, int height, int? samples = null, int? selected = null, bool sequence = false)
    {
        using var gpu = Rendering.SharedGraphicsDevice.CreateStandalone();
        using var data = Diagnostics.AppLog.Operation("Document.Open", () => DuckDbProjectSerializer.Load(project));
        Prefab.EntityPrefab.RestoreForExport(data.Document);
        var job = PngExport.For(data.Document, output, width, height, sequence, selected);
        using var scene = new Rendering.CanvasScene();
        using var viewport = job.SetUp(data.Document, scene, gpu);
        var plan = PngTilePlan.For(viewport.Size, viewport.Presentation);
        using (var log = job.StartExport())
        {
            try { job.Write(job.Frames(viewport), gpu, plan); log.Complete(); }
            catch (Exception error) { log.Fail(error); throw; }
        }
        if (samples is { } count)
        {
            if (plan.Image == plan.Tile) Diagnostics.ViewportBenchmark.Measure(viewport, gpu, count);
            else Console.WriteLine("Skipped the full-viewport benchmark for a tiled export.");
        }
        return 0;
    }

}
