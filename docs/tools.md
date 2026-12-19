# Adding a canvas tool

## Refresh and shortcuts

Declare **what changed** and **which active state cares** in `ConfigureStateMachine`. Keyboard shortcuts and AXAML edit the same property; neither calls an interactor to redraw.

| Change | Declaration | Result |
| --- | --- | --- |
| A fact used by Hover changes | `PermitReentry(Trigger.VersionChanged)`, `PermitReentry(() => Selection.SelectedShapes)` or `PermitReentry(() => Boundaries.Changed)` | `End` removes this activation's display; `Start` builds it from current facts. Keep user intent that must survive (e.g. accepted Bézier handles) outside Hover. |
| Live tool parameters change during capture | `InternalTransition(Trigger.ToolParametersChanged, _ => Paint.RefreshPreview())` | Rebuild the preview from existing samples/anchors without restarting the gesture. `[DataMember]` reactive parameters of the active tool generate this trigger. Parameters fixed on press stay fixed. Hover can opt into the same trigger with `PermitReentry`. |
| A local shortcut becomes available | `InternalTransitionIf(Trigger.Press(AppHotkeys.Edit.Redo), _ => CanRedo, Redo)` | Dispatch checks `CanRedo` before running `Redo`. |

A property factory binds on entry (return `null` to omit a dependency, e.g. topology when snapping is off). A reactive property's initial value is read by `Start`; a change-only `Observable<Unit>` delivers its first event. During a graph action or history write, refresh happens once after the action settles, on the same activation only. Conditions that invalidate a captured gesture, such as replaced trim topology, **cancel** instead of refreshing. `Moving` is only for real pointer samples.

## Tool registration

1. Declare an `InteractionScope` with `[RegisterState]`. Declare its direct children with `[Substate]`; use `[StateAccess]` to reference another registered state without parenting it. Graph references must be writable from the generated graph (e.g. an `internal` field). Define transitions in `ConfigureStateMachine`. Implement `ILayerDependent` if the scope requires particular selected layers. Its predicate receives a nonempty snapshot.
2. Give each independently selectable tool a `ToolId`. Map it to the generated graph instance in `ToolRouter.Resolve`. Declare the button and icon in `ToolPanel.axaml`, connect the button to its ID in `ToolPanel.axaml.cs`, and key its localized title in `ToolNames.axaml` by the same ID. Optional shortcuts go in `ToolShortcuts.Bindings`, which also supplies tooltips.
3. For saved parameters, make the registered class `partial` and `[DataContract]`. Declare `[DataMember]` properties of type `BindableReactiveProperty<T>` with their defaults on the class. Register new value types in `Ciallo.UserData.AppJson` with `[JsonSerializable(typeof(T))]`. The application graph uses the preference-owned tool instance directly. Acquire document/layer resources in `OnActivated` and release them in `OnDeactivated`. Override `IsValid` for constraints on external preference data.
4. For an editor, add a standalone `*.ToolProperties.axaml` rooted in `<DataTemplate x:Class="Ciallo.GuiControl.YourToolProperties" DataType="t:YourTool">`. Both `x:Class` and `DataType` must be unique among standalone property templates; filenames do not select or order views. Bind to the active instance (e.g. `Radius.Value`). Put `ActiveSubstatePresenter` at the desired layout position **only** when showing child UI. Its inline typed templates take precedence over a standalone template for the active direct child. Without a match, the slot collapses. Each document creates its tool and substate editors on first use. Switching changes visibility and reuses the mounted controls until the document closes. An ordinary tool needs no view registration or code-behind.

See [property editors](property-editors.md) for row layout and optional editors.

### Modes and temporary tools

