// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Numerics;
using Content.Server.Power.Components;
using Content.Shared.Atmos;
using Content.Shared.DeadSpace._Soyuz.Fusion;
using Content.Shared.Popups;
using Robust.Shared.Audio;

namespace Content.Server.DeadSpace._Soyuz.Fusion;

public sealed partial class FusionSystem
{
    private readonly HashSet<EntityUid> _changedControls = new();
    private const FusionUiKey Key = FusionUiKey.Control;

    private EntityUid? FindChamber(EntityUid console, FusionConsoleComponent range)
    {
        var origin = Transform(console);
        if (!origin.Anchored || origin.GridUid == null ||
            !TryComp(console, out PowerConsumerComponent? load) || load.Net == null)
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
        if (!Transform(uid).Anchored || !_ui.IsUiOpen(uid, Key, msg.Actor) ||
            msg.Target != GetNetEntity(uid) || !FusionControlMessage.Valid(msg.Value))
            return;

        if (msg.Command == FusionCommand.Separator && msg.Value is 0 or 1)
            s.Enabled = msg.Value == 1;
        else if (msg.Command == FusionCommand.Production)
            s.TargetRate = msg.Value;
        else
            return;
        _changedControls.Add(uid);
    }

    private void OnControl(EntityUid uid, FusionConsoleComponent console, FusionControlMessage msg)
    {
        var valid = msg.Command switch
        {
            FusionCommand.FuelRates => FusionControlMessage.ValidFeed(msg.Value) && FusionControlMessage.ValidFeed(msg.TritiumRate),
            FusionCommand.Feed or FusionCommand.TritiumFeed => FusionControlMessage.ValidFeed(msg.Value),
            _ => FusionControlMessage.Valid(msg.Value)
        };
        if (!valid || !_ui.IsUiOpen(uid, Key, msg.Actor) ||
            FindChamber(uid, console) is not {} id || GetNetEntity(id) != msg.Target ||
            !TryComp(id, out FusionChamberComponent? c) || c.Scram)
            return;

        _changedControls.Add(uid);
        if (c.Auto != FusionAutoStage.Off && msg.Command is not
            (FusionCommand.Auto or FusionCommand.Scram or FusionCommand.Module or FusionCommand.Purge))
            return;

        switch (msg.Command)
        {
            case FusionCommand.Auto when msg.Value is 0 or 1:
                if (msg.Value == 0 && c.Auto == FusionAutoStage.Filling)
                    c.Feed = c.TritiumFeed = 0;
                c.Auto = msg.Value == 1 ? FusionAutoStage.Filling : FusionAutoStage.Off;
                break;
            case FusionCommand.Field: c.Field = msg.Value; break;
            case FusionCommand.Heater: c.Heater = msg.Value; break;
            case FusionCommand.FuelRates:
                c.Feed = msg.Value;
                c.TritiumFeed = msg.TritiumRate;
                break;
            case FusionCommand.Feed: c.Feed = msg.Value; break;
            case FusionCommand.TritiumFeed: c.TritiumFeed = msg.Value; break;
            case FusionCommand.Purge when c.Energy == 0 && c.Heater == 0 &&
                c.Auto is FusionAutoStage.Off or FusionAutoStage.PurgeRequired:
                // A cold purge sends the actual contents into the exhaust, including unburnt fuel.
                var pipe = Pipe(id, "helium");
                var total = c.Deuterium + c.Tritium + c.Helium;
                if (total <= 0 || !FusionPhysics.CanOutput(pipe))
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
            case FusionCommand.Module when msg.Value < c.Slots.Length && msg.Value == (int) msg.Value:
                if (c.Slots[(int) msg.Value] is not {} module ||
                    !TryComp(module, out NeutronConverterComponent? m) || m.Chamber != id)
                    return;
                m.Enabled = !m.Enabled;
                break;
        }
    }

    private void Mode(EntityUid uid, ref FusionMode current, FusionMode next, bool playAlarm = true)
    {
        if (next == current)
            return;
        if (next >= FusionMode.Warning && (current < FusionMode.Warning || next > current))
        {
            if (playAlarm)
                _audio.PlayPvs(new SoundPathSpecifier("/Audio/Machines/alarm.ogg"), uid, AudioParams.Default.WithVolume(-12f));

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
            CheckPorts(uid);
            Mode(uid, ref m.Mode, m.Temperature >= m.Warning ? FusionMode.Hot :
                m.Integrity < 0.5f ? FusionMode.Damaged :
                m.Absorbed > 0 && m.Flow <= 0 ? FusionMode.Warning :
                m.Absorbed > 0 ? FusionMode.Active :
                m.Chamber != null && m.Enabled ? FusionMode.Standby : FusionMode.Off, playAlarm: false);
        }

        var cores = EntityQueryEnumerator<FusionChamberComponent>();
        while (cores.MoveNext(out var uid, out var c))
        {
            CheckPorts(uid);
            // Sample the chamber even when no console is open. Never share a mutable buffer with a BUI state.
            if (c.History.Count == FusionUiState.Samples * 2)
            {
                c.History.Dequeue();
                c.History.Dequeue();
            }
            c.History.Enqueue(c.Plasma);
            c.History.Enqueue(c.Power);
            Mode(uid, ref c.Mode, c.Hull >= c.Warning ? FusionMode.Hot :
                c.Scram ? FusionMode.Trip : c.Integrity < 0.5f ? FusionMode.Damaged :
                c.Field > 0 && (!c.Powered || c.Stability < 0.6f) ? FusionMode.Warning :
                c.Burn >= c.NominalBurn * 0.8f ? FusionMode.High :
                c.Heater > 0 && c.Powered ? FusionMode.Heating : c.Burn > 0 ? FusionMode.Active :
                c.Field > 0 ? FusionMode.Standby : FusionMode.Off);
        }

        var separators = EntityQueryEnumerator<IsotopeSeparatorComponent>();
        while (separators.MoveNext(out var uid, out var s))
            RefreshSeparator(uid, s);

        var consoles = EntityQueryEnumerator<FusionConsoleComponent>();
        while (consoles.MoveNext(out var uid, out var console))
            RefreshConsole(uid, console);
    }

