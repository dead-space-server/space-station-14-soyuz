using System.Linq;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server.Voting;
using Content.Server.Voting.Managers;
using Content.Shared.CCVar;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.Voting;

/// <summary>
/// А тебе какое дело, дружок
/// </summary>
public sealed partial class LimbInRoundVoteSystem : EntitySystem
{
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IVoteManager _voteManager = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private GameTicker _gameTicker = default!;

    private const int PlayerThreshold = 20;
    private static readonly TimeSpan VoteDuration = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan VoteCooldown = TimeSpan.FromMinutes(5);

    private IVoteHandle? _activeVote;
    private TimeSpan? _activeVoteEndTime;
    private TimeSpan _lastVoteEndTime = TimeSpan.MinValue;
    private int _lastHandledRoundId = -1;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnGameRunLevelChanged);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var playerCount = _playerManager.PlayerCount;

        if (playerCount <= PlayerThreshold)
        {
            if (_config.GetCVar(CCVars.LimbEnabled))
            {
                _config.SetCVar(CCVars.LimbEnabled, false);
                _chatManager.DispatchServerAnnouncement(Loc.GetString("limb-vote-not-enough-players"));
            }

            if (_activeVote is { Finished: false })
                _activeVote.Cancel();

            return;
        }

        if (_activeVote is { Finished: false })
        {
            if (_activeVoteEndTime != null && _timing.CurTime >= _activeVoteEndTime.Value)
            {
                _activeVote.Cancel();
                _config.SetCVar(CCVars.LimbEnabled, false);
                _chatManager.DispatchServerAnnouncement(Loc.GetString("limb-vote-canceled"));
                ClearVoteState();
            }
        }
    }

    private void OnGameRunLevelChanged(GameRunLevelChangedEvent args)
    {
        if (args.New != GameRunLevel.PreRoundLobby || args.Old == GameRunLevel.PreRoundLobby)
            return;

        if (_lastHandledRoundId == _gameTicker.RoundId)
            return;

        _lastHandledRoundId = _gameTicker.RoundId;

        if (_playerManager.PlayerCount <= PlayerThreshold)
        {
            _config.SetCVar(CCVars.LimbEnabled, false);
            _chatManager.DispatchServerAnnouncement(Loc.GetString("limb-vote-not-enough-players"));
            return;
        }

        if (_timing.CurTime < _lastVoteEndTime + VoteCooldown)
            return;

        if (_activeVote is { Finished: false })
            return;

        StartLimbVote();
    }

    private void StartLimbVote()
    {
        var options = new VoteOptions
        {
            Title = Loc.GetString("limb-vote-title"),
            Duration = VoteDuration
        };

        options.SetInitiatorOrServer(null);
        options.Options.Add((Loc.GetString("limb-vote-option-enabled"), true));
        options.Options.Add((Loc.GetString("limb-vote-option-disabled"), false));

        _activeVote = _voteManager.CreateVote(options);
        _activeVoteEndTime = _timing.CurTime + VoteDuration;
        _activeVote.OnFinished += OnLimbVoteFinished;
        _activeVote.OnCancelled += OnLimbVoteCancelled;
    }

    private void OnLimbVoteFinished(IVoteHandle sender, VoteFinishedEventArgs args)
    {
        if (sender != _activeVote)
            return;

        bool result;
        if (args.Winner != null)
            result = (bool) args.Winner;
        else if (args.Winners.Length > 0)
            result = (bool) args.Winners[0];
        else
            result = false;

        _config.SetCVar(CCVars.LimbEnabled, result);
        _chatManager.DispatchServerAnnouncement(
            result
                ? Loc.GetString("limb-vote-result-enabled")
                : Loc.GetString("limb-vote-result-disabled"));

        _lastVoteEndTime = _timing.CurTime;
        ClearVoteState();
    }

    private void OnLimbVoteCancelled(IVoteHandle sender)
    {
        if (sender != _activeVote)
            return;

        _config.SetCVar(CCVars.LimbEnabled, false);
        _lastVoteEndTime = _timing.CurTime;
        ClearVoteState();
    }

    private void ClearVoteState()
    {
        if (_activeVote != null)
        {
            _activeVote.OnFinished -= OnLimbVoteFinished;
            _activeVote.OnCancelled -= OnLimbVoteCancelled;
        }

        _activeVote = null;
        _activeVoteEndTime = null;
    }
}