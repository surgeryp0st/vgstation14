using System.Globalization;
using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Medical;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._VG.Medical;

/// <summary>
///     vg13 sleeper interact(): a 400x500 /datum/browser popup.
/// </summary>
public sealed class VgSleeperWindow : VgBrowserWindow
{
    public event Action<BoundUserInterfaceMessage>? Send;

    public VgSleeperWindow() : base(new Vector2(400, 500))
    {
    }

    public void Update(VgSleeperState state)
    {
        Page.RemoveAllChildren();

        if (state.On)
        {
            Page.AddChild(Html(Loc.GetString("vg-sleeper-panel-emergence")));
            Page.AddChild(Html(Loc.GetString("vg-sleeper-panel-purging")));
            Page.AddChild(Rule());
            Page.AddChild(Link(Loc.GetString("vg-sleeper-panel-autoeject",
                    ("value", Loc.GetString(state.AutoEject ? "vg-sleeper-panel-yes" : "vg-sleeper-panel-no"))),
                () => Send?.Invoke(new VgSleeperToggleAutoEjectMessage())));
            return;
        }

        Page.AddChild(Html(Loc.GetString("vg-sleeper-panel-statistics")));

        if (!state.HasOccupant)
        {
            Page.AddChild(Html(Loc.GetString("vg-sleeper-panel-empty")));
            Page.AddChild(Rule());
            foreach (var chemical in state.Chemicals)
            {
                Page.AddChild(ChemicalRow(Loc.GetString("vg-sleeper-panel-chemical-empty", ("chemical", chemical.Name)), chemical, null));
            }

            return;
        }

        var status = Loc.GetString(state.Stat switch
        {
            0 => "vg-sleeper-panel-conscious",
            1 => "vg-sleeper-panel-unconscious",
            _ => "vg-sleeper-panel-dead",
        });
        Page.AddChild(Html(Loc.GetString("vg-sleeper-panel-health", ("class", state.Health > 50 ? "" : "average"),
            ("health", Round(state.Health)), ("status", status))));
        if (state.Pulse != null)
        {
            Page.AddChild(Html(Loc.GetString("vg-sleeper-panel-pulse", ("class", state.PulseWarning ? "average" : ""),
                ("pulse", state.Pulse))));
        }

        Page.AddChild(Html(Damage("vg-sleeper-panel-brute", state.Brute)));
        Page.AddChild(Html(Damage("vg-sleeper-panel-oxygen", state.Oxygen)));
        Page.AddChild(Html(Damage("vg-sleeper-panel-toxin", state.Toxin)));
        Page.AddChild(Html(Damage("vg-sleeper-panel-burn", state.Burn)));
        Page.AddChild(Rule());
        Page.AddChild(Html(Loc.GetString("vg-sleeper-panel-paralysis", ("ticks", state.Paralysis),
            ("seconds", state.Paralysis * 2))));
        Page.AddChild(Row(
            Link(Loc.GetString("vg-sleeper-panel-eject"), () => Send?.Invoke(new VgSleeperEjectMessage())),
            Link(Loc.GetString("vg-sleeper-panel-wakeup"), () => Send?.Invoke(new VgSleeperWakeUpMessage()))));

        foreach (var chemical in state.Chemicals)
        {
            Page.AddChild(ChemicalRow(Loc.GetString("vg-sleeper-panel-chemical", ("chemical", chemical.Name),
                ("amount", Round(chemical.Amount))), chemical, state.Amounts));
        }

        Page.AddChild(Rule());
        Page.AddChild(Link(Loc.GetString("vg-sleeper-panel-refresh"), () => Send?.Invoke(new VgSleeperRefreshMessage())));
    }

    /// <summary>
    ///     vg13's float: left name and amount, float: right inject links and the info link.
    /// </summary>
    private Control ChemicalRow(string text, VgSleeperChemical chemical, List<int>? amounts)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, HorizontalExpand = true };
        var label = Html(text);
        label.HorizontalExpand = true;
        row.AddChild(label);

        if (amounts != null)
        {
            var first = true;
            foreach (var amount in amounts)
            {
                var text2 = Loc.GetString(first ? "vg-sleeper-panel-inject" : "vg-sleeper-panel-amount", ("amount", amount));
                var id = chemical.Id;
                row.AddChild(Link(text2, () => Send?.Invoke(new VgSleeperInjectMessage(id, amount)), chemical.Blocked));
                first = false;
            }
        }

        var infoId = chemical.Id;
        row.AddChild(Link(Loc.GetString("vg-sleeper-panel-info"), () => Send?.Invoke(new VgSleeperInfoMessage(infoId))));
        return row;
    }

    private static string Damage(string key, float amount)
    {
        return Loc.GetString(key, ("class", amount < 60 ? "" : "average"), ("amount", Round(amount)));
    }

    /// <summary>
    ///     DM round(x, 0.1).
    /// </summary>
    private static string Round(float value)
    {
        return (MathF.Floor(value * 10 + 0.5f) / 10).ToString("G6", CultureInfo.InvariantCulture);
    }
}
