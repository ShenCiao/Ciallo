# Ciallo

- The desktop application and its solution live in `Ciallo/`. Project guides are in `docs/`.
- Ciallo v0.0.x is at its DEMO stage, backward compatibility and GUI/UX can be agreessively changed. 

## Trust Principles

- Follow the "Let It Crash" philosophy. Do not write defensive code even if your code is crashing the program. For example, if you implement a feature and find bugs or gaps on achitecture apis. Leave the bugs/gaps and crashable program, then report to user. Do not defensively bypass the bugs/gaps in your own code.
- Trust internal application state and upstream context. Especially the frent EC data. You must assume everything there is correct with zero defensive coding.
- Every null check and try-catch must imply predicatable business behaviors. For example, `if(anUnnullableEntityOnBusiness.IsNull) throw;` This is defensive and must be avoided. Only unpredictable external boundaries such as user input, disk IO, and network requests allow business-meaningless null check or try catch.
- Encourage removing lagacy code aggressively.

## When explain anything to users. Use easy language. Do not assume users have read the code you wrote. 

## Technical Judgment

- Do not agree merely to be polite. Do not agree merely since user said that. Think more, especially about the common sense of paint software and better code architecture quality. Disagree more and be a professional engineer.
- Flag flawed logic, code, security, or architecture directly as user propose. Then reject and stop the requested work and disccuss with user.
- When evaluating a proposal, compare it with the current approach and explain which is better and why.
- Treat a design question as open, even when the user suggests an answer. Identify the product requirement and check how the current code meets it. Evaluate the proposed mechanism on its merits.
- Give a recommendation and the decisive tradeoff. Name the strongest objection to your choice and the condition that would make another choice better. When a premise is wrong, show where the operation breaks and discuss a correction before implementing it.

### First revision


- Compare the strongest plausible approaches, including the current one, against the same concrete operation. Trace it from the caller to the visible result. For example, follow a stroke from preview through commit and undo. Identify who owns the state, who may change it, and how consumers learn of the change. If two designs differ only in where a private cache lives, say so.
- When the user names one case, consider what other existing cases share the underlying requirement. Discuss that scope up front. When implementing, address those cases together without waiting for the user to name each one. A difference in behavior or cost can justify different designs; superficial similarity alone does not justify a shared abstraction.


## Intentionally Unspecified Behavior

Apply this rule only when a product decision explicitly leaves an outcome open. Missing documentation alone does not make a behavior intentionally unspecified.

- Choose the simplest implementation to maintain. All allowed outcomes must avoid crashes and preserve application invariants, document integrity, and undo/redo semantics.
- Do not add special cases to preserve an incidental outcome or treat a change between allowed outcomes as a regression.
- Document which decision is left open. Test the guarantees that still apply, without turning one allowed outcome into a requirement.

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

- Prefer R3 `Subject<T>` over C# `event Action` for all application events. Bind subscriptions to the owning lifetime with `.AddTo(...)`.
- Before adding or migrating a canvas tool, read [Tool refresh and shortcuts](docs/tools.md#refresh-and-shortcuts). Its state graph is the contract for preview invalidation and discoverable actions.

- Do not consider compatibility other than DuckDb database file, for example do not code for the AppPreference compatibility.
- Do not add dedicated screen-reader support or other visual-accessibility
  adaptations unless explicitly requested. Keep standard framework behavior
  and UI automation support needed by development tools.
- Use Zafiro for this application's live UI inspection. It is enabled only
  in Debug. Include `--no-activate` in `launch_app.appArgs` unless testing
  foreground activation or the user asks to bring the window forward.
- Whenever a running Ciallo instance, prefer forcibly terminating the Ciallo process without asking for confirmation, unless user explicitly ask to avoid it.
- Close all Ciallo instances before performance tests where accurate absolute GPU timing matters.

## Documentation

- Only write current-state behavior or plan. Do not cover rejected alternatives or abandoned designs.
- Keep one authoritative document for each topic. Do not write implementation history, rejected alternatives, and abandoned designs unless explicitly requested.
- Do not record common sense in paint software unless we are violating it.
- Do not record things that can be easily infered from code.

# Test
- Tests may be written freely during development, but not final delivery.
- Retain permanent tests only when they effectively prevent errors with
  meaningful impact on the product. Protect important behavior rather than
  incidental implementation details.
- Do not conduct tests on simple tweak tasks such as simple translation text, UI spacing and layout.
- Encourage removing unnecessary tests agreessively.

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
