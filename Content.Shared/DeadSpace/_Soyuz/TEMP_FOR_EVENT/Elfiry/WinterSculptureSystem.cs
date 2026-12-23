// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using Content.Shared.ActionBlocker;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;

[Serializable, NetSerializable]
public enum WinterSculptureUi : byte { Edit }

[Serializable, NetSerializable]
public enum WinterSculptureLayers : byte { Blank, Model }

[RegisterComponent, NetworkedComponent]
[AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class WinterSculptureComponent : Component
{
    [DataField] public int Size = 1;
    public int Side => Size switch { 2 => 16, 3 => 20, 5 => 24, _ => 12 };
    public int Volume => Side * Side * Side;

    [DataField, AutoNetworkedField] public uint[] Model = Array.Empty<uint>();
    [DataField] public WinterExample Example;
    [DataField, AutoNetworkedField] public byte Facing;
    [DataField, AutoNetworkedField] public int Revision;
}

// Each entry contains an index, the colour seen by the sculptor and its replacement.
// Edits of unrelated voxels can be merged, even for multiple simultaneous sculptors.
[Serializable, NetSerializable]
public sealed class WinterStrokeMessage(ulong[] edits, int sequence = 0) : BoundUserInterfaceMessage
{
    public readonly ulong[] Edits = edits;
    public readonly int Sequence = sequence;
}

[Serializable, NetSerializable]
public sealed class WinterStrokeAck(int sequence, int revision) : BoundUserInterfaceMessage
{
    public readonly int Sequence = sequence;
    public readonly int Revision = revision;
}

public static class WinterVoxels
{
    // 14 bits for the index and two 25-bit colours (zero means air, RGB + 1 means snow).
    public const int MaxStroke = 24 * 24 * 24;
    public const uint Colors = 1 << 24;
    private const uint Mask = (1 << 25) - 1;

    public static ulong Edit(int index, uint before, uint after)
        => ((ulong) index << 50) | ((ulong) before << 25) | after;

    public static int Index(ulong edit) => (int) (edit >> 50);
    public static uint Before(ulong edit) => (uint) (edit >> 25) & Mask;
    public static uint After(ulong edit) => (uint) edit & Mask;

    public static uint[] Pack(uint[] data)
    {
        if (!Array.Exists(data, value => value != 0))
            return Array.Empty<uint>();

        var packed = new uint[data.Length];
        var length = 0;
        for (var i = 0; i < data.Length;)
        {
            var value = data[i++];
            uint count = 1;
            while (count < 127 && i < data.Length && data[i] == value)
            {
                count++;
                i++;
            }
            packed[length++] = (count << 25) | value;
        }
        return packed[..length];
    }

    public static uint[] Read(WinterSculptureComponent sculpture)
    {
        var data = new uint[sculpture.Volume];
        var index = 0;
        foreach (var run in sculpture.Model)
        {
            var count = (int) (run >> 25);
            if (index + count > data.Length || (run & Mask) > Colors)
                break;
            Array.Fill(data, run & Mask, index, count);
            index += count;
        }
        return data;
    }

    // Only pieces disconnected from the base fall. A horizontal arm stays attached.
    public static void Settle(uint[] data, int side, Dictionary<int, uint>? original = null)
    {
        var plane = side * side;
        var supported = new bool[data.Length];
        var queue = new int[data.Length];
        var tail = 0;
        void Visit(int cell)
        {
            if (data[cell] == 0 || supported[cell])
                return;
            supported[cell] = true;
            queue[tail++] = cell;
        }

        for (var pass = 0; pass < side - 1; pass++)
        {
            Array.Clear(supported);
            tail = 0;
            for (var i = 0; i < plane; i++)
                Visit(i);
            for (var j = 0; j < tail; j++)
            {
                var i = queue[j];
                if (i % side > 0) Visit(i - 1);
                if (i % side < side - 1) Visit(i + 1);
                if (i % plane >= side) Visit(i - side);
                if (i % plane < plane - side) Visit(i + side);
                if (i >= plane) Visit(i - plane);
                if (i + plane < data.Length) Visit(i + plane);
            }
            var moved = false;
            for (var i = plane; i < data.Length; i++)
            {
                if (data[i] == 0 || supported[i])
                    continue;
                original?.TryAdd(i, data[i]);
                original?.TryAdd(i - plane, data[i - plane]);
                data[i - plane] = data[i];
                data[i] = 0;
                moved = true;
            }
            if (!moved)
                return;
        }
    }
}

public sealed partial class WinterSculptureSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WinterSculptureComponent, MapInitEvent>(OnInit);
        SubscribeLocalEvent<WinterSculptureComponent, WinterStrokeMessage>(OnStroke);
        SubscribeLocalEvent<WinterSculptureComponent, GetVerbsEvent<Verb>>(OnVerbs);
    }

    private void OnInit(Entity<WinterSculptureComponent> ent, ref MapInitEvent args)
    {
        if (!_net.IsServer || ent.Comp.Example == WinterExample.None || ent.Comp.Revision != 0 ||
            ent.Comp.Model.Length > 0)
            return;
        var data = WinterPresets.Make(ent.Comp.Example, ent.Comp.Side);
        WinterVoxels.Settle(data, ent.Comp.Side);
        ent.Comp.Model = WinterVoxels.Pack(data);
        ent.Comp.Revision++;
        Dirty(ent);
    }

    private bool CanEdit(EntityUid uid, EntityUid user)
        => !TerminatingOrDeleted(uid) && !TerminatingOrDeleted(user) &&
           _blocker.CanInteract(user, uid) && _blocker.CanComplexInteract(user) &&
           _interaction.InRangeAndAccessible(user, uid);

    private void OnStroke(Entity<WinterSculptureComponent> ent, ref WinterStrokeMessage args)
    {
        if (!_net.IsServer || args.Edits is not { Length: > 0 and <= WinterVoxels.MaxStroke } ||
            !_ui.IsUiOpen(ent.Owner, WinterSculptureUi.Edit, args.Actor))
            return;

        if (CanEdit(ent.Owner, args.Actor))
            Apply(ent, args);
        _ui.ServerSendUiMessage(ent.Owner, WinterSculptureUi.Edit,
            new WinterStrokeAck(args.Sequence, ent.Comp.Revision), args.Actor);
    }

    private void Apply(Entity<WinterSculptureComponent> ent, WinterStrokeMessage args)
    {
        var data = WinterVoxels.Read(ent.Comp);
        var changed = false;
        var conflict = false;
        foreach (var edit in args.Edits)
        {
            var i = WinterVoxels.Index(edit);
            var value = WinterVoxels.After(edit);
            if (i >= data.Length || value > WinterVoxels.Colors)
                return;
            if (data[i] == value)
                continue;
            if (data[i] != WinterVoxels.Before(edit))
            {
                conflict = true;
                continue;
            }

            data[i] = value;
            changed = true;
        }

        if (changed)
        {
            WinterVoxels.Settle(data, ent.Comp.Side);
            ent.Comp.Model = WinterVoxels.Pack(data);
            ent.Comp.Revision++;
            Dirty(ent);
        }

        if (conflict)
            _popup.PopupEntity(Loc.GetString("winter-conflict"), ent.Owner, args.Actor);
    }

    private void OnVerbs(Entity<WinterSculptureComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract || !args.CanAccess)
            return;
        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("winter-turn"),
            Act = () =>
            {
                if (!_net.IsServer || !CanEdit(ent.Owner, user))
                    return;
                ent.Comp.Facing = (byte) ((ent.Comp.Facing + 1) % 4);
                Dirty(ent);
            },
        });
    }
}
