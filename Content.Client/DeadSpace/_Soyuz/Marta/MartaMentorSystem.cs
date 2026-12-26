using System;
using System.Collections.Generic;
using System.Linq;
using Content.Shared.DeadSpace._Soyuz.Marta;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace._Soyuz.Marta;

/// <summary>
/// Клиентская часть наставничества: окна запроса, сессии и оценки, режим метки и метки в мире
/// </summary>
public sealed partial class SoyuzMartaMentorClientSystem : EntitySystem
{
    private static readonly TimeSpan MarkerLifetime = TimeSpan.FromSeconds(8);

    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly Dictionary<int, SoyuzMartaRequestWindow> _requests = new();
    private SoyuzMartaSessionWindow? _session;
    private SoyuzMartaRateWindow? _rate;
    private SoyuzMartaPingCapture? _capture;
    private SoyuzMartaMarkerOverlay? _overlay;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<SoyuzMartaRequestNotifyEvent>(OnNotify);
        SubscribeNetworkEvent<SoyuzMartaRequestClosedEvent>(OnClosed);
        SubscribeNetworkEvent<SoyuzMartaSessionEvent>(OnSession);
        SubscribeNetworkEvent<SoyuzMartaRateRequestEvent>(OnRateRequest);
        SubscribeNetworkEvent<SoyuzMartaMarkerEvent>(OnMarker);

        _overlay = new SoyuzMartaMarkerOverlay(_timing);
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        if (_overlay != null)
            _overlays.RemoveOverlay(_overlay);

        CloseAll();
    }

    private void OnNotify(SoyuzMartaRequestNotifyEvent ev)
    {
        if (_requests.Remove(ev.Id, out var old))
            old.Close();

        var window = new SoyuzMartaRequestWindow(ev, () => RaiseNetworkEvent(new SoyuzMartaAcceptEvent(ev.Id)));
        window.OnClose += () => _requests.Remove(ev.Id);
        _requests[ev.Id] = window;
        window.OpenToRight();
    }

    private void OnClosed(SoyuzMartaRequestClosedEvent ev)
    {
        if (_requests.Remove(ev.Id, out var window))
            window.Close();
    }

    private void OnSession(SoyuzMartaSessionEvent ev)
    {
        SetPingMode(false);
        _session?.Close();
        _session = null;
        _overlay?.Clear();

        if (!ev.Active)
            return;

        foreach (var window in _requests.Values.ToArray())
        {
            window.Close();
        }

        _session = new SoyuzMartaSessionWindow(
            ev,
            text => RaiseNetworkEvent(new SoyuzMartaChatEvent(text)),
            SetPingMode,
            () => RaiseNetworkEvent(new SoyuzMartaEndEvent()),
            () => RaiseNetworkEvent(new SoyuzMartaReportEvent()));
        _session.OnClose += () =>
        {
            SetPingMode(false);
            _session = null;
        };
        _session.OpenToLeft();
    }

    private void OnRateRequest(SoyuzMartaRateRequestEvent ev)
    {
        _rate?.Close();
        _rate = new SoyuzMartaRateWindow(good => RaiseNetworkEvent(new SoyuzMartaRateEvent(good)));
        _rate.OnClose += () => _rate = null;
        _rate.OpenCentered();
    }

    private void OnMarker(SoyuzMartaMarkerEvent ev)
    {
        var position = _transform.ToMapCoordinates(GetCoordinates(ev.Coordinates));
        _overlay?.Add(position, MarkerLifetime);
    }

    private void SetPingMode(bool on)
    {
        if (!on)
        {
            if (_capture != null)
            {
                _capture.Orphan();
                _capture = null;
            }

            return;
        }

        if (_capture != null)
            return;

        _capture = new SoyuzMartaPingCapture(_eye, OnPicked, () => SetPingMode(false));
        _ui.WindowRoot.AddChild(_capture);
        _capture.SetPositionInParent(0);
    }

    private void OnPicked(MapCoordinates position)
    {
        var coordinates = _transform.ToCoordinates(position);
        RaiseNetworkEvent(new SoyuzMartaPingEvent(GetNetCoordinates(coordinates)));
    }

    private void CloseAll()
    {
        SetPingMode(false);
        _session?.Close();
        _rate?.Close();

        foreach (var window in _requests.Values.ToArray())
        {
            window.Close();
        }

        _requests.Clear();
    }
}
