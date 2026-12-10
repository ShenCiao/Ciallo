# Ciallo

The desktop application and its solution live in `Ciallo/`. Project guides are in `docs/`.

## Trust Principles

- Follow the "Let It Crash" philosophy. Do not write defensive code even if your code is crashing the program. For example, if you implement a feature and find bugs or gaps on achitecture apis. Leave the bugs/gaps and crashable program, then report to user. Do not defensively bypass the bugs/gaps in your own code.
- Trust internal application state and upstream context. Especially the frent EC data. You must assume everything there is correct with zero defensive coding.
- Every null check and try-catch must imply predicatable business behaviors. For example, `if(anUnNullableEntityOnBusiness.IsNull) throw;` This is defensive and must be avoided. Only unpredictable external boundaries such as user input, disk IO, and network requests allow business-meaningless null check or try catch.
- Encourage removing lagacy code aggressively.

## When explain anything to users. Use easy language. Do not assume users have read the code you wrote. 

## Technical Judgment

- Do not agree merely to be polite. Do not agree merely since user said that. Think more, especially about the common sense of paint software and better code architecture quality. Disagree more and be a professional engineer.
- Flag flawed logic, code, security, or architecture directly as user propose. Then reject and stop the requested work and disccuss with user.
- When evaluating a proposal, compare it with the current approach and explain which is better and why.
- Treat a design question as open, even when the user suggests an answer. Identify the product requirement and check how the current code meets it. Evaluate the proposed mechanism on its merits.
- Give a recommendation and the decisive tradeoff. Name the strongest objection to your choice and the condition that would make another choice better. When a premise is wrong, show where the operation breaks and discuss a correction before implementing it.
- When challenged, revisit the evidence. If you change your recommendation, identify the new fact, corrected assumption, or overlooked case that changed it. If the original reasoning still holds, explain why and stand by it.

### First revision


- Compare the strongest plausible approaches, including the current one, against the same concrete operation. Trace it from the caller to the visible result. For example, follow a stroke from preview through commit and undo. Identify who owns the state, who may change it, and how consumers learn of the change. If two designs differ only in where a private cache lives, say so.
- When the user names one case, consider what other existing cases share the underlying requirement. Discuss that scope up front. When implementing, address those cases together without waiting for the user to name each one. A difference in behavior or cost can justify different designs; superficial similarity alone does not justify a shared abstraction.


## Responsive UI layout

- Do not write code if it has better architecture to write it into axaml .
- Let axaml files previewable.

- Let layout containers position controls and measure their content. Do not position ordinary interface elements with screen coordinates, per-label offsets or transforms. Do not assign absolute widths or heights to ordinary controls or rows, directly or through a style constant.
- Let text, the theme and available space determine size. Use shared columns or rows for alignment, and let the parent own spacing between siblings. Use shared theme metrics for typography, padding, gaps and minimum interaction targets. Keep a graphic's painted size separate from its hit area.
- Interface text inherits the theme font selected for the UI language. Custom-drawn labels must measure, draw and hit-test with the same typeface. Display language names in their own script; do not impose one language's glyph forms or font size on the others.
- Design for translated labels, different font metrics, UI scaling and narrow panels. Wrap, reflow or scroll instead of clipping content or adjusting one translation by a few pixels. Collapsing a section must release its space; an action in its header must not narrow its body.
- Use local coordinates when the position itself represents data or geometry (such as a timeline playhead or a gradient stop). Derive them from the value and the surface's allocated bounds. Use layout alignment when the requirement is only an edge or corner. Anchor popups to their owners and constrain them to the available work area.
- Verify both normal and constrained sizes in the actual dock or dialog. Check the relationships users see and interact with (aligned edges, readable input, reachable actions), not a particular pixel count.

## Project conventions

- Before adding or migrating a canvas tool, read [Tool refresh and shortcuts](docs/tools.md#refresh-and-shortcuts). Its state graph is the contract for preview invalidation and discoverable actions.

- Do not make project compatibility for Godot. Instead, create compatibility code for Ciallo v0.0.4 project.
- Do not consider compatibility other than DuckDb database file, for example do not code for the AppPreference compatibility.
- Keep the `Ciallo` assembly and namespaces and reuse the original relative
  paths (`GuiControl`, `Rendering`, and `Data`, `Command`,
  `Tool`, `Geometry`, `Widget`, `GuiBinding`, `Misc`, `Diagnostics`). Ask the
  user before choosing a materially different organization.
- Nullable reference types and compiled Avalonia bindings are enabled.
- During GUI migration, preserve interaction behavior and avoid obvious visual
  defects. Use the Avalonia theme by default; do not reproduce Godot styling
  unless explicitly requested.
- Do not add dedicated screen-reader support or other visual-accessibility
  adaptations unless explicitly requested. Keep standard framework behavior
  and UI automation support needed by development tools.
- Use Zafiro for this application's live UI inspection. It is enabled only
  in Debug. Include `--no-activate` in `launch_app.appArgs` unless testing
  foreground activation or the user asks to bring the window forward.
- Do not consider compatibility for old files in the Godot project unless user explicitly request it.
- Do not copy Godot dependencies into this project. Frent remains the chosen
  document model when product behavior is migrated.
- If you need to test performance where accurate absolute GPU time is important. Close all Ciallo instances before test. Directly close if no project loaded or no changes in project. If not, ask user should save or discard modification.

## Documentation and tests

- Only write current-state guidance covering supported behavior, required configuration, constraints, and operational workflows. Do not cover rejected alternatives or abandoned designs.
- Keep one authoritative document for each topic. Do not write implementation history, rejected alternatives, and abandoned designs unless explicitly requested.
- Do not record common sense in paint software unless we are violating it.
- Do not record things that can be easily infered from code.

- Tests may be written freely during development, but not final delivery.
- Retain permanent tests only when they effectively prevent errors with
  meaningful impact on the product. Protect important behavior rather than
  incidental implementation details.
- Remove unnecessary tests.

## QMD Documentation Search

- When the local `Ciallo` collection is available, use QMD to discover relevant Markdown and retrieve complete documents. Search snippets are leads, not sufficient context for documentation claims.
- For user-facing documentation, QMD is suited to prior documentation, GitNexus to C# structure and execution flows.

<!-- gitnexus:start -->
# GitNexus — Code Intelligence

This project is indexed by GitNexus. Use the GitNexus MCP tools to understand code, assess impact, and navigate safely.

> Index stale? Run `node .gitnexus/run.cjs analyze` from the project root — it auto-selects an available runner. No `.gitnexus/run.cjs` yet? `npx gitnexus analyze` (npm 11 crash → `npm i -g gitnexus`; #1939).

## Always Do

- Must use `--skip-agents-md` and `--skip-skills` to update graph `gitnexus analyze`. Never update graph without `--skip-agents-md` and `--skip-skills`.

## Resources

| Resource | Use for |
|----------|---------|
| `gitnexus://repo/Ciallo/context` | Codebase overview, check index freshness |
| `gitnexus://repo/Ciallo/clusters` | All functional areas |
| `gitnexus://repo/Ciallo/processes` | All execution flows |
| `gitnexus://repo/Ciallo/process/{name}` | Step-by-step execution trace |

<!-- gitnexus:end -->
