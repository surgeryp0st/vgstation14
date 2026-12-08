## vg13 glue (clown_items.dm)

vg-glue-empty = [color=red]There's no glue left in the bottle.[/color]
vg-glue-waste = [color=red]That would be such a waste of glue.[/color]
vg-glue-stack = [color=red]There's not enough glue in {THE($bottle)} to cover the whole {$target}![/color]
vg-glue-already = [color=red]It already has glue on it![/color]
vg-glue-applied = [color=#6685f5]You put some glue on {THE($target)}.[/color]
vg-glue-label = [color=#6685f5]The label reads:[/color]
    {"[color=blue]"}1) Apply glue to the surface of an object
    2) Apply object to human flesh[/color]
vg-glue-uses = [color=#6685f5]It looks like it has about {$uses} use(s) left.[/color]
vg-glue-uses-empty = [color=#6685f5]It looks empty.[/color]
vg-glue-temp-empty-name = empty school glue bottle

vg-glue-sticks = [color=blue]{CAPITALIZE(THE($item))} sticks to your hand![/color]
vg-glue-examine-stuck = [color=red][bold]It's stuck to your hands![/bold][/color]
vg-glue-stuck-hands = [color=red][bold]It's stuck to your hands![/bold][/color]
vg-glue-stuck-throw = [color=red]It's stuck to your hand![/color]
vg-glue-cant-let-go = [color=blue]You can't let go of {THE($item)}![/color]
vg-glue-struggle = [color=red]{CAPITALIZE(THE($user))} struggles in vain trying to pull themselves off {THE($strap)}.[/color]
vg-glue-struggle-other = [color=red]{CAPITALIZE(THE($user))} struggles in vain trying to pull {THE($target)} off {THE($strap)}.[/color]
vg-glue-cant-pry = You can't pry {THE($item)} out of your { $hand ->
    [right] right hand
   *[left] left hand
}!
