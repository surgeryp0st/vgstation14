# VGUI

vg13's NanoUI rebuilt for vgstation14: a machine's window is a template file plus data from the server, like vg13's `.tmpl` files and `ui_interact()`, but written in a small set of tags instead of HTML and CSS, and drawn with the engine's own controls. Decided 2026-12-05 (see `port-decisions.md`, User interface).

- Templates: `Resources/_VG/VGUI/<name>.vgui`
- Shared types: `Content.Shared/_VG/VGUI/`
- Server: `Content.Server/_VG/VGUI/VgUiSystem.cs`
- Client: `Content.Client/_VG/VGUI/`
- vg13 converter: `Tools/_VG/vgui/convert_tmpl.py`

## Hooking a machine up

The prototype:

```yaml
- type: entity
  id: MyMachine
  components:
  - type: VgUi
    template: my_machine     # Resources/_VG/VGUI/my_machine.vgui
    title: My Machine
    width: 480
    height: 400
  - type: ActivatableUI      # opens it on click; or call VgUiSystem.Open
    key: enum.VgUiKey.Key
  - type: UserInterface
    interfaces:
      enum.VgUiKey.Key:
        type: VgUiBoundUserInterface
        interactionRange: 4.5          # vg13 closes past 4 tiles; the status check does the rest
        requireInputValidation: false  # VgUiSystem checks every click itself
```

The machine's system gives the data and handles clicks:

```csharp
public sealed record MyMachineData(string Name, float Pressure, bool ValveOpen);

SubscribeLocalEvent<MyMachineComponent, VgUiDataEvent>(OnVgUiData);
SubscribeLocalEvent<MyMachineComponent, VgUiActionEvent>(OnVgUiAction);

private void OnVgUiData(Entity<MyMachineComponent> ent, ref VgUiDataEvent args)
{
    args.Data = new MyMachineData(Name(ent), ent.Comp.Pressure, ent.Comp.ValveOpen);
}

private void OnVgUiAction(Entity<MyMachineComponent> ent, ref VgUiActionEvent args)
{
    switch (args.Action)
    {
        case "valve":
            ent.Comp.ValveOpen = !ent.Comp.ValveOpen;
            break;
        case "pressure" when args.TryGetFloat("value", out var value):
            ent.Comp.Pressure = Math.Clamp(value, 0, MaxPressure); // always check ranges here
            break;
    }
}
```

