using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map; // DS14-Soyuz

namespace Content.Shared.Weapons.Ranged.Events;

/// <summary>
/// Raised on a gun when someone is attempting to shoot it.
/// Cancel this event to prevent it from shooting.
/// </summary>
[ByRefEvent]
public record struct ShotAttemptedEvent
{
    /// <summary>
    /// The user attempting to shoot the gun.
    /// </summary>
    public EntityUid User;

    /// <summary>
    /// The gun being shot.
    /// </summary>
    public Entity<GunComponent> Used;

    // DS14-Soyuz-start
    /// <summary>
    /// Optional replacement for the aim point of this shot.
    /// </summary>
    public EntityCoordinates? AimOverride;
    // DS14-Soyuz-end

    public bool Cancelled { get; private set; }

    /// </summary>
    /// Prevent the gun from shooting
    /// </summary>
    public void Cancel()
    {
        Cancelled = true;
    }

    /// </summary>
    /// Allow the gun to shoot again, only use if you know what you are doing
    /// </summary>
    public void Uncancel()
    {
        Cancelled = false;
    }
}

// DS14-Soyuz-start
/// <summary>Raised on the intended target when a gun fires a round at it.</summary>
[ByRefEvent]
public readonly record struct GunShotAtTargetEvent(EntityUid Shooter);
// DS14-Soyuz-end
