# vg13 custom paintings (paintings_custom.dm, easel.dm, palette.dm, custom_painting_datum.dm)

vg-canvas-small = small canvas
vg-canvas-landscape = landscape canvas
vg-canvas-portrait = portrait canvas
vg-canvas-large = large canvas
vg-canvas-desc = What to draw?
vg-canvas-large-desc = The larger the canvas, the more overwhelming it is to put pen to paper and get started.
vg-canvas-untitled = untitled artwork
vg-canvas-by = by {$author}
vg-canvas-plaque = A small plaque reads: "{$text}"
vg-canvas-meaning = A painting... But what could it mean?
vg-canvas-glass = A glass sheet protects it from would-be-vandals.

vg-canvas-hang = You hang {THE($canvas)} on {THE($wall)}...
vg-canvas-take = You pick up {THE($canvas)}...
vg-canvas-glass-stops-paint = {CAPITALIZE(THE($canvas))}'s glass cover stops you from painting on it.
vg-canvas-glass-stops-clean = {CAPITALIZE(THE($canvas))}'s glass cover stops you from cleaning it off.
vg-canvas-splash = You start splashing {THE($container)}'s contents over {THE($canvas)}.
vg-canvas-pour = You start pouring {THE($container)}'s contents over {THE($canvas)}.
vg-canvas-wash = You wash the paint off {THE($canvas)}!
vg-canvas-smear = You smear the paint across {THE($canvas)}!
vg-canvas-no-pigments = Looks like there were no pigments inside {THE($container)}!
vg-canvas-roller-empty = There is no paint on your roller.
vg-canvas-roller-smear = You smear the paint across the canvas.
vg-canvas-roller-cover = You start covering {THE($canvas)} in paint using {THE($roller)}.
vg-canvas-clean-start = You start cleaning {THE($canvas)}.
vg-canvas-frame = You frame {THE($canvas)}.
vg-canvas-unframe-start = You struggle to pop {THE($canvas)} out of its frame.
vg-canvas-unframe = You pop {THE($canvas)} out of its frame.
vg-canvas-glass-breaks = {CAPITALIZE(THE($canvas))}'s glass cover pops out and breaks!
vg-canvas-glass-pops = {CAPITALIZE(THE($canvas))}'s glass cover pops out!
vg-canvas-glass-needs-frame = {CAPITALIZE(THE($canvas))} needs a frame to hold the glass sheet.
vg-canvas-glass-on = You cover {THE($canvas)} with a glass sheet.
vg-canvas-unglass = You screw off {THE($canvas)}'s glass cover.
vg-canvas-need-utensil = You need to be holding a painting utensil in your active hand.

vg-easel-attach = You attach {THE($canvas)} to {THE($easel)}...

vg-palette-add = You add a new color to {THE($palette)}.
vg-palette-need-brush = You must have a paintbrush in your hand to use {THE($palette)}.
vg-palette-apply = You apply the color to {THE($brush)}.
vg-palette-mix = You mix the colours.
vg-palette-wash-start = You start cleaning {THE($brush)}...
vg-palette-wash-done = You finish cleaning {THE($brush)}.

# The painting window (canvas.tmpl).
vg-canvas-window-title = Canvas
vg-canvas-window-palette = Palette
vg-canvas-window-strength = Paint strength: {$strength}
vg-canvas-window-grid = Toggle grid
vg-canvas-window-title-field = Title
vg-canvas-window-author-field = Author
vg-canvas-window-description-field = Description
vg-canvas-window-submit = Save
vg-canvas-window-nano = glows
vg-canvas-window-nano-limited = glows faintly

# The palette window (palette.tmpl).
vg-palette-window-empty = There are no colours on the palette.
vg-palette-window-strength = Mixing: {$strength} (0 is the palette's colour, 1 the brush's)
vg-palette-window-apply = Apply
vg-palette-window-duplicate = Duplicate
vg-palette-window-delete = Delete
vg-palette-window-wash = Wash the brush

# Options
vg-ui-options-paint-stroke-by-click = Paint roller strokes face the part of the tile you click