- **Data** can be a record, a class, an anonymous object, a dictionary, a list or a plain value. Public properties become fields with the first letter lowercased (`ValveOpen` → `valveOpen`); dictionary keys stay as written. Enums become their names, `EntityUid`/`NetEntity` become entity references (for `<sprite>`).
- **Per user:** `args.Actor` says who the data is for, so silicons, ghosts and so on can be shown different data.
- **Actions** only reach the machine from users whose status is interactive. The arguments are strings from the client, like vg13's `href_list`: never trust them. `TryGetFloat`, `TryGetInt`, `TryGetBool` and `TryGetString` parse them.
- **Updates:** open windows refresh every 2 seconds (`VgUiComponent.UpdateInterval`) and right after every action. Call `VgUiSystem.Update(uid)` to push a change at once, as vg13's `nanomanager.update_uis(src)`. Only fields that changed are sent.
- **Status** (vg13's `nanoui_default_status_proc`): interactive (green) within 1 tile, update-only (orange) at 2 tiles or when restrained or lying down, disabled (red: no updates) at 3-4 tiles, out of view, or dead or unconscious; the window closes past 4 tiles. Admin ghosts are interactive, other ghosts update-only. `VgUiStatusEvent` (raised on the machine) lets a system change it, e.g. for silicons or telekinesis.

## Themes

A window looks like the vg13 UI it comes from. The template says which with a top-level tag:

```
<theme name="browser"/>
```

| Theme | vg13 original | Look |
|---|---|---|
| `nano` (default) | NanoUI (`nano/templates/*.tmpl`) | Nano's title bar with the status light and NT logo over the background art, Nano's colours (`nano/css/shared.css`) |
| `browser` | browse() pages, `/datum/browser` and raw (decided 2026-12-10: all of them dark, as common.css) | A plain #272727 page under the grey title strip (`html/browser/common.css`): its own good/average/bad greens and reds, #98b0c3 labels, a flat notice, links that turn white on hover. No status light |
| `tgui` | tgui interfaces (`tgui/packages/tgui/interfaces`) | tgui's default theme: dark title bar with a status dot, section titles underlined in the primary blue, #7e90a7 labels, borderless buttons |

The tags are the same in every theme; only colours and chrome change (`Content.Client/_VG/VGUI/VgUiPalette.cs`).

## Templates

A template is text and tags. Whitespace between tags is ignored; text is drawn as written, wrapping in the window.

### Values

```
{{name}}                     a data field
{{holdingTank.pressure}}     nested fields; list[0] indexes
{{pressure | round:1}} kPa   a pipe: round(pressure, 1)
```

- `{{expr}}` always prints text. Markup in data (a player-written name, say) is shown as text, never drawn.
- Names are looked up in loop variables, then the data. `data.x` also works (vg13 style), and so do `ui.status`, `ui.title` and `ui.user`. `local.x` is client-side state (below).
- In attributes, `attr="{{expr}}"` keeps the value's type (a bool stays a bool); anything else is text with the values put in: `title="Tank {{index}}"`.

### Expressions

JavaScript-like: numbers, `'strings'` or `"strings"`, `true`, `false`, `null`, `[lists]`, `{key: value}`; `.field`, `[index]`, `.length`; `! -`, `* / %`, `+ -` (`+` joins text), `< > <= >=`, `== !=` (loose, as JavaScript), `=== !==`, `&` (bitwise and, for vg13 flag fields), `&&`, `||`, `??`, `a ? b : c`; function calls; pipes `value | name:arg:arg`, which call `name(value, arg, arg)` and bind loosest.

Truthiness follows JavaScript: `null`, `false`, `0` and `''` are false; empty lists are true (use `.length`).

Functions: `round(x, places = 0)`, `floor(x)`, `ceil(x)`, `abs(x)`, `min(a, b)`, `max(a, b)`, `clamp(x, lo, hi)`, `len(x)`, `str(x)`, `num(x)`, `format('Hello {0}, {1}', a, b)`, `number(x)` (thousands separators), `percent(x, min, max)`, `upper(s)`, `lower(s)`, `contains(text or list, x)`, `keys(map)`, `where(list, field, value)` (items whose field equals value, or for text values contains it, case ignored), `search(list, field, text)` (field contains text, case ignored; all items if text is empty), `sortby(list, field)`, `reverse(list)`, `take(list, n)`, `xor(a, b)`, vg13's `dangerToClass(level)` and `statusToClass(level)`.

### Blocks

```
{{if hasTank}} ... {{else if lowPower}} ... {{else}} ... {{/if}}

{{for tank in tanks}}
  <row label="Tank {{index + 1}}">{{tank.name}}</row>
{{empty}}
  <notice>No tanks.</notice>
{{/for}}

{{for recipes | search:'name':local.search | sortby:'name'}} {{value.name}} {{/for}}
```

`{{for x in list}}` names the item `x`; `{{for list}}` names it `value` (vg13 style). `index` counts from 0, or name it: `{{for x, i in list}}`. A map loops over its values, with `key` set.

## Tags

Any tag can take `width="120"` (pixels, or `40%`), `tooltip="..."` and `visible="{{expr}}"`.

### Layout

| Tag | What it is |
|---|---|
| `<section title="...">` | A heading (vg13 `h3`) and what follows it |
| `<row label="..." labelwidth="150">` | vg13's item: a label column and content. `wide` drops the label column |
| `<hbox gap="4">`, `<vbox gap="2">` | Side by side / stacked. `align="center"` or `"end"`; on hbox, `valign="center"` lines children up on their middles |
| `<flow>` | Side by side, wrapping onto new lines |
| `<columns count="2">` | A grid filled row by row |
| `<panel>` | vg13's `statusDisplay`: a framed box |
| `<notice>` | vg13's notice: a highlighted box |
| `<divider/>`, `<space size="8"/>` | A line / a gap |
| `<scroll height="200">` | A scrolling area |
| `<h1>` to `<h4>` | Headings |

### Text

Text can be wrapped in `<b>`, `<i>`, `<tt>` (monospace, vg13's `<TT>` pages), `<good>`, `<average>`, `<bad>` (vg13's green, orange and red), `<highlight>`, `<color value="#88f">`, and broken with `<br/>`.

### Input

| Tag | What it does |
|---|---|
| `<button act="eject" arg-slot="1" icon="eject">Eject</button>` | Sends action `eject` with `slot=1`. `enabled="{{expr}}"`, `selected="{{expr}}"`, `color="red"` (or `yellow`, `green`), `confirm="Are you sure?"` (asks first). `local="name" value="x"` sets client state instead of sending; `close` closes the window (vg13's `mach_close` links); `reset="prompt text"` clears those client states once the action is sent (an input() box drawn in the window closes when it's submitted; inputs take it too). `args="{{map}}"` adds a map from the data as arguments; without `act`, its first key is the action (vg13 links whose `href_list` the server builds) |
| `<toggle act="valve" on="{{valveOpen}}" ontext="Open" offtext="Closed"/>` | vg13's pair of buttons. Sends `value=1` or `value=0` |
| `<number act="pressure" value="{{p}}" min="0" max="1000" unit="kPa"/>` | A bar with the value on it: click or drag to set it, scroll to nudge it (Shift: ten steps), double-click to type it. The new value shows at once and is sent when the drag ends. `step="5"` (default: a round 1/200 of the range), `round="1"`, `color=`. Without both `min` and `max` it's a text box. `mode="buttons" steps="1,10,100"` is vg13's row of `-`/`+` buttons, `mode="slider"` and `mode="input"` the engine's controls. Sends `value=` the new number |
| `<input act="rename" placeholder="Name"/>` | Text entry, sends `value=` on Enter. `local="search"` keeps it client-side instead; a `local` input with an `act` sends that action on Enter with its `arg-*` attributes, so several local fields make a form (see `atm.vgui`'s login) |
| `<select act="mode" value="{{mode}}" options="{{modes}}"/>` | A dropdown. Options are text, or `{value, text}` maps. `local=` works too |
| `<checkbox act="auto" checked="{{auto}}">Auto</checkbox>` | Sends `value=1` or `0`; `local=` works too |
| `<colorpicker local="dye" value="{{color}}"/>` | vg13's `input() as color`: HSV sliders; the colour (#rrggbb) goes to the client state named by `local`, for a button to send |
| `<tabs local="tab"><tab id="main" title="Main">...</tab></tabs>` | Tabs, switched client-side |

Every input is greyed out while the window isn't interactive. A clicked button shows as pending until the next update arrives.

### Display

| Tag | What it shows |
|---|---|
| `<bar value="{{p}}" min="0" max="100" color="good"/>` | vg13's displayBar. `color` is `good`, `average`, `bad` or a colour; text inside the tag is drawn over the bar |
| `<html value="{{report}}"/>` | vg13 HTML the server built (a message log, a scanner report), converted as the chat converts it, with the theme's good/average/bad colours. Only for text the game writes: strip or escape player text in it first |
| `<icon name="eject"/>` | One of vg13's 16px NanoUI icons |
| `<sprite entity="{{item}}" scale="2"/>`, `<sprite proto="Wrench"/>` or `<sprite rsi="_VG/obj/pills.rsi" state="pill3"/>` | A live entity sprite, a prototype's or an RSI state, in a fixed square box (`size`, default 32, times `scale`). A `<button>` takes `rsi` and `state` too, as its picture |

### Client-side state

`local.name` is state kept in the window and never sent: set it with `local=` on `input`, `select`, `checkbox`, `tabs` or a `button` with `value=`. Use it for tabs, search boxes, filters and sort orders without a server round trip.

### Reuse

- `<include template="gas_mix"/>` draws another template here, with the same values in scope.
- `<define name="gasline" params="name amount">...</define>` makes a tag: `<gasline name="O2" amount="{{o2}}"/>`; inside, `{{name}}` and `{{amount}}` are the attributes, and `<children/>` is what was put between the tags.

### Planned

`<camera>`, `<map>`, `<chart>` and `<control type="...">` (a hand-written C# control for anything the tags can't do) come when the first machine needs them.

## Previewing

`vgui_preview <template> [sample.yml]` (client console) opens a template with sample data and no machine, with every input disabled. It needs a running game (connect to a local server first): the main menu has no entity systems. In development builds, saving a template redraws its open windows.

## Porting a vg13 NanoUI

1. `python3 Tools/_VG/vgui/convert_tmpl.py ../vgstation13/nano/templates/foo.tmpl Resources/_VG/VGUI/foo.vgui`. Anything it can't convert is left in a `TODO` comment with the original.
2. Port `ui_interact()`'s data list to a record in the `VgUiDataEvent` handler, keeping vg13's field names, and `Topic()` to the `VgUiActionEvent` handler (vg13's `href_list` keys are the action's arguments; the converter makes the first parameter of each `helper.link` the action).
3. Preview it next to vg13 and tidy up.

### What the converter does

- vg13's layout classes become tags: `item`/`line` with `itemLabel`/`statusLabel` → `<row label>` (the label widths kept), `statusDisplay` → `<panel>`, `notice` → `<notice>`, `good`/`average`/`bad`/`highlight` spans → those tags, a class or colour from an expression → `<color value="{{...}}">`, tables → `<columns>`, `hr` → `<divider/>`, other divs → `<vbox>`; floats are unwrapped, `<style>` dropped.
- `helper.link(text, icon, params, status, class)` → `<button>`: the params become `arg-*` (or `args="{{...}}"` when the server builds them); a literal or ternary status becomes plain `enabled`/`selected` expressions; `linkDanger`/`redButton` → `color="bad"`, `yellowButton` → `color="yellow"`.
- `helper.displayBar` → `<bar>`, `dangerToSpan`/`statusToSpan` → `{{if}}` blocks, ternaries that print HTML → `{{if}}` blocks, and HTML built in strings (`string("<div class='{0}'>…", …)`, `'<b>' + x`) → tags.
- Expressions: `data.` and `helper.` dropped, `precisionRound` → `round`, `Math.round` → `round`, `#index` → `index`, `{{for list :v:i}}` → `{{for v, i in list}}`, `{{else expr}}` → `{{else if expr}}`.
- vg13 often opens a tag in one `{{if}}` branch and closes it after `{{/if}}`; the converter closes it at the end of the branch and notes it as a TODO, since the layout may need fixing by hand.
- Left as TODO: forms (`<form>`, `<input>`, `<textarea>`, `helper.submitButton`), scripts, `helper.syndicateMode`, and vg13's custom helpers (`displayDNABlocks`, `generateScrubberGasOptions`), which become `<define>`s or tags when their machine is ported (`dna_modifier.vgui` has `displayDNABlocks`).

`--batch <templates dir> <out dir>` converts every template and prints what's left in each. On vg13's 72 templates (2026-12-05): 900 links converted, 51 with nothing left to do; the rest are forms (ID computer, law planner, accounting), scripts, the DNA modifier and scrubber helpers, and tags closed after a block. Every output parses and draws: the unit test `ConvertedTemplatesParse` checks a batch folder when `VG_NANO_CONVERTED` points at it.
