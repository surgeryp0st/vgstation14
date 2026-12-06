using System.Collections.Generic;
using System.Linq;
using Content.Server._VG.Disease;
using Content.Server._VG.Disease.Virology;
using Content.Shared._VG.Disease;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Interaction;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 virology: pathogens and immunity in blood samples, vaccines, growth dishes, the centrifuge and the analyser.
/// </summary>
[TestFixture]
[TestOf(typeof(VgVirologySystem))]
public sealed class VgVirologyTest
{
    private static readonly Dictionary<VgEffectDanger, float> Flavor = new() { [VgEffectDanger.Flavor] = 1 };

    private static VgDisease BloodVirus(VgDiseaseSystem diseases, EntityUid donor)
    {
        var virus = VgDisease.OfForm(VgPathogenForm.Virus);
        diseases.MakeRandom(virus, (50, 50), (50, 50), null, Flavor);
        virus.Spread = VgSpread.Blood;
        foreach (var antigen in virus.Antigens)
            diseases.SetAntibody(donor, antigen, 0);
        Assert.That(diseases.Infect(donor, virus, forced: true));
        return virus;
    }

    private static Solution Draw(IEntityManager entMan, EntityUid donor)
    {
        var drawn = new Solution();
        drawn.AddReagent("Blood", 5);
        var ev = new VgBloodDrawnEvent(drawn);
        entMan.EventBus.RaiseLocalEvent(donor, ref ev);
        return drawn;
    }

    [Test]
    public async Task BloodSamplesAndVaccines()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var protoMan = server.ProtoMan;

