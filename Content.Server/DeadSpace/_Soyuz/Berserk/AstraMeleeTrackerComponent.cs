using Robust.Shared.GameObjects;

namespace Content.Server.DeadSpace._Soyuz.Berserk;

// Stateless marker. The wielder is resolved from each hit, even after a transfer.
[RegisterComponent]
public sealed partial class AstraMeleeTrackerComponent : Component
{
}
