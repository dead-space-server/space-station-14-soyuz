// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Client.Eui;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Content.Shared.Eui;

namespace Content.Client.DeadSpace._Soyuz.Redspace.Admin;

public sealed class RedspaceAdminEui : BaseEui
{
    private readonly RedspaceAdminWindow _window;

    public RedspaceAdminEui()
    {
        _window = new RedspaceAdminWindow();
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
        _window.OnRefresh += () => SendMessage(new RedspaceAdminRefreshMessage());
        _window.OnSetLevel += level => SendMessage(new RedspaceAdminSetLevelMessage(level));
        _window.OnSetDriftPaused += paused => SendMessage(new RedspaceAdminSetDriftPausedMessage(paused));
        _window.OnForceEvent += id => SendMessage(new RedspaceAdminForceEventMessage(id));
        _window.OnResetHistory += () => SendMessage(new RedspaceAdminResetHistoryMessage());
        _window.OnGrant += (target, ability, permanent, minutes) =>
            SendMessage(new RedspaceAdminGrantAbilityMessage(target, ability, permanent, minutes));
        _window.OnRevoke += (target, ability) => SendMessage(new RedspaceAdminRevokeAbilityMessage(target, ability));
        _window.OnRevokeAll += target => SendMessage(new RedspaceAdminRevokeAllMessage(target));
    }

    public override void Opened()
    {
        base.Opened();
        _window.OpenCentered();
    }

    public override void Closed()
    {
        base.Closed();
        _window.Close();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is RedspaceAdminEuiState adminState)
            _window.UpdateState(adminState);
    }
}
