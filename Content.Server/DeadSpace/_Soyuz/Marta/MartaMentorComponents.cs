using Robust.Shared.GameObjects;

namespace Content.Server.DeadSpace._Soyuz.Marta;

/// <summary>
/// Новичок, которому доступно действие вызова Марты
/// </summary>
[RegisterComponent]
public sealed partial class SoyuzMartaMenteeComponent : Component
{
    public EntityUid? CallAction;
    public EntityUid? DismissAction;
}

/// <summary>
/// Невидимая сущность наставника: следует за подопечным и даёт камеру
/// </summary>
[RegisterComponent]
public sealed partial class SoyuzMartaObserverComponent : Component
{
    public EntityUid Mentee;
}