- If a mode changes how the current tool starts a gesture, bind its editor directly to the tool's `Mode.Value`. It is not a routing input.
- If a mode selects a different `InteractionScope` under one `ToolId`, declare it as a `[DataMember]` on the handwritten `ToolPreferences` partial class, bind it in `ToolSelectionEditor.axaml`, and observe it in `ToolRouter.Bind` for that ID. Resolve the choice in `ToolRouter.Resolve`. The selector remains available even when no selected layer accepts the tool.
- For a temporary tool, declare a `TemporaryTool` in `TemporaryTools` (`graph => graph.YourTool`), use it as the title key in `ToolNames.axaml`, and pass it to `ToolRouter.Select` or the menu's `ActivateTool` command parameter. Temporary tools share the cog slot, can run without selected layers, and leave the saved regular tool unchanged. Selecting a regular tool or changing documents clears the temporary tool.

**Edit → Resize document**: drag inside to move the paper, or drag a corner or edge midpoint to resize about the opposite corner or edge. Alt resizes about the center and Shift constrains proportions. The anchor in Tool Property applies only to numerical changes. Release commits one edit; cancel discards the current drag. Moving the paper does not move any drawing.

**Edit → Simplify paths** includes hidden layers. Entire document includes unexposed cels; Current frame edits the exposed cels in place, including their uses on other frames. Selected layers includes descendants of folders and tracks, regardless of shape selection. The input canvas previews visible paths, not regenerated vector-fill regions. Those regions update when the edit is applied.

## Interaction lifecycle

`CurrentTool` is the active scope; `CurrentInteraction` is the leaf (often a hover). `IsCapturing` describes the logical gesture, not whether Avalonia still holds a pointer button. There is one `InteractionManager` and one graph for the application. During capture only the initiating canvas accepts input, including shortcuts and camera navigation; other views continue rendering.

For a drag such as `TrimInteractor`, declare completion on the **source** state:

```csharp
sm.Configure(Trim)
    .PermitEnd(Trigger.Release(MouseButton.Left), Hover)
    .PermitStandardExits(Hover);
```

The active leaf gets first refusal on shortcuts declared with `Trigger.Press` or `Trigger.Release`, followed by its parents. A capture consumes unclaimed keys before toolbar and document shortcuts. The canvas sends tool input through `InteractionManager.Dispatch…`; tool code measures screen-space tolerances with `DistanceInPixels` on the input canvas.

`PermitStandardExits` finishes on Confirm and cancels on the configured Cancel action or input capture loss. An ordinary `Permit` out of a `CapturingInteraction` cancels, as does leaving the tool. A multi-click interaction can omit the release edge: its `OnMouseButton` receives unbound buttons after graph routing, and it can `Fire` its own completion trigger. `BeforeSourceExit(source, exit)` lets the proposed destination read transient data before cleanup. Use `exit` to distinguish accepted handles from the pre-drag handles; it is the same decision that selects `End` or `Cancel`.

`Start` receives the entry cursor. `Moving(ToolCursor)` receives the current sample. Implement `IMotionHistory` when the trajectory matters: its `Moving(ReadOnlySpan<ToolCursor>)` receives the ordered batch instead, including pressure changes without a position change. During capture, each physical button edge supplies its position and pressure before its trigger is routed, even when release is the only sample at the final location. `RefreshCursor` reevaluates a stationary pointer after modifier or camera changes and never adds a sample. Confirm does not synthesize motion.

Release previews in `End` or `Cancel`. Return the document edit from `End`: the manager executes it with the old interaction inactive and **before** the next `Start`. Layer or tool changes raised by the edit are resolved first; the proposed hover might never start. Do not use the returned action to call into the destination. `Cancel` normally returns `null`; selection rollback belongs to the selection tool.

During playhead scrubbing and playback the timeline holds `SelectionManager.IsPlayingOrScrubbing` until the final frame and layer selection (or rollback) are visible. Interaction pauses; the mounted property editor is left untouched. On resume, read the settled document in `Start`, even if the selected layer did not change. Old interactions finish before the document retains shapes belonging to the settled layer set; exposure and the active tool do not determine selection membership.

