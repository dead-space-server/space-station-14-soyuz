// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using Content.Server.Atmos.EntitySystems;
using Content.Server.Chat.Systems;
using Content.Server.Explosion.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.DeadSpace._Soyuz.NuclearReactor;
using Robust.Shared.Maths;

namespace Content.Server.DeadSpace._Soyuz.NuclearReactor;

/// <summary>
/// Общие операции с паром, взрывами и объявлениями для всех машин контура.
/// </summary>
public sealed class ReactorSteamSystem : EntitySystem
{
    [Dependency] private readonly AtmosphereSystem _atmosphere = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly ExplosionSystem _explosion = default!;

    public void AddSteam(GasMixture to, float moles, float temperature)
    {
        if (moles <= 0f)
            return;

        var tmp = new GasMixture(1f) { Temperature = temperature };
        tmp.AdjustMoles(ReactorConstants.Steam, moles);
        _atmosphere.Merge(to, tmp);
    }

    public void MoveSteam(GasMixture from, GasMixture to, float moles)
    {
        moles = MathF.Min(moles, from.GetMoles(ReactorConstants.Steam));
        if (moles <= 0f)
            return;

        from.AdjustMoles(ReactorConstants.Steam, -moles);
        AddSteam(to, moles, from.Temperature);
    }

    public float HeatCapacity(GasMixture mix)
    {
        var steam = mix.GetMoles(ReactorConstants.Steam);
        return steam * ReactorConstants.SteamMolarHeat + MathF.Max(0f, mix.TotalMoles - steam) * 40f;
    }

    public GasMixture? GetRoom(EntityUid uid)
    {
        return _atmosphere.GetContainingMixture(uid, false, true);
    }

    public void HeatRoom(EntityUid uid, float joules)
    {
        if (GetRoom(uid) is not { } room)
            return;

        var capacity = _atmosphere.GetHeatCapacity(room, true);
        if (capacity > 1f)
            room.Temperature = MathF.Max(Atmospherics.TCMB, room.Temperature + joules / capacity);
    }

    public void Vent(EntityUid uid, GasMixture from, float ratio)
    {
        var removed = from.RemoveRatio(Math.Clamp(ratio, 0f, 1f));
        if (GetRoom(uid) is { } room)
            _atmosphere.Merge(room, removed);
    }

    public void Announce(EntityUid uid, string locId)
    {
        var name = MetaData(uid).EntityName;
        _chat.DispatchStationAnnouncement(
            uid,
            Loc.GetString(locId, ("name", name)),
            Loc.GetString("reactor-announce-sender"),
            true,
            null,
            Color.Orange);
    }

    public void Explode(EntityUid uid, float intensity, float slope, float maxTile, int maxTileBreak = int.MaxValue, float tileBreakScale = 1f)
    {
        _explosion.QueueExplosion(uid, "Default", intensity, slope, maxTile, tileBreakScale, maxTileBreak);
    }

    public void SmallExplosion(EntityUid uid, float intensity, float slope, float maxTile)
    {
        var coords = Transform(uid).Coordinates;
        Explode(uid, intensity, slope, maxTile, 2, 4f);
        Spawn("SheetSteel1", coords);
        QueueDel(uid);
    }
}
