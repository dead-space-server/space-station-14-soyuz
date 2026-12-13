// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using System.Numerics;
using Content.Server.Power.Components;
using Content.Shared.Atmos;
using Content.Shared.DeadSpace._Soyuz.Fusion;
using Content.Shared.Popups;
using Robust.Shared.Audio;

namespace Content.Server.DeadSpace._Soyuz.Fusion;

public sealed partial class FusionSystem
{
    private const FusionUiKey Key = FusionUiKey.Control;

    private EntityUid? FindChamber(EntityUid console, FusionConsoleComponent range)
    {
        var origin = Transform(console);
        if (!origin.Anchored || origin.GridUid == null ||
            !TryComp(console, out PowerConsumerComponent? load) || load.ReceivedPower < load.DrawRate || load.Net == null)
            return null;

        var best = range.Range * range.Range;
        EntityUid? result = null;
        var cores = EntityQueryEnumerator<FusionChamberComponent, TransformComponent>();
        while (cores.MoveNext(out var uid, out _, out var xform))
        {
            if (!xform.Anchored || origin.GridUid != xform.GridUid)
                continue;
            var distance = Vector2.DistanceSquared(origin.LocalPosition, xform.LocalPosition);
            if (distance >= best)
                continue;
            best = distance;
            result = uid;
        }
        return result;
    }

    private void OnSeparator(EntityUid uid, IsotopeSeparatorComponent s, FusionControlMessage msg)
    {
        if (msg.Command == FusionCommand.Separator && Transform(uid).Anchored &&
            _ui.IsUiOpen(uid, Key, msg.Actor) && msg.Target == GetNetEntity(uid) && msg.Value is 0 or 1)
            s.Enabled = msg.Value == 1;
    }

    private void OnControl(EntityUid uid, FusionConsoleComponent console, FusionControlMessage msg)
    {
        if (msg.Value is < 0 or > 100 || !_ui.IsUiOpen(uid, Key, msg.Actor) ||
            FindChamber(uid, console) is not {} id || GetNetEntity(id) != msg.Target ||
            !TryComp(id, out FusionChamberComponent? c) || c.Scram && msg.Command != FusionCommand.Valve)
            return;

        switch (msg.Command)
        {
            case FusionCommand.Field: c.Field = msg.Value; break;
            case FusionCommand.Heater: c.Heater = msg.Value; break;
            case FusionCommand.Feed: c.Feed = msg.Value; break;
            case FusionCommand.TritiumFeed: c.TritiumFeed = msg.Value; break;
            case FusionCommand.Valve when msg.Slot >= 0 && msg.Slot < c.Slots.Length:
                if (c.Slots[msg.Slot] is {} slot && TryComp(slot, out NeutronConverterComponent? converter) &&
                    converter.Chamber == id)
                    converter.Valve = msg.Value;
                break;
            case FusionCommand.Purge when c.Energy == 0 && c.Heater == 0:
                // A cold purge sends the actual contents into the exhaust, including unburnt fuel.
                var pipe = Pipe(id, "helium");
                var total = c.Deuterium + c.Tritium + c.Helium;
                if (total <= 0 || FusionPhysics.Room(pipe, Atmospherics.MaxOutputPressure, Atmospherics.T20C) < total)
                {
                    _popup.PopupEntity(Loc.GetString("fusion-purge-blocked"), uid, msg.Actor);
                    break;
                }
                Put(pipe, Gas.Deuterium, c.Deuterium, Atmospherics.T20C);
                Put(pipe, Gas.Tritium, c.Tritium, Atmospherics.T20C);
                Put(pipe, Gas.Helium, c.Helium, Atmospherics.T20C);
                c.Deuterium = c.Tritium = c.Helium = 0;
                c.Feed = c.TritiumFeed = 0;
                break;
            case FusionCommand.Exhaust: c.Exhaust = msg.Value; break;
            case FusionCommand.Scram: FusionPhysics.Shutdown(c); break;
            case FusionCommand.Module when msg.Value < c.Slots.Length:
                if (c.Slots[msg.Value] is not {} module ||
                    !TryComp(module, out NeutronConverterComponent? m) || m.Chamber != id)
                    return;
                if (m.Tripped && m.Temperature >= m.Warning)
                    return;
                m.Enabled = m.Tripped || !m.Enabled;
                m.Tripped = false;
                break;
        }
    }

    private void Mode(EntityUid uid, ref FusionMode current, FusionMode next)
    {
        if (next == current)
            return;
        if (next >= FusionMode.Warning && (current < FusionMode.Warning || next > current))
        {
            _audio.PlayPvs(new SoundPathSpecifier("/Audio/Machines/alarm.ogg"), uid);
            _popup.PopupEntity(Loc.GetString("fusion-alarm", ("machine", uid)), uid, PopupType.LargeCaution);
        }
        current = next;
        _appearance.SetData(uid, FusionVisuals.Mode, next);
    }

    private static byte EncodeSample(float value, float scale) =>
        (byte) MathF.Round(Math.Clamp(value / scale, 0, 1) * byte.MaxValue);