## Selection queries

`Picking` queries the current input canvas. When input switches canvases within a document, the tool scope and edited handles survive; routing re-enters the hover interaction on the new scene and moves registered hit sources. A drag retains its input canvas. See [scene placement and editable fields](renderer-interface-design.md) for the drawing rules. Register a source for its lifetime and submit its current geometry **front to back**. Use a stable source name. Higher source priorities win; equal priorities use ordinal source name, not registration time. Document shapes follow paint order within their source. Input geometry is independent of rendered overlays. A source can use `test.SearchBounds` to cull candidates and stop when `test.Done` is true.

```csharp
using var registration = RegisterHitSource(new HitSource(50, "ruler.horizontal"),
    HitChannel.Guides | HitChannel.Snap, test => test.GuideLine(guideId, origin, Vector2.UnitX));
var underPointer = picking.Hits(HitQuery.At(position));           // opaque targets, front to back
var first = picking.First(HitQuery.At(position, tolerancePixels: 3));
var snap = picking.First(HitQuery.Near(position, radiusPixels: 8)); // nearest position, in document units
picking.Collect(HitQuery.Window(bounds), reusableResults);       // only fully enclosed document targets
```

`At` (including tolerant clicks), `Crossing` and `Window` rank by front order. `Near` sorts by distance to the submitted geometry, using front order for ties. Each accepted submission represents one target; a multi-segment path or triangulated fill is one submission. Use separate geometry for a snap feature when its ideal location differs from its clickable footprint. A guide that should only attract the pointer registers on `Snap`, not `Guides`. Filter by channels, by a particular source (`From`), or by accepting/rejecting individual hits. Point and proximity hits return a document position, distances are physical viewport pixels, and parameterized paths also return a path parameter. Area hits do not invent a contact point.

The selection marquee uses `Crossing` with a document-axis-aligned rectangle, even when the camera is rotated. Its source excludes unexposed cels, onion skins and viewport previews. A vector-fill marker is picked at its screen-sized seed, not anywhere inside its generated face.

Choose **Actual coverage** to pick painted strokes and filled polygon interiors (excluding holes). In **Stroke centerline / polygon outline** mode, only the stroke centerline or the polygon boundary (including hole edges) is pickable within the configured radius, default 6 physical viewport pixels at any zoom. A click deep inside a fill passes through to the next selectable item. Hover, click, marquee and initiating a move use the same hit area. Transform handles have independent hit regions.

## Brushes and the application library

A document brush's eye applies to all layers, frames, canvases and exported artwork. It does not change stroke topology, including the boundaries of vector fills. New brushes and library imports start visible. Painting with a hidden brush reveals it during the gesture; committing records the reveal and the artwork together, and cancelling leaves the document unchanged.

When a layer and its mask are both selected, which one wins a point hit where their shapes overlap is intentionally unspecified.

Point and marquee queries skip shapes using hidden brushes. Hiding a brush preserves the selection and does not lock shapes against editing. Selection by brush still includes them. The immediate refresh of existing hover highlights, handles and marker guides when visibility changes is intentionally unspecified.

When the Selection tool replaces a brush in a mixed selection, it applies the chosen brush to compatible shapes. How it handles shapes of an incompatible type is intentionally unspecified.

Open **Settings → Brush library…** with or without a document. Drag within a list to reorder. Across lists, drop in the center of an item to replace its settings without changing existing strokes’ brush references; drop at an edge to insert a copy. New documents copy the first application brush if the library is nonempty. The library saves independently of project files on normal exit; factory startup does not load or save it.

The brush editor has its own preview camera. Scroll to zoom, middle-drag to pan, and double-middle-click to reset. In poly-cubic drawing, drag each anchor to set its tangent; click the start to close or confirm with Enter. Between anchors, Undo/Redo edits the path, and Alt+wheel adjusts the last outgoing handle.
