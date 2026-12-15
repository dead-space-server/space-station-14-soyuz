using System.Linq;
using Content.Server.DeadSpace.CentCommFax;
using Content.Server.Fax;
using Content.Server.Station.Systems;
using Content.Shared.Fax.Components;
using Content.Shared.GameTicking;
using Content.Shared.Paper;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Content.Server.Cargo.Systems;
using Content.Server.Cargo.Components; // DS14-Soyuz
using Content.Shared.Cargo.Components;
using Content.Shared.Station.Components; // DS14-Soyuz
using Robust.Server.Player; // DS14-Soyuz

namespace Content.Server.DeadSpace.StationGoal;

/// <summary>
///     System to spawn paper with station goal
/// </summary>
public sealed partial class StationGoalPaperSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private FaxSystem _faxSystem = default!;
    [Dependency] private CentCommFaxSystem _centComm = default!;
    [Dependency] private IResourceManager _resourceManager = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private CargoSystem _cargo = default!;
    [Dependency] private IPlayerManager _playerManager = default!; // DS14-Soyuz

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundStartedEvent>(OnRoundStarted);
    }

    private void OnRoundStarted(RoundStartedEvent ev)
    {
        // DS14-Soyuz-start
        var playersCount = _playerManager.PlayerCount;
        var availableGoals = _prototypeManager.EnumeratePrototypes<StationGoalPrototype>().Where(goal => goal.MinPlayers <= playersCount).ToList();

        if (availableGoals.Count == 0)
        {
            Log.Warning("No station goals available for current player count. Using all goals");
            availableGoals = _prototypeManager.EnumeratePrototypes<StationGoalPrototype>().ToList();
        }
        // DS14-Soyuz-end
        var goal = _random.Pick(availableGoals);

        SendStationGoal(goal);
    }

    /// <summary>
    ///     Send a station goal to all faxes which are authorized to receive it
    /// </summary>
    /// <returns>True if at least one fax received paper</returns>
    public bool SendStationGoal(StationGoalPrototype goal)
    {
        var wasSent = false;
        var wasModifiedOnce = false;
        var stationsWithEquipment = new HashSet<EntityUid>(); // DS14-Soyuz

        var text = _resourceManager.ContentFileReadText(goal.Text).ReadToEnd();
        var stamps = new List<StampDisplayInfo>();

        if (goal.ExtraStamps != null)
        {
            foreach (var stamp in goal.ExtraStamps)
                stamps.Add(stamp);
        }

        EntityUid? stationFax = null;
        FaxPrintout? letter = null;

        var query = EntityQueryEnumerator<FaxMachineComponent>();
        while (query.MoveNext(out var uid, out var fax))
        {
            if (!fax.ReceiveStationGoal)
                continue;

            if (_station.GetOwningStation(uid) is { } station)
            {
                text = text.Replace("STATION XX-00", Name(station));
                stationFax ??= uid;
                if (goal.ModifyStationBalance != null && goal.ModifyStationBalance != 0 && !wasModifiedOnce)
                    wasModifiedOnce = ModifyStationBalance(station, goal.ModifyStationBalance.Value);
// DS14-Soyuz-start
                if (goal.StartingEquipment != null && stationsWithEquipment.Add(station))
                    SpawnStartingEquipment(station, goal.StartingEquipment.Value, goal.StartingEquipmentAmount);
// DS14-Soyuz-end
            }

            var printout = new FaxPrintout(
                text,
                Loc.GetString("station-goal-paper-name"),
                null,
                "PaperPrintedCentcomm",
                "paper_stamp-centcom",
                stamps);

            _faxSystem.Receive(uid, printout, null, fax, recordInbox: false);
            letter = printout;
            wasSent = true;
        }

        if (letter != null)
            _centComm.Record(stationFax, _centComm.UplinkName, letter, notify: false);

        return wasSent;
    }
// DS14-Soyuz-start
    private void SpawnStartingEquipment(EntityUid station, EntProtoId equipment, int amount)
    {
        if (!TryComp<StationCargoOrderDatabaseComponent>(station, out var cargoDb) ||
            !TryComp<StationDataComponent>(station, out var stationData) ||
            !TryComp<StationBankAccountComponent>(station, out var bank))
        {
            return;
        }

        if (!_prototypeManager.TryIndex<EntityPrototype>(equipment, out var equipmentPrototype))
            return;

        if (amount <= 0)
            return;

        _cargo.AddAndApproveOrder(
            station,
            equipment,
            equipmentPrototype.Name,
            0,
            amount,
            "ГШ",
            "Поставка по плану станции",
            "Поставка по плану станции",
            cargoDb,
            bank.PrimaryAccount,
            (station, stationData));
    }
// DS14-Soyuz-end

    /// <summary>
    ///     Adds the amount of money from the prototype of the station goal to the station's cargo balance
    /// </summary>
    /// <returns>True if station balance was modified</returns>
    private bool ModifyStationBalance(EntityUid station, int amount)
    {
        if (!TryComp(station, out StationBankAccountComponent? account))
            return false;

        _cargo.UpdateBankAccount((station, account), amount, account.PrimaryAccount);

        return true;
    }
}