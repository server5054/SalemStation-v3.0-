using Content.Server._EinsteinEngines.Radio;
using Content.Shared.CovenMember;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.CovenRadio;

public sealed class CovenRadioSystem : EntitySystem
{
    public static readonly ProtoId<RadioChannelPrototype> Channel = "Coven";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CovenMemberComponent, ComponentInit>(OnMemberInit);
        SubscribeLocalEvent<CovenMemberComponent, ComponentShutdown>(OnMemberShutdown);
        SubscribeLocalEvent<CovenMemberComponent, EncryptionChannelsChangedEvent>(OnChannelsChanged, after: new[] { typeof(IntrinsicRadioKeySystem) });
    }

    private void OnMemberInit(EntityUid uid, CovenMemberComponent component, ref ComponentInit args)
    {
        component.CreatedRadioTransmitter = !HasComp<IntrinsicRadioTransmitterComponent>(uid);
        component.CreatedRadioReceiver = !HasComp<IntrinsicRadioReceiverComponent>(uid);
        component.CreatedActiveRadio = !HasComp<ActiveRadioComponent>(uid);
        var transmitter = EnsureComp<IntrinsicRadioTransmitterComponent>(uid);
        if (component.CreatedRadioTransmitter)
            transmitter.Channels.Clear();

        EnsureComp<IntrinsicRadioReceiverComponent>(uid);
        EnsureComp<ActiveRadioComponent>(uid);
        AddChannel(uid);
    }

    private void OnChannelsChanged(EntityUid uid, CovenMemberComponent component, EncryptionChannelsChangedEvent args)
    {
        AddChannel(uid);
    }

    private void AddChannel(EntityUid uid)
    {
        var transmitter = EnsureComp<IntrinsicRadioTransmitterComponent>(uid);
        if (transmitter.Channels.Add(Channel))
            Dirty(uid, transmitter);

        EnsureComp<IntrinsicRadioReceiverComponent>(uid);
        var receiver = EnsureComp<ActiveRadioComponent>(uid);
        if (receiver.Channels.Add(Channel))
            Dirty(uid, receiver);
    }

    private void OnMemberShutdown(EntityUid uid, CovenMemberComponent component, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(uid))
            return;

        if (TryComp<IntrinsicRadioTransmitterComponent>(uid, out var transmitter))
        {
            transmitter.Channels.Remove(Channel);
            if (component.CreatedRadioTransmitter && transmitter.Channels.Count == 0)
                RemComp<IntrinsicRadioTransmitterComponent>(uid);
            else
                Dirty(uid, transmitter);
        }

        if (!TryComp<ActiveRadioComponent>(uid, out var active))
            return;

        active.Channels.Remove(Channel);
        if (component.CreatedActiveRadio && active.Channels.Count == 0 && !active.ReceiveAllChannels)
        {
            RemComp<ActiveRadioComponent>(uid);
            if (component.CreatedRadioReceiver)
                RemComp<IntrinsicRadioReceiverComponent>(uid);
        }
        else
            Dirty(uid, active);
    }
}
