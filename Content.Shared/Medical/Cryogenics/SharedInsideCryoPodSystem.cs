using Content.Shared.DeadSpace.Body.Limbs; // DS14-Soyuz
using Content.Shared.Standing; // DS14-Soyuz
using Robust.Shared.Containers;

namespace Content.Shared.Medical.Cryogenics;

public abstract partial class SharedCryoPodSystem
{
    public virtual void InitializeInsideCryoPod()
    {
        SubscribeLocalEvent<InsideCryoPodComponent, DownAttemptEvent>(HandleDown);
        SubscribeLocalEvent<InsideCryoPodComponent, EntGotRemovedFromContainerMessage>(OnEntGotRemovedFromContainer);
    }

    // Must stand in the cryo pod
    private void HandleDown(EntityUid uid, InsideCryoPodComponent component, DownAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnEntGotRemovedFromContainer(EntityUid uid, InsideCryoPodComponent component, EntGotRemovedFromContainerMessage args)
    {
        if (Terminating(uid))
        {
            return;
        }

        // DS14-Soyuz-start
        if (TryComp<LimbBodyComponent>(uid, out var limbs) && limbs.Died != null)
            limbs.CryoSinceDeath = true;
        // DS14-Soyuz-end

        RemComp<InsideCryoPodComponent>(uid);
    }
}