    private void Refresh()
    {
        var modules = EntityQueryEnumerator<NeutronConverterComponent>();
        while (modules.MoveNext(out var uid, out var m))
        {
            Mode(uid, ref m.Mode, m.Tripped ? FusionMode.Trip :
                m.Temperature >= m.Warning ? FusionMode.Hot :
                m.Integrity < 0.5f ? FusionMode.Damaged :
                m.Absorbed > 0 && m.Flow <= 0 ? FusionMode.Warning :
                m.Absorbed > 0 ? FusionMode.Active :
                m.Chamber != null && m.Enabled ? FusionMode.Standby : FusionMode.Off);
        }

        var cores = EntityQueryEnumerator<FusionChamberComponent>();
        while (cores.MoveNext(out var uid, out var c))
        {
            // Sample the chamber even when no console is open. Never share a mutable buffer with a BUI state.
            if (c.History.Count == FusionUiState.Samples * 2)
            {
                c.History.Dequeue();
                c.History.Dequeue();
            }
            c.History.Enqueue(EncodeSample(c.Plasma, FusionUiState.PlasmaScale));
            c.History.Enqueue(EncodeSample(c.Power, FusionUiState.PowerScale));
            Mode(uid, ref c.Mode, c.Hull >= c.Warning ? FusionMode.Hot :
                c.Scram ? FusionMode.Trip : c.Integrity < 0.5f ? FusionMode.Damaged :
                c.Field > 0 && (!c.Powered || c.Stability < 0.6f || c.Radiation > 0.1f) ? FusionMode.Warning :
                c.Burn >= c.MaxBurn * 0.8f ? FusionMode.High : c.Burn > 0 ? FusionMode.Active :
                c.Heater > 0 && c.Powered ? FusionMode.Heating :
                c.Field > 0 ? FusionMode.Standby : FusionMode.Off);
        }

        var separators = EntityQueryEnumerator<IsotopeSeparatorComponent>();
        while (separators.MoveNext(out var uid, out var s))
        {
            Mode(uid, ref s.Mode, !s.Enabled ? FusionMode.Off :
                !s.Powered || s.Production <= 0 ? FusionMode.Warning : FusionMode.Active);
            if (_ui.IsUiOpen(uid, Key))
                _ui.SetUiState(uid, Key, new FusionUiState
                {
                    Separator = true, Target = GetNetEntity(uid), Connected = Transform(uid).Anchored,
                    Mode = s.Mode, Powered = s.Powered, Running = s.Enabled, Deuterium = s.Production,
                    IntakeD = s.Steam, OutputPressure = s.OutputPressure,
                    PressureLimit = s.MaxPressure, Load = s.Power / FusionPhysics.Mega
                });
        }

        var consoles = EntityQueryEnumerator<FusionConsoleComponent>();
        while (consoles.MoveNext(out var uid, out var console))
        {
            var id = FindChamber(uid, console);
            _appearance.SetData(uid, FusionVisuals.Mode, id != null ? FusionMode.Active : FusionMode.Off);
            if (!_ui.IsUiOpen(uid, Key))
                continue;
            if (id is not {} core || !TryComp(core, out FusionChamberComponent? c))
            {
                _ui.SetUiState(uid, Key, new FusionUiState());
                continue;
            }
            var state = new FusionUiState
            {
                History = c.History.ToArray(),
                Target = GetNetEntity(core), Connected = true, Mode = c.Mode,
                Powered = c.Powered, Scram = c.Scram, Field = c.Field, Heater = c.Heater,
                Feed = c.Feed, TritiumFeed = c.TritiumFeed, Exhaust = c.Exhaust,
                Coupling = c.Coupling, RequiredField = c.RequiredField, Plasma = c.Plasma, Hull = c.Hull,
                Stability = c.Stability, Integrity = c.Integrity, Confinement = c.Confinement,
                Density = c.Density, Deuterium = c.Deuterium, Tritium = c.Tritium, Helium = c.Helium,
                IntakeD = c.IntakeD, IntakeT = c.IntakeT, Vent = c.Vent, Burn = c.Burn,
                Power = c.Power, Neutrons = c.Neutrons, Radiation = c.Radiation, Load = c.Load, Heat = c.Heat
            };
            for (var i = 0; i < c.Slots.Length; i++)
            {
                if (c.Slots[i] is not {} module || !TryComp(module, out NeutronConverterComponent? m))
                    continue;
                state.Modules[i] = new ConverterReading
                {
                    Mode = m.Mode, Enabled = m.Enabled, Temperature = m.Temperature, Integrity = m.Integrity,
                    Offered = m.Offered, Delivered = m.Delivered, Absorbed = m.Absorbed,
                    Valve = m.Valve, Cooling = m.Cooling, ReturnTemperature = m.ReturnTemperature,
                    Contact = m.Contact, Inlet = m.Inlet, Outlet = m.Outlet, Flow = m.Flow
                };
            }
            _ui.SetUiState(uid, Key, state);
        }
    }
}
