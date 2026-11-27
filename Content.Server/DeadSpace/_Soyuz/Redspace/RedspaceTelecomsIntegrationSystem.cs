// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.Radio;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Content.Shared.Radio;

namespace Content.Server.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Redspace interference with radio: messages are lost before sending or fail to reach some receivers.
/// Only cancels the existing send/receive attempt events, the radio logic itself is untouched.
/// </summary>
public sealed class RedspaceTelecomsIntegrationSystem : EntitySystem
{
    [Dependency] private readonly RedspaceInterferenceSystem _interference = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RadioSendAttemptEvent>(OnSendAttempt);
        SubscribeLocalEvent<RadioReceiveAttemptEvent>(OnReceiveAttempt);
    }

    private void OnSendAttempt(ref RadioSendAttemptEvent args)
    {
        if (args.Cancelled || !_interference.TryGetEntry(out var entry, out var settings))
            return;

        if (settings.ImmuneChannels.Contains(args.Channel.ID) || !_interference.Roll(entry.TelecomSendLoss))
            return;

        args.Cancelled = true;
        _interference.AddThrottledMarker("telecom", RedspaceMarkerKind.Event,
            "redspace-marker-telecom-interference");
    }

    private void OnReceiveAttempt(ref RadioReceiveAttemptEvent args)
    {
        if (args.Cancelled || !_interference.TryGetEntry(out var entry, out var settings))
            return;

        if (settings.ImmuneChannels.Contains(args.Channel.ID) || !_interference.Roll(entry.TelecomReceiveLoss))
            return;

        args.Cancelled = true;
    }
}
