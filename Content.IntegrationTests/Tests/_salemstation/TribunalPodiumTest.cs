using Content.Server._salemstation;
using Content.Shared._salemstation;
using Content.Shared.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._salemstation;

[TestFixture]
public sealed class TribunalPodiumTest
{
    [Test]
    public async Task PodiumPrototypeLoads()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var podium = server.EntMan.SpawnAtPosition("TribunalPodium", map.GridCoords);
            Assert.That(server.EntMan.HasComponent<TribunalPodiumComponent>(podium), Is.True);
            var activatable = server.EntMan.GetComponent<ActivatableUIComponent>(podium);
            Assert.That(activatable.Key, Is.EqualTo(TribunalUiKey.Key));
        });

        await server.WaitPost(() => server.EntMan.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }
}
