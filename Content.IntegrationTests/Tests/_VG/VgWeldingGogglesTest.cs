#nullable enable
using Content.Shared._VG.Clothing;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Flash;
using Content.Shared.Foldable;
using Content.Shared.Interaction.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 welding goggles (glasses.dm): down they protect the eyes from welders and flashes; used in hand they flip up
///     and don't; again, and they're back down.
/// </summary>
[TestFixture]
public sealed class VgWeldingGogglesTest
{
    [Test]
    public async Task FlipUpAndDown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var coords = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
            var goggles = entMan.SpawnEntity("VgClothingEyesWeldingGoggles", coords);
            var user = entMan.SpawnEntity(null, coords);

            bool Flashed()
            {
                var ev = new FlashAttemptEvent(user, null, null);
                entMan.EventBus.RaiseLocalEvent(goggles, ref ev);
                return !ev.Cancelled;
            }

            Assert.That(Flashed(), Is.False);
            Assert.That(entMan.GetComponent<EyeProtectionComponent>(goggles).ProtectionTime.TotalSeconds, Is.GreaterThan(0));

            var use = new UseInHandEvent(user);
            entMan.EventBus.RaiseLocalEvent(goggles, use);
            Assert.That(use.Handled, Is.True);
            Assert.That(entMan.GetComponent<FoldableComponent>(goggles).IsFolded, Is.True);
            Assert.That(Flashed(), Is.True);
            Assert.That(entMan.GetComponent<EyeProtectionComponent>(goggles).ProtectionTime.TotalSeconds, Is.Zero);

            entMan.EventBus.RaiseLocalEvent(goggles, new UseInHandEvent(user));
            Assert.That(entMan.GetComponent<FoldableComponent>(goggles).IsFolded, Is.False);
            Assert.That(Flashed(), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