    private void RefreshSeparator(EntityUid uid, IsotopeSeparatorComponent s)
    {
        Mode(uid, ref s.Mode, !s.Enabled ? FusionMode.Off :
            !s.Powered ? FusionMode.Warning :
            s.Production > 0 ? FusionMode.Active :
            s.TargetRate == 0 || s.Steam <= 0 ? FusionMode.Standby : FusionMode.Warning, playAlarm: false);
        if (_ui.IsUiOpen(uid, Key))
            _ui.SetUiState(uid, Key, new FusionUiState
            {
                Separator = true, Target = GetNetEntity(uid), Connected = Transform(uid).Anchored,
                Mode = s.Mode, Powered = s.Powered, Running = s.Enabled, Deuterium = s.Production,
                IntakeD = s.Steam, Production = s.TargetRate, Load = s.Demand / FusionPhysics.Mega
            });
    }

    private void RefreshConsole(EntityUid uid, FusionConsoleComponent console)
    {
        var id = FindChamber(uid, console);
        _appearance.SetData(uid, FusionVisuals.Mode, id != null ? FusionMode.Active : FusionMode.Off);
        if (!_ui.IsUiOpen(uid, Key))
            return;
        if (id is not {} core || !TryComp(core, out FusionChamberComponent? c))
        {
            _ui.SetUiState(uid, Key, new FusionUiState());
            return;
        }
        var state = new FusionUiState
        {
            History = new byte[c.History.Count],
            Critical = c.Critical,
            Target = GetNetEntity(core), Connected = true, Mode = c.Mode,
            Auto = c.Auto, Powered = c.Powered, Scram = c.Scram, Field = c.Field, Heater = c.Heater,
            Feed = c.Feed, TritiumFeed = c.TritiumFeed, Exhaust = c.Exhaust,
            ActualField = c.ActualField, Heating = c.Heating,
            Coupling = c.Coupling, RequiredField = c.RequiredField, Plasma = c.Plasma, Hull = c.Hull,
            Stability = c.Stability, Integrity = c.Integrity, Confinement = c.Confinement,
            Deuterium = c.Deuterium, Tritium = c.Tritium, Helium = c.Helium,
            IntakeD = c.IntakeD, IntakeT = c.IntakeT, Vent = c.Vent, Burn = c.Burn,
            FuelLoss = c.FuelLoss, HeatMargin = c.HeatMargin,
            Power = c.Power, Neutrons = c.Neutrons, Radiation = c.Radiation, Load = c.Load, Heat = c.Heat
        };
        // Re-encode the whole minute on one scale so peaks above nominal stay visible.
        var index = 0;
        foreach (var sample in c.History)
        {
            if (index++ % 2 == 0)
                state.PlasmaScale = MathF.Max(state.PlasmaScale, MathF.Ceiling(sample * 1.1f / 25) * 25);
            else
                state.PowerScale = MathF.Max(state.PowerScale, MathF.Ceiling(sample * 1.1f / 100) * 100);
        }
        index = 0;
        foreach (var sample in c.History)
        {
            state.History[index] = EncodeSample(sample, index % 2 == 0 ? state.PlasmaScale : state.PowerScale);
            index++;
        }
        for (var i = 0; i < c.Slots.Length; i++)
        {
            if (c.Slots[i] is not {} module || !TryComp(module, out NeutronConverterComponent? m))
                continue;
            state.Modules[i] = new ConverterReading
            {
                Mode = m.Mode, Enabled = m.Enabled, Insert = m.Insert, Temperature = m.Temperature, Integrity = m.Integrity,
                OperatingTemperature = m.OperatingTemperature ?? m.Temperature, Efficiency = m.Efficiency,
                Offered = m.Available, Delivered = m.Delivered, Absorbed = m.Absorbed,
                Cooling = m.Cooling, ReturnTemperature = m.ReturnTemperature,
                InletPressure = m.InletPressure, OutletPressure = m.OutletPressure,
                Contact = m.Contact, Inlet = m.Inlet, Outlet = m.Outlet, Flow = m.Flow
            };
        }
        _ui.SetUiState(uid, Key, state);
    }
}
