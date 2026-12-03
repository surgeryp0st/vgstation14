#nullable enable
using System.Linq;
using Content.Shared._VG.Storage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 linen bin (bedsheet_bin.dm): a click hands you a sheet; one put back comes out next, carrying out anything
///     hidden among the sheets; at none left it's empty.
/// </summary>
[TestFixture]
public sealed class VgLinenBinTest
{
    [Test]
    public async Task TakeAndPutBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid bin = default, human = default;
        await server.WaitPost(() =>
        {
            bin = entMan.SpawnEntity("VgLinenBin", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            human = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 0.5f, -0.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var comp = entMan.GetComponent<VgLinenBinComponent>(bin);

            void Click()
            {
                var ev = new InteractHandEvent(human, bin);
                entMan.EventBus.RaiseLocalEvent(bin, ev);
                Assert.That(ev.Handled, Is.True);
            }

            Click();
            Assert.That(comp.Amount, Is.EqualTo(19));
            var sheet = hands.GetActiveItem(human);
            Assert.That(sheet, Is.Not.Null);
            Assert.That(entMan.GetComponent<MetaDataComponent>(sheet!.Value).EntityPrototype!.ID, Is.EqualTo("BedsheetWhite"));

            // Put it back, hide a coin among the sheets: the same sheet comes out next, and the coin falls out.
            var put = new InteractUsingEvent(human, sheet.Value, bin, entMan.GetComponent<TransformComponent>(bin).Coordinates);
            entMan.EventBus.RaiseLocalEvent(bin, put);
            Assert.That(put.Handled, Is.True);
            Assert.That(comp.Amount, Is.EqualTo(20));
            var coin = entMan.SpawnEntity("TreasureCoinSilver", new EntityCoordinates(map.Grid, 0.5f, -0.5f));
            var hide = new InteractUsingEvent(human, coin, bin, entMan.GetComponent<TransformComponent>(bin).Coordinates);
            entMan.EventBus.RaiseLocalEvent(bin, hide);
            Assert.That(hide.Handled, Is.True);

            Click();
            Assert.That(hands.GetActiveItem(human), Is.EqualTo(sheet));
            Assert.That(entMan.System<SharedContainerSystem>().IsEntityInContainer(coin), Is.False, "the coin fell out");

            for (var i = 0; i < 30; i++)
            {
                hands.TryDrop(human);
                Click();
            }
            Assert.That(comp.Amount, Is.Zero);
            Assert.That(entMan.System<SharedAppearanceSystem>().TryGetData<string>(bin, VgLinenBinVisuals.State, out var state),
                Is.True);
            Assert.That(state, Is.EqualTo("linenbin-empty"));
        });

        await pair.CleanReturnAsync();
    }
}