        await server.WaitAssertion(() =>
        {
            var diseases = entMan.System<VgDiseaseSystem>();
            var donor = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var recipient = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var virus = BloodVirus(diseases, donor);

            var drawn = Draw(entMan, donor);
            var blood = drawn.Contents.Single();
            var data = VgDiseaseSystem.PathogenData(blood.Reagent);
            Assert.Multiple(() =>
            {
                Assert.That(data, Is.Not.Null, "take_blood() tags the sample");
                Assert.That(data!.Strains, Does.Contain(virus.Key));
                Assert.That(data.Antibodies, Is.Not.Null, "with the donor's immune system");
            });

            foreach (var antigen in virus.Antigens)
                diseases.SetAntibody(recipient, antigen, 0);
            var inject = new ReactionEntityEvent(ReactionMethod.Injection, blood, protoMan.Index<ReagentPrototype>("Blood"));
            entMan.EventBus.RaiseLocalEvent(recipient, ref inject);
            Assert.That(diseases.HasDisease(recipient, virus.Key), "injected infected blood infects");

            diseases.SetAntibody(recipient, VgAntigens.Q, 0);
            var vaccine = new ReagentQuantity(new ReagentId(VgDiseaseSystem.Vaccine,
                new List<ReagentData> { new VgVaccineData { Antigens = { VgAntigens.Q } } }), 2);
            var dose = new ReactionEntityEvent(ReactionMethod.Injection, vaccine, protoMan.Index<ReagentPrototype>(VgDiseaseSystem.Vaccine));
            entMan.EventBus.RaiseLocalEvent(recipient, ref dose);
            Assert.That(diseases.Antibody(recipient, VgAntigens.Q), Is.EqualTo(40), "20 antibodies a unit");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DishCentrifugeAndAnalyser()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid user = default, dish = default, centrifuge = default, analyser = default, isolateVial = default, vaccineVial = default,
            splicer = default, printedDish = default;
        string key = null!;
        await server.WaitAssertion(() =>
        {
            var power = entMan.System<SharedPowerReceiverSystem>();
            centrifuge = entMan.SpawnEntity("VgIsolationCentrifuge", map.GridCoords);
            power.SetNeedsPower(centrifuge, false);
            analyser = entMan.SpawnEntity("VgDiseaseAnalyser", map.GridCoords);
            power.SetNeedsPower(analyser, false);
            splicer = entMan.SpawnEntity("VgDiseaseSplicer", map.GridCoords);
            power.SetNeedsPower(splicer, false);
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var diseases = entMan.System<VgDiseaseSystem>();
            var virology = entMan.System<VgVirologySystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            user = entMan.SpawnEntity("MobHuman", map.GridCoords);

            // A random dish, fed virus food: each incubation grows it by the growth rate.
            dish = entMan.SpawnEntity("VgVirusDishRandom", map.GridCoords);
            var dishComp = entMan.GetComponent<VgVirusDishComponent>(dish);
            Assert.That(dishComp.Disease, Is.Not.Null);
            Assert.That(dishComp.Growth, Is.InRange(5, 50));
            Assert.That(solutions.TryGetSolution(dish, "dish", out var dishSoln));
            solutions.TryAddReagent(dishSoln!.Value, VgDiseaseSystem.VirusFood, 10);
            var before = dishComp.Growth;
            virology.Incubate((dish, dishComp), 0, 4);
            Assert.That(dishComp.Growth, Is.EqualTo(before + 4));
            for (var i = 0; i < 30; i++)
                virology.Incubate((dish, dishComp), 0, 4);
            Assert.That(dishComp.Growth, Is.EqualTo(100));

            // Centrifuge: one vial to isolate a pathogen from, one to make a vaccine from.
            var donor = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var virus = BloodVirus(diseases, donor);
            key = virus.Key;
            diseases.SetAntibody(donor, VgAntigens.X, 80);
            foreach (var slot in new[] { 0, 1 })
            {
                var vial = entMan.SpawnEntity("ChemistryEmptyVial", map.GridCoords);
                Assert.That(solutions.TryGetSolution(vial, "beaker", out var vialSoln) ||
                            solutions.EnumerateSolutions(vial).Any(), "vial has a solution");
                var target = vialSoln ?? solutions.EnumerateSolutions(vial).First().Solution;
                solutions.TryAddSolution(target, Draw(entMan, donor));
                var interact = new InteractUsingEvent(user, vial, centrifuge, map.GridCoords);
                entMan.EventBus.RaiseLocalEvent(centrifuge, interact);
                if (slot == 0)
                    isolateVial = vial;
                else
                    vaccineVial = vial;
            }

            var comp = entMan.GetComponent<VgIsolationCentrifugeComponent>(centrifuge);
            Assert.That(comp.Vials.Count(v => v != null), Is.EqualTo(2), "both vials went in");
            entMan.EventBus.RaiseLocalEvent(centrifuge, new VgCentrifugeVialMessage(0, VgCentrifugeAction.Isolate, key) { Actor = user });
            entMan.EventBus.RaiseLocalEvent(centrifuge, new VgCentrifugeVialMessage(1, VgCentrifugeAction.Vaccine, VgAntigens.X) { Actor = user });
            entMan.EventBus.RaiseLocalEvent(centrifuge, new VgCentrifugePowerMessage { Actor = user });
            Assert.Multiple(() =>
            {
                Assert.That(comp.On);
                Assert.That(comp.Vials[0]!.TaskDish, Is.True);
                Assert.That(comp.Vials[1]!.TaskDish, Is.False);
            });
            comp.Vials[0]!.Progress = 99;

            entMan.System<OpenableSystem>().SetOpen(dish, true);
            entMan.EventBus.RaiseLocalEvent(analyser, new InteractUsingEvent(user, dish, analyser, map.GridCoords));
            Assert.That(entMan.GetComponent<VgDiseaseAnalyserComponent>(analyser).Dish, Is.EqualTo(dish));
            entMan.EventBus.RaiseLocalEvent(analyser, new InteractHandEvent(user, analyser));
            Assert.That(entMan.GetComponent<VgDiseaseAnalyserComponent>(analyser).Scanner, Is.EqualTo(user), "analysing");
        });

        await server.WaitRunTicks(pair.SecondsToTicks(8));
        await server.WaitAssertion(() =>
        {
            var diseases = entMan.System<VgDiseaseSystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();

            var printed = new List<EntityUid>();
            var query = entMan.EntityQueryEnumerator<VgVirusDishComponent>();
            while (query.MoveNext(out var uid, out var comp))
            {
                if (uid != dish && comp.Disease?.Key == key)
                    printed.Add(uid);
            }

            Assert.That(printed, Has.Count.EqualTo(1), "the centrifuge printed a dish of the isolated strain");
            printedDish = printed[0];

            var vaccine = solutions.EnumerateSolutions(vaccineVial).First().Solution.Comp.Solution;
            var made = vaccine.Contents.SingleOrDefault(r => r.Reagent.Prototype == VgDiseaseSystem.Vaccine);
            Assert.That(made.Quantity.Float(), Is.EqualTo(5), "the blood became vaccine");
            Assert.That(made.Reagent.Data!.OfType<VgVaccineData>().Single().Antigens, Is.EqualTo(new[] { VgAntigens.X }));

            var dishComp = entMan.GetComponent<VgVirusDishComponent>(dish);
            Assert.Multiple(() =>
            {
                Assert.That(dishComp.Analysed, "the analyser stuck its sheet on the dish");
                Assert.That(dishComp.Info, Does.StartWith("GNAv3"));
                Assert.That(diseases.VirusDb.ContainsKey(dishComp.Disease!.Key), "and filed the strain");
                Assert.That(entMan.GetComponent<VgDiseaseAnalyserComponent>(analyser).Dish, Is.Null, "then ejected it");
            });
        });

        // The splicer: extract the analysed dish's stage 1 gene (losing the dish), burn it to a disk, and splice it
        // into the printed dish, which becomes a new strain.
        string geneId = null!;
        string printedKey = null!;
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<VgDiseaseSplicerComponent>(splicer);
            entMan.EventBus.RaiseLocalEvent(splicer, new InteractUsingEvent(user, dish, splicer, map.GridCoords));
            Assert.That(comp.Dish, Is.EqualTo(dish));
            geneId = entMan.GetComponent<VgVirusDishComponent>(dish).Disease!.Effects.Single(e => e.Stage == 1).Id;
            entMan.EventBus.RaiseLocalEvent(splicer, new VgSplicerMessage(VgSplicerAction.Extract, 1) { Actor = user });
            Assert.Multiple(() =>
            {
                Assert.That(comp.Memory?.Id, Is.EqualTo(geneId));
                Assert.That(comp.Dish, Is.Null, "extracting destroys the dish");
            });
        });
        await server.WaitRunTicks(pair.SecondsToTicks(11));
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<VgDiseaseSplicerComponent>(splicer);
            entMan.EventBus.RaiseLocalEvent(splicer, new VgSplicerMessage(VgSplicerAction.Burn) { Actor = user });
            entMan.EventBus.RaiseLocalEvent(splicer, new InteractUsingEvent(user, printedDish, splicer, map.GridCoords));
            Assert.That(comp.Dish, Is.EqualTo(printedDish));
        });
        await server.WaitRunTicks(pair.SecondsToTicks(11));
        await server.WaitAssertion(() =>
        {
            var disks = new List<VgGnaDiskComponent>();
            var query = entMan.EntityQueryEnumerator<VgGnaDiskComponent>();
            while (query.MoveNext(out _, out var disk))
                disks.Add(disk);
            Assert.That(disks.Select(d => d.Effect?.Id), Is.EqualTo(new[] { geneId }), "a GNA disk of the gene");

            var printed = entMan.GetComponent<VgVirusDishComponent>(printedDish);
            printedKey = printed.Disease!.Key;
            entMan.EventBus.RaiseLocalEvent(splicer, new VgSplicerMessage(VgSplicerAction.Splice) { Actor = user });
            Assert.That(printed.Disease.Effects.Single(e => e.Stage == 1).Id, Is.EqualTo(geneId), "spliced in");
        });
        await server.WaitRunTicks(pair.SecondsToTicks(11));
        await server.WaitAssertion(() =>
        {
            entMan.EventBus.RaiseLocalEvent(splicer, new VgSplicerMessage(VgSplicerAction.EjectDish) { Actor = user });
            var printed = entMan.GetComponent<VgVirusDishComponent>(printedDish);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<VgDiseaseSplicerComponent>(splicer).Dish, Is.Null);
                Assert.That(printed.Disease!.Key, Is.Not.EqualTo(printedKey), "a spliced strain is a new one");
                Assert.That(entMan.System<VgDiseaseSystem>().VirusDb.ContainsKey(printed.Disease.Key), "filed in the database");
            });
        });

        await pair.CleanReturnAsync();
    }
}
