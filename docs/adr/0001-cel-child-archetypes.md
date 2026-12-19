# Cel child archetypes

An archetype groups same-named direct children of folder cels within a track. Names starting with `_` or `!` are excluded. The archetype stores no settings: the panel displays one member, and batch actions edit the matching layers in one undoable command.

## Mask ownership and selection

A mask belongs to a layer, not to its archetype. Creating a cel inherits an empty mask with its enabled and inverted flags from the current cel or a child representative. Duplicating a cel copies its complete drawing, including masks, and remaps internal fill references. Reusing an exposure points at the original cel.

Whether the mask and its shapes remain selected after a transfer is intentionally unspecified. After a transfer between tracks, whether the next frame change follows that mask is also unspecified. Selection must remain valid, and undo and redo must preserve the mask’s contents and restore its ownership.

For a selection spanning several tracks, which picks outside the active track survive a frame change is intentionally unspecified. On a frame change, the selection remembers whether each name refers to the layer or its mask. A missing mask never implicitly selects its owner. If no match remains, the track is selected until a matching exposure is reached. The exact representative and tie-breaking among ambiguous same-name members are intentionally unspecified; ownership, valid selection and undo still apply.

## New cels

A new cel takes one representative per eligible name. Folder copies are shallow. When members with the same name differ in type, settings or mask, which member supplies the new layer is intentionally unspecified. If cels disagree about the relative order of those names, their relative order in the new cel is also unspecified. The resulting cel must still be valid.

Vector fills keep references outside cels by entity, even if a new child has the same name. A reference into a cel maps by name only to a new shape layer. If the name is absent or its representative is another layer type, the new fill omits that reference.
