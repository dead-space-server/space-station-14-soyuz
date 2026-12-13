// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using System.Linq;
using Content.Server.Power.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.DeadSpace._Soyuz.MedicalOrders;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Storage.Components;
using Robust.Shared.Random;

namespace Content.Server.DeadSpace._Soyuz.MedicalOrders;

public sealed partial class MedicalOrderSystem
{
    private readonly HashSet<EntityUid> _patientCleanup = new();

    private void CleanupPatients()
    {
        foreach (var body in _patientCleanup.ToArray())
        {
            if (!Exists(body))
            {
                _patientCleanup.Remove(body);
                continue;
            }
            if (Terminating(body) || EntityManager.IsQueuedForDeletion(body) ||
                _repairOrders.TryFindPlayerInRepairEntity(body, out _))
                continue;
            try
            {
                Del(body);
                _patientCleanup.Remove(body);
            }
            catch (Exception exception)
            {
                _sawmill.Error($"Medical patient cleanup failed for {body}: {exception}");
            }
        }
    }

    private bool CanReceivePatient(EntityUid receiver)
    {
        return Exists(receiver) && !Terminating(receiver) && !EntityManager.IsQueuedForDeletion(receiver) &&
            TryComp<EntityStorageComponent>(receiver, out var storage) && !storage.Open &&
            storage.Contents is { ContainedEntities.Count: 0 };
    }

    private MedicalOrderActive? PreparePatient(EntityUid station, EntityUid receiver, EntityUid actor,
        MedicalOrderConfigPrototype config, MedicalOrderOffer offer, TimeSpan deadline, int specialRuntimeId = 0)
    {
        if (!CanReceivePatient(receiver))
        {
            Reject(receiver, actor, "medical-orders-error-no-empty-capsule");
            return null;
        }

        EntityUid? body = null;
        EntityUid? gown = null;
        try
        {
            var storage = Comp<EntityStorageComponent>(receiver);
            body = _randomHumanoids.SpawnRandomHumanoid(config.PatientRandomHumanoidSettings.Id,
                Transform(receiver).Coordinates, string.Empty);
            gown = Spawn(config.PatientGown, Transform(receiver).Coordinates);
            if (!_inventory.TryEquip(body.Value, gown.Value, "outerClothing", silent: true, force: true) ||
                !TryComp<DamageableComponent>(body.Value, out var damageable) || !HasComp<MobStateComponent>(body.Value))
                return null;

            var supportedTypes = config.Damages.Where(d => d.CanGenerate &&
                damageable.Damage.DamageDict.ContainsKey(d.DamageType.Id)).ToArray();
            if (supportedTypes.Length == 0)
                return null;

            var preparedOffer = CopyOffer(offer);
            var damage = new DamageSpecifier();
            foreach (var line in offer.Lines)
            {
                var type = damageable.Damage.DamageDict.ContainsKey(line.ID)
                    ? line.ID : _random.Pick(supportedTypes).DamageType.Id;
                damage.DamageDict[type] = damage.DamageDict.GetValueOrDefault(type) + FixedPoint2.New(line.Amount);
            }
            preparedOffer.Lines.Clear();
            foreach (var (type, amount) in damage.DamageDict)
            {
                preparedOffer.Lines.Add(new MedicalOrderRequirement
                {
                    ID = type,
                    Amount = amount.Int(),
                    PointsPerUnit = config.PointsPerDamage,
                });
            }
            if (!_damageable.TryChangeDamage(body.Value, damage, ignoreResistances: true))
                return null;

            _mobState.ChangeMobState(body.Value, MobState.Dead);
            if (!_storage.CanInsert(body.Value, receiver, storage) || !_storage.Insert(body.Value, receiver, storage))
                return null;

            var marker = EnsureComp<MedicalOrderPatientComponent>(body.Value);
            marker.Station = station;
            marker.RuntimeId = offer.RuntimeId;
            marker.SpecialRuntimeId = specialRuntimeId;
            if (!Exists(station) || Terminating(station) || EntityManager.IsQueuedForDeletion(station) ||
                !Exists(receiver) || Terminating(receiver) || EntityManager.IsQueuedForDeletion(receiver) ||
                !Exists(body.Value) || Terminating(body.Value) || EntityManager.IsQueuedForDeletion(body.Value) ||
                _stations.GetOwningStation(receiver) != station || !this.IsPowered(receiver, EntityManager) ||
                !_access.IsAllowed(actor, receiver) || _timing.CurTime >= deadline || storage.Open ||
                storage.Contents.ContainedEntities.Count != 1 || !storage.Contents.ContainedEntities.Contains(body.Value))
                return null;

            var prepared = new MedicalOrderActive
            {
                Offer = preparedOffer,
                Terminal = receiver,
                AcceptedAt = _timing.CurTime,
                Deadline = deadline,
                Patient = body,
                Gown = gown,
                PatientName = Name(body.Value),
                InitialDamage = Comp<DamageableComponent>(body.Value).TotalDamage,
            };
            body = null;
            gown = null;
            return prepared;
        }
        catch (Exception exception)
        {
            _sawmill.Error($"Preparing medical patient {offer.RuntimeId} failed: {exception}");
            return null;
        }
        finally
        {
            if (body != null || gown != null)
            {
                DiscardPreparedPatient(new MedicalOrderActive { Patient = body, Gown = gown });
                Reject(receiver, actor, "medical-orders-error-patient-create");
            }
        }
    }

    private void DiscardPreparedPatient(MedicalOrderActive? prepared)
    {
        if (prepared == null)
            return;
        try
        {
            if (prepared.Patient is { } body && Exists(body) && !Terminating(body))
                _patientCleanup.Add(body);
        }
        finally
        {
            if (prepared.Gown is { } gown && Exists(gown) && !Terminating(gown))
                _patientCleanup.Add(gown);
        }
    }

    private bool CanSubmitPatient(EntityUid station, EntityUid sender, MedicalOrderActive active,
        MedicalOrderConfigPrototype config, out string error, int specialRuntimeId = 0)
    {
        error = "medical-orders-error-no-patient";
        if (!TryComp<EntityStorageComponent>(sender, out var storage) || storage.Open ||
            storage.Contents is not { ContainedEntities.Count: 1 } contents)
            return false;

        error = "medical-orders-error-wrong-patient";
        if (active.Patient is not { } body || IsPatientMissing(active) ||
            !contents.ContainedEntities.Contains(body) ||
            !TryComp<MedicalOrderPatientComponent>(body, out var marker) || marker.Station != station ||
            marker.RuntimeId != active.Offer.RuntimeId || marker.SpecialRuntimeId != specialRuntimeId)
            return false;

        error = "medical-orders-error-patient-occupied";
        if (_repairOrders.TryFindPlayerInRepairEntity(body, out _))
            return false;

        error = "medical-orders-error-not-alive";
        if (!_mobState.IsAlive(body) || _mobState.IsCritical(body))
            return false;

        error = "medical-orders-error-damage";
        return TryComp<DamageableComponent>(body, out var damageable) &&
            damageable.TotalDamage <= FixedPoint2.New(config.PatientCompletionDamageThreshold);
    }
}
