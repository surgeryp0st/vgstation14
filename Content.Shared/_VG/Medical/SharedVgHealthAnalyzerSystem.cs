using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Verbs;

namespace Content.Shared._VG.Medical;

/// <summary>
///     vg13's health analyzer. The click is handled on both sides, so the client never swings the analyzer at the
///     patient; the scan itself is the server's, which has the blood, reagents and temperature.
/// </summary>
public abstract class SharedVgHealthAnalyzerSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgHealthAnalyzerComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<VgHealthAnalyzerComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgHealthAnalyzerComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
    }

    private void OnAfterInteract(Entity<VgHealthAnalyzerComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        if (HasComp<MobStateComponent>(target))
        {
            args.Handled = true;
            Scan(ent, args.User, target);
        }
        else if (HasComp<ItemComponent>(target))
        {
            args.Handled = true;
            ScanItem(ent, args.User, target);
        }
    }

    private void OnUseInHand(Entity<VgHealthAnalyzerComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        ShowLastReading(ent, args.User);
    }

    private void OnGetVerbs(Entity<VgHealthAnalyzerComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-analyzer-switch-mode"),
            Act = () => SwitchMode(ent, user),
        });
    }

    /// <summary>
    ///     vg13 healthanalyzer/attack(): scans <paramref name="target"/>.
    /// </summary>
    protected virtual void Scan(Entity<VgHealthAnalyzerComponent> ent, EntityUid user, EntityUid target)
    {
    }

    /// <summary>
    ///     vg13 healthanalyzer/afterattack() on an item: checks it for pathogens.
    /// </summary>
    protected virtual void ScanItem(Entity<VgHealthAnalyzerComponent> ent, EntityUid user, EntityUid item)
    {
    }

    /// <summary>
    ///     vg13 healthanalyzer/attack_self(): the last scan again.
    /// </summary>
    protected virtual void ShowLastReading(Entity<VgHealthAnalyzerComponent> ent, EntityUid user)
    {
    }

    /// <summary>
    ///     vg13 healthanalyzer/verb/toggle_mode().
    /// </summary>
    protected virtual void SwitchMode(Entity<VgHealthAnalyzerComponent> ent, EntityUid user)
    {
    }
}
