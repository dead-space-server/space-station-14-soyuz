// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
namespace Content.Shared.SubFloor;

public abstract partial class SharedTrayScannerSystem
{
    public void SetCartridgeScanner(EntityUid pda, EntityUid? wearer, bool enabled)
    {
        if (enabled)
        {
            var scanner = EnsureComp<TrayScannerComponent>(pda);
            scanner.Range = 1f;
            SetScannerEnabled(pda, true, scanner);
            if (wearer is { } user)
                OnEquip(user);
        }
        else
        {
            if (wearer is { } user)
                OnUnequip(user);
            RemComp<TrayScannerComponent>(pda);
        }
    }
}
