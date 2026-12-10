using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Research;
using Content.Shared.Atmos;
using Content.Shared.Emag.Systems;

namespace Content.Server._VG.Research;

public sealed partial class VgResearchSystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;

    /// <summary>vg13's machinery tick.</summary>
    private static readonly TimeSpan ServerTick = TimeSpan.FromSeconds(2);

    /// <summary>vg13 heating_power.</summary>
    private const float HeatingPower = 40000;

    private void InitializeServer()
    {
        SubscribeLocalEvent<VgRdServerComponent, MapInitEvent>(OnServerMapInit);
        SubscribeLocalEvent<VgRdServerControlComponent, GotEmaggedEvent>(OnControlEmagged);
        SubscribeLocalEvent<VgRdServerControlComponent, VgNanoDataEvent>(OnControlData);
        SubscribeLocalEvent<VgRdServerControlComponent, VgNanoActionEvent>(OnControlAction);
    }

    /// <summary>vg13 server New()/RefreshParts(): its own research, and heat_gen divided by its parts' ratings.</summary>
    private void OnServerMapInit(Entity<VgRdServerComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.Files = NewFiles();
        RefreshServerParts(ent);
    }

    public void RefreshServerParts(Entity<VgRdServerComponent> ent)
    {
        var rating = Math.Max(1, _fabricators.PartRatingTotal(ent));
        ent.Comp.HeatGen = 100f / rating;
    }

    /// <summary>
    ///     vg13 server process(): health falls above 40 C and rises below 0 C; at 0 it loses its designs and, now and
    ///     then, a tech's levels. Every tenth tick it heats its room.
    /// </summary>
    private void UpdateServers()
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgRdServerComponent>();
        while (query.MoveNext(out var uid, out var server))
        {
            if (server.Centcom || now < server.NextProcess)
                continue;
            server.NextProcess = now + ServerTick;

            if (_atmos.GetContainingMixture(uid) is { } air)
            {
                if (air.Temperature < Atmospherics.T0C)
                    server.Health = Math.Min(100, server.Health + 1);
                else if (air.Temperature > Atmospherics.T20C + 20)
                    server.Health = Math.Max(0, server.Health - 1);
            }

            if (server.Health <= 0)
            {
                server.Files.Designs.Clear();
                var changed = false;
                foreach (var id in server.Files.Tech.Keys.ToList())
                {
                    if (server.Files.Tech[id] <= 1 || _random.NextFloat() >= 0.01f)
                        continue;
                    server.Files.Tech[id] = 1;
                    changed = true;
                    Log.Info($"{ToPrettyString(uid)} lost {id} tech levels due to heat damage.");
                }

                if (changed)
                {
                    Refresh(server.Files);
                    var controls = EntityQueryEnumerator<VgRdServerControlComponent>();
                    while (controls.MoveNext(out var control, out var controlComp))
                    {
                        controlComp.Screen = "alert";
                        _nano.Update(control);
                    }
                }
            }

            if (server.Delay > 0)
            {
                server.Delay--;
            }
            else
            {
                ProduceHeat(uid, server, server.HeatGen);
                server.Delay = 10;
            }
        }
    }

    /// <summary>vg13 produce_heat(): while powered, warms its room up to heat_amt above 0 C.</summary>
    public void ProduceHeat(EntityUid uid, VgRdServerComponent server, float heat)
    {
        if (!_power.IsPowered(uid) || _atmos.GetContainingMixture(uid, excite: true) is not { } air)
            return;
        if (air.Temperature >= heat + Atmospherics.T0C)
            return;

        var capacity = _atmos.GetHeatCapacity(air, true);
        var toThousand = capacity * (1000 - air.Temperature);
        _atmos.AddHeat(air, MathF.Min(HeatingPower, MathF.Max(0, toThousand)));
    }

    #region Server control console (vg13 /obj/machinery/computer/rdservercontrol)

    private void OnControlEmagged(Entity<VgRdServerControlComponent> ent, ref GotEmaggedEvent args)
    {
        if (args.Type != EmagType.Interaction || ent.Comp.Emagged)
            return;
        args.Handled = true;
        ent.Comp.Emagged = true;
        _vgPopup.Self(args.UserUid, Loc.GetString("vg-rd-console-emagged"), null);
    }

    private IEnumerable<(EntityUid Uid, VgRdServerComponent Comp)> Servers(bool centcom)
    {
        var query = EntityQueryEnumerator<VgRdServerComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!comp.Centcom || centcom)
                yield return (uid, comp);
        }
    }

    private IEnumerable<(EntityUid Uid, VgRdConsoleComponent Comp)> SyncedConsoles()
    {
        var query = EntityQueryEnumerator<VgRdConsoleComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Sync)
                yield return (uid, comp);
        }
    }

    private void OnControlAction(Entity<VgRdServerControlComponent> ent, ref VgNanoActionEvent args)
    {
        var comp = ent.Comp;
        if (!_power.IsPowered(ent))
            return;
        if (!comp.Emagged && !_access.IsAllowed(args.Actor, ent))
        {
            _vgPopup.Self(args.Actor, Loc.GetString("vg-rd-server-control-denied"), null);
            return;
        }

        VgRdServerComponent? server = null;
        if (comp.Server is { } current && TryComp(current, out VgRdServerComponent? found))
            server = found;

        switch (args.Action)
        {
            case "main":
                comp.Screen = "main";
                break;
            case "access" or "data" or "transfer" when args.TryGetInt("id", out var id):
                comp.Server = Servers(true).Where(s => s.Comp.ServerId == id).Select(s => (EntityUid?) s.Uid).FirstOrDefault();
                comp.Screen = args.Action;
                break;
            case "upload_toggle" when server != null && args.TryGetInt("id", out var upload):
                if (!server.Upload.Remove(upload))
                    server.Upload.Add(upload);
                break;
            case "download_toggle" when server != null && args.TryGetInt("id", out var download):
                if (!server.Download.Remove(download))
                    server.Download.Add(download);
                break;
            case "reset_tech" when server != null && args.TryGetString("id", out var tech):
                if (server.Files.Tech.ContainsKey(tech))
                    server.Files.Tech[tech] = 1;
                Refresh(server.Files);
                break;
            case "reset_design" when server != null && args.TryGetString("id", out var design):
                server.Files.ReliabilityMod.Remove(design);
                server.Files.Designs.Remove(design);
                Refresh(server.Files);
                break;
            case "send_to" when server != null && args.TryGetInt("id", out var target):
                foreach (var (_, other) in Servers(true))
                {
                    if (other.ServerId != target || other == server)
                        continue;
                    Merge(server.Files, other.Files);
                    Refresh(other.Files);
                }
                break;
            default:
                return;
        }

        _nano.Update(ent);
    }

    /// <summary>vg13 rdservercontrol attack_hand().</summary>
    private void OnControlData(Entity<VgRdServerControlComponent> ent, ref VgNanoDataEvent args)
    {
        var comp = ent.Comp;
        VgRdServerComponent? server = null;
        if (comp.Server is { } current && TryComp(current, out VgRdServerComponent? found))
            server = found;
        var screen = server == null && comp.Screen is "access" or "data" or "transfer" ? "main" : comp.Screen;

        object? consoles = null;
        if (screen == "access" && server != null)
        {
            consoles = SyncedConsoles()
                .Select(c => new
                {
                    Id = c.Comp.ConsoleId,
                    Area = _areas.GetArea(c.Uid)?.Name ?? Name(c.Uid),
                    Upload = server.Upload.Contains(c.Comp.ConsoleId),
                    Download = server.Download.Contains(c.Comp.ConsoleId),
                })
                .ToList();
        }

        args.Data = new
        {
            Screen = screen,
            Badmin = false,
            Servers = Servers(false).Select(s => new { Id = s.Comp.ServerId, Name = Name(s.Uid) }).ToList(),
            Server = server == null || comp.Server == null ? null : new
            {
                Name = Name(comp.Server.Value),
                Techs = screen == "data"
                    ? KnownTech(server.Files).Select(t => new { Id = t.Tech.ID, t.Tech.Name }).ToList()
                    : null,
                Designs = screen == "data"
                    ? KnownDesigns(server.Files).Select(d => new { Id = d.ID, d.Name }).ToList()
                    : null,
                Others = screen == "transfer"
                    ? Servers(true).Where(s => s.Comp != server).Select(s => new { Id = s.Comp.ServerId, Name = Name(s.Uid) }).ToList()
                    : null,
            },
            Consoles = consoles,
        };
    }

    #endregion
}
