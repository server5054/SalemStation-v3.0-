using Content.IntegrationTests.Tests.Helpers;
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.Server.CovenRadio;
using Content.Server.CovenInGameRules;
using Content.Server.Chat.Systems;
using Content.Server.Radio;
using Content.Shared._EinsteinEngines.Language.Systems;
using Content.Shared.Chat;
using Content.Shared.CovenMember;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Inventory;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Console;

namespace Content.IntegrationTests.Tests._salemstation;

[TestFixture]
public sealed class CovenRadioTest
{
    public sealed class CovenRadioListenerSystem : TestListenerSystem<RadioReceiveEvent>;

    [Test]
    public async Task AdminHexMasterSendsThroughChat()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        EntityUid recipient = default;
        EntityUid outsider = default;
        await server.WaitAssertion(() =>
        {
            var sender = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            recipient = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            outsider = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            entities.AddComponent<TestListenerComponent>(recipient);
            entities.AddComponent<TestListenerComponent>(outsider);
            server.PlayerMan.SetAttachedEntity(session, sender);
            Assert.That(server.System<CovenRuleSystem>().MakeAdminCoven(session, sender, "covenHexMaster"), Is.True);
            entities.AddComponent<CovenMemberComponent>(recipient);
            var headset = entities.SpawnAtPosition("ClothingHeadsetGrey", map.GridCoords);
            Assert.That(server.System<InventorySystem>().TryEquip(sender, headset, "ears", force: true), Is.True);

            server.System<ChatSystem>().TrySendInGameICMessage(sender, ":k hello", InGameICChatType.Speak, false, player: session);
            var listener = server.System<CovenRadioListenerSystem>();
            Assert.That(listener.Count(recipient), Is.EqualTo(1));
            Assert.That(listener.Count(outsider), Is.Zero);
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitPost(() => pair.Client.ResolveDependency<IConsoleHost>().ExecuteCommand("say \":k client message\""));
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            var listener = server.System<CovenRadioListenerSystem>();
            Assert.That(listener.Count(recipient), Is.EqualTo(2));
            Assert.That(listener.Count(outsider), Is.Zero);
        });
        await pair.Client.WaitAssertion(() =>
        {
            var chatUi = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
            Assert.That(chatUi.History.Any(entry =>
                entry.Msg.Channel == ChatChannel.Radio && entry.Msg.Message.Contains("client message", StringComparison.OrdinalIgnoreCase)), Is.True);
        });
        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RadioDeliversAndPreservesExistingChannels()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var chat = server.System<SharedChatSystem>();
        var language = server.System<SharedLanguageSystem>();
        var listener = server.System<CovenRadioListenerSystem>();
        var prototype = server.ResolveDependency<IPrototypeManager>().Index(CovenRadioSystem.Channel);

        await server.WaitAssertion(() =>
        {
            var sender = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var recipient = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var outsider = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            entities.AddComponent<TestListenerComponent>(sender);
            entities.AddComponent<TestListenerComponent>(recipient);
            entities.AddComponent<TestListenerComponent>(outsider);

            var originalTransmit = entities.EnsureComponent<IntrinsicRadioTransmitterComponent>(sender);
            originalTransmit.Channels.Add("Medical");
            var originalReceive = entities.EnsureComponent<ActiveRadioComponent>(sender);
            originalReceive.Channels.Add("Medical");
            entities.EnsureComponent<IntrinsicRadioReceiverComponent>(sender);
            entities.AddComponent<CovenMemberComponent>(sender);
            entities.AddComponent<CovenMemberComponent>(recipient);

            Assert.That(originalTransmit.Channels, Does.Contain(CovenRadioSystem.Channel));
            Assert.That(originalTransmit.Channels, Does.Contain(new ProtoId<RadioChannelPrototype>("Medical")));
            var receiver = entities.GetComponent<ActiveRadioComponent>(recipient);
            Assert.That(receiver.Channels, Does.Contain(CovenRadioSystem.Channel));
            Assert.That(entities.GetComponent<IntrinsicRadioTransmitterComponent>(recipient).Channels,
                Does.Not.Contain(SharedChatSystem.CommonChannel));
            Assert.That(chat.TryProcessRadioMessage(sender, ":k hello", out var message, out var channel), Is.True);
            Assert.That(channel, Is.EqualTo(prototype));

            var spoke = new EntitySpokeEvent(sender, message, channel, false, language.GetLanguage(sender));
            entities.EventBus.RaiseLocalEvent(sender, spoke);
            Assert.That(spoke.Channel, Is.Null);
            Assert.That(listener.Count(recipient), Is.EqualTo(1));
            Assert.That(listener.Count(outsider), Is.Zero);
            var reply = new EntitySpokeEvent(recipient, "Reply", prototype, false, language.GetLanguage(recipient));
            entities.EventBus.RaiseLocalEvent(recipient, reply);
            Assert.That(reply.Channel, Is.Null);
            Assert.That(listener.Count(sender), Is.EqualTo(2));
            var outsiderMessage = new EntitySpokeEvent(outsider, "Not a member", prototype, false, language.GetLanguage(outsider));
            entities.EventBus.RaiseLocalEvent(outsider, outsiderMessage);
            Assert.That(outsiderMessage.Channel, Is.Not.Null);
            Assert.That(listener.Count(recipient), Is.EqualTo(2));

            var holder = entities.AddComponent<EncryptionKeyHolderComponent>(sender);
            holder.Channels.Add("Security");
            entities.EventBus.RaiseLocalEvent(sender, new EncryptionChannelsChangedEvent(holder));
            Assert.That(originalTransmit.Channels, Does.Contain(CovenRadioSystem.Channel));
            Assert.That(originalTransmit.Channels, Does.Contain(new ProtoId<RadioChannelPrototype>("Security")));
            Assert.That(originalReceive.Channels, Does.Contain(CovenRadioSystem.Channel));
            Assert.That(originalReceive.Channels, Does.Contain(new ProtoId<RadioChannelPrototype>("Security")));

            entities.RemoveComponent<CovenMemberComponent>(sender);
            Assert.That(originalTransmit.Channels, Does.Not.Contain(CovenRadioSystem.Channel));
            Assert.That(originalTransmit.Channels, Does.Contain(new ProtoId<RadioChannelPrototype>("Security")));
            Assert.That(originalReceive.Channels, Does.Not.Contain(CovenRadioSystem.Channel));
            Assert.That(originalReceive.Channels, Does.Contain(new ProtoId<RadioChannelPrototype>("Security")));

            entities.RemoveComponent<CovenMemberComponent>(recipient);
            Assert.That(entities.HasComponent<IntrinsicRadioTransmitterComponent>(recipient), Is.False);
            Assert.That(entities.HasComponent<IntrinsicRadioReceiverComponent>(recipient), Is.False);
            Assert.That(entities.HasComponent<ActiveRadioComponent>(recipient), Is.False);
            var afterRemoval = new EntitySpokeEvent(sender, "No longer a member", prototype, false, language.GetLanguage(sender));
            entities.EventBus.RaiseLocalEvent(sender, afterRemoval);
            Assert.That(afterRemoval.Channel, Is.Not.Null);
        });

        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }
}
