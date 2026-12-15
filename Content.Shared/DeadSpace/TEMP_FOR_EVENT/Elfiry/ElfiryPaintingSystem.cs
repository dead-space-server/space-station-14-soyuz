// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Inventory;
using Content.Shared.Storage;
using Content.Shared.Wall;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Shared.DeadSpace.TEMP_FOR_EVENT.Elfiry;

[RegisterComponent, NetworkedComponent]
[AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class ElfiryPaintingComponent : Component
{
    [DataField, AutoNetworkedField]
    public uint[] Pixels = Array.Empty<uint>();

    [DataField, AutoNetworkedField]
    public int DrawingRevision;

    [DataField]
    public bool ArtistCanvas;

    [DataField]
    public bool Mural;

    [DataField, AutoNetworkedField]
    public int Cell = 12;

    public string CellName => $"{(char) ('A' + Cell % 5)}{Cell / 5 + 1}";

    // Only the small wall-sized preview belongs in the replicated component.
    [DataField]
    public uint[] EncodedCanvas = Array.Empty<uint>();

    public TimeSpan NextDrawingSave;
}

[RegisterComponent, NetworkedComponent]
public sealed partial class ArtistKitComponent : Component { }

[RegisterComponent, NetworkedComponent]
public sealed partial class ArtistMuralSpawnerComponent : Component
{
    [DataField]
    public bool Deployed;
}

public sealed class ElfiryPaintingSystem : EntitySystem
{
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly ActionBlockerSystem _blocker = default!;
    [Dependency] private readonly TagSystem _tags = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;

    private static readonly SoundSpecifier DrawingSound = new SoundCollectionSpecifier("PaperScribbles");
    private static readonly ProtoId<TagPrototype> WriteTag = "Write";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ArtistMuralSpawnerComponent, MapInitEvent>(OnMuralInit);
        SubscribeLocalEvent<ElfiryPaintingComponent, GettingPickedUpAttemptEvent>(OnPickupAttempt);
        SubscribeLocalEvent<ElfiryPaintingComponent, GetVerbsEvent<Verb>>(OnDrawingVerb);
        SubscribeLocalEvent<ElfiryPaintingComponent, BoundUserInterfaceMessageAttempt>(OnDrawingAttempt);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnPlayerDetached);
        SubscribeLocalEvent<ElfiryPaintingComponent, BoundUIOpenedEvent>(OnDrawingOpened);
        SubscribeLocalEvent<ElfiryPaintingComponent, BoundUIClosedEvent>(OnClosed);
        SubscribeLocalEvent<ElfiryPaintingComponent, ElfiryPaintingDrawingSaveMessage>(OnDrawingSave);
    }

    private static readonly EntProtoId MuralPanel = "SoyuzArtistPanel";

    private void OnMuralInit(Entity<ArtistMuralSpawnerComponent> ent, ref MapInitEvent args)
    {
        if (!_net.IsServer || ent.Comp.Deployed)
            return;

        // C3 is the persistent structure created by either construction or the spawn menu.
        // Keep the remaining panels attached to it so removing the mural also removes them.
        ent.Comp.Deployed = true;
        for (var i = 0; i < 25; i++)
        {
            if (i == 12)
                continue;

            var offset = new System.Numerics.Vector2(i % 5 - 2, (2 - i / 5) * 1.3f);
            var panel = SpawnAttachedTo(MuralPanel, new EntityCoordinates(ent.Owner, offset));
            var painting = Comp<ElfiryPaintingComponent>(panel);
            painting.Cell = i;
            Dirty(panel, painting);
        }
    }

    private void OnDrawingVerb(Entity<ElfiryPaintingComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = ent.Comp.Mural
                ? Loc.GetString("soyuz-painter-open-cell", ("cell", ent.Comp.CellName))
                : Loc.GetString("handmade-poster-drawing-verb"),
            Act = () =>
            {
                if (_net.IsServer && !IsUnavailable(ent.Owner) && !IsUnavailable(user) &&
                    _blocker.CanInteract(user, ent.Owner) &&
                    _interaction.InRangeAndAccessible(user, ent.Owner))
                    _ui.OpenUi(ent.Owner, ElfiryPaintingUiKey.Drawing, user);
            },
        });
    }

    private void OnDrawingAttempt(Entity<ElfiryPaintingComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        // Both normal activation and the drawing verb pass through this check before the UI opens.
        if (!_net.IsServer || args.Cancelled || !ent.Comp.ArtistCanvas ||
            args.UiKey is not ElfiryPaintingUiKey.Drawing || args.Message is not OpenBoundInterfaceMessage ||
            !_ui.IsUiOpen(ent.Owner, ElfiryPaintingUiKey.Drawing) ||
            _ui.IsUiOpen(ent.Owner, ElfiryPaintingUiKey.Drawing, args.Actor))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("soyuz-painter-busy"), ent.Owner, args.Actor);
    }

    private void OnPlayerDetached(PlayerDetachedEvent args)
    {
        if (_net.IsServer && TryComp<UserInterfaceUserComponent>(args.Entity, out var user))
            _ui.CloseUserUis<ElfiryPaintingUiKey>((args.Entity, user));
    }

    private void OnDrawingOpened(Entity<ElfiryPaintingComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (_net.IsServer && Equals(args.UiKey, ElfiryPaintingUiKey.Drawing))
            UpdateDrawingUi(ent);
    }

    private void OnClosed(Entity<ElfiryPaintingComponent> ent, ref BoundUIClosedEvent args)
    {
        if (_net.IsServer && Equals(args.UiKey, ElfiryPaintingUiKey.Drawing) &&
            !_ui.IsUiOpen(ent.Owner, ElfiryPaintingUiKey.Drawing))
            _ui.SetUiState(ent.Owner, ElfiryPaintingUiKey.Drawing, null);
    }

    public bool HasArtistKit(EntityUid user)
    {
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (ContainsKit(held))
                return true;
        }

        var slots = _inventory.GetSlotEnumerator(user);
        while (slots.MoveNext(out var slot))
        {
            if (slot.ContainedEntity is { } item && ContainsKit(item))
                return true;
        }
        return false;
    }

    private bool ContainsKit(EntityUid item)
    {
        if (HasComp<ArtistKitComponent>(item))
            return true;
        if (!TryComp<StorageComponent>(item, out var storage))
            return false;
        foreach (var stored in storage.StoredItems.Keys)
        {
            if (HasComp<ArtistKitComponent>(stored))
                return true;
        }
        return false;
    }

    // A draft may be saved after the artist puts the kit away.
    public bool CanSave(EntityUid poster, EntityUid user)
    {
        if (IsUnavailable(poster) || IsUnavailable(user) || MetaData(poster).EntityPaused ||
            !_blocker.CanInteract(user, poster) || !_blocker.CanComplexInteract(user) ||
            !_interaction.InRangeAndAccessible(user, poster))
            return false;

        if (!Comp<ElfiryPaintingComponent>(poster).ArtistCanvas)
            return IsAttached(poster) && _hands.GetActiveItem(user) is { } pen && _tags.HasTag(pen, WriteTag);

        return true;
    }

    private void OnDrawingSave(Entity<ElfiryPaintingComponent> ent, ref ElfiryPaintingDrawingSaveMessage args)
    {
        if (!_net.IsServer || !Equals(args.UiKey, ElfiryPaintingUiKey.Drawing) ||
            !_ui.IsUiOpen(ent.Owner, ElfiryPaintingUiKey.Drawing, args.Actor))
            return;

        if (args.RequestId == Guid.Empty)
            return;

        var pixels = args.Pixels;
        string? error = null;
        if (!CanSave(ent.Owner, args.Actor))
            error = "handmade-poster-drawing-readonly";
        else if (args.Revision != ent.Comp.DrawingRevision)
            error = "handmade-poster-drawing-conflict";
        else if (_timing.CurTime < ent.Comp.NextDrawingSave)
            error = "handmade-poster-drawing-wait";
        else if (ent.Comp.ArtistCanvas
                     ? !ElfiryPaintingDrawing.TryDecode(args.Pixels, out pixels) || pixels.Length == 0 ||
                       ent.Comp.Mural && pixels.Length != ElfiryPaintingDrawing.PixelCount * 4
                     : !ElfiryPaintingDrawing.IsValid(pixels))
            error = "handmade-poster-drawing-invalid";

        if (error != null)
        {
            SendDrawingResult(ent, args.Actor, args.RequestId, error);
            return;
        }

        var preview = ent.Comp.ArtistCanvas ? ElfiryPaintingDrawing.Preview(pixels) : (uint[]) pixels.Clone();
        var encoded = ent.Comp.ArtistCanvas ? ElfiryPaintingDrawing.Encode(pixels) : Array.Empty<uint>();
        ent.Comp.Pixels = Array.Exists(preview, pixel => pixel != 0) ? preview : Array.Empty<uint>();
        ent.Comp.EncodedCanvas = encoded;
        ent.Comp.DrawingRevision++;
        ent.Comp.NextDrawingSave = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.ArtistCanvas ? 2 : 0.5);
        Dirty(ent.Owner, ent.Comp);
        UpdateDrawingUi(ent);
        SendDrawingResult(ent, args.Actor, args.RequestId, null);
        _audio.PlayPvs(DrawingSound, ent.Owner);
    }

    private void UpdateDrawingUi(Entity<ElfiryPaintingComponent> ent)
    {
        _ui.SetUiState(ent.Owner, ElfiryPaintingUiKey.Drawing,
            new ElfiryPaintingDrawingState(ent.Comp.ArtistCanvas ? ent.Comp.EncodedCanvas : ent.Comp.Pixels, ent.Comp.DrawingRevision));
    }

    private void SendDrawingResult(Entity<ElfiryPaintingComponent> ent, EntityUid user, Guid requestId, string? error)
    {
        // An acknowledgement needs only the new revision. The editor retains the submitted draft.
        var pixels = ent.Comp.Pixels;
        if (ent.Comp.ArtistCanvas)
            pixels = requestId == Guid.Empty ? ent.Comp.EncodedCanvas : Array.Empty<uint>();

        _ui.ServerSendUiMessage(ent.Owner, ElfiryPaintingUiKey.Drawing,
            new ElfiryPaintingDrawingResult(pixels, ent.Comp.DrawingRevision, requestId, error), user);
    }

    private bool IsAttached(EntityUid uid)
    {
        var xform = Transform(uid);
        if (!xform.Anchored || xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        foreach (var wall in _map.GetAnchoredEntities(gridUid, grid, xform.Coordinates))
        {
            if (!IsUnavailable(wall) && HasComp<WallComponent>(wall))
                return true;
        }
        return false;
    }

    private void OnPickupAttempt(EntityUid uid, ElfiryPaintingComponent component, GettingPickedUpAttemptEvent args)
    {
        if (!component.ArtistCanvas)
            args.Cancel();
    }

    private bool IsUnavailable(EntityUid uid) => TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid);
}

public static class ElfiryPaintingDrawing
{
    public const int Width = 80;
    public const int Height = 104;
    public const int PixelCount = Width * Height;

    // Preset brush colors; saved pixels contain packed RGB with an opaque alpha byte.
    public static readonly Color[] Palette =
    {
        Color.Transparent, Color.FromHex("#202020"), Color.White, Color.FromHex("#929292"),
        Color.FromHex("#D32F2F"), Color.FromHex("#EF7D32"), Color.FromHex("#F4D35E"), Color.FromHex("#55A630"),
        Color.FromHex("#26C6DA"), Color.FromHex("#3366CC"), Color.FromHex("#7B3FB2"), Color.FromHex("#EE77AA"),
        Color.FromHex("#815438"), Color.FromHex("#285C38"), Color.FromHex("#A8DADC"), Color.FromHex("#4B4B4B"),
        Color.FromHex("#E8B796"),
    };

    public static uint Pack(Color color) => ((uint) color.RByte << 24) | ((uint) color.GByte << 16) |
        ((uint) color.BByte << 8) | 0xFFu;

    public static int Scale(int count) => count switch
    {
        0 or PixelCount => 1,
        PixelCount * 4 => 2,
        PixelCount * 9 => 3,
        PixelCount * 16 => 4,
        _ => 0,
    };

    // First word = pixel count. An opaque color or zero is literal. Low byte 1 marks
    // a repeat count for the preceding literal. Never expand beyond a known sheet size.
    public static uint[] Encode(uint[] pixels)
    {
        var words = new List<uint> { (uint) pixels.Length };
        for (var i = 0; i < pixels.Length;)
        {
            var color = pixels[i++];
            words.Add(color);
            var first = i;
            while (i < pixels.Length && pixels[i] == color)
                i++;
            if (i > first)
                words.Add(((uint) (i - first) << 8) | 1u);
        }
        return words.ToArray();
    }

    public static bool TryDecode(uint[]? words, out uint[] pixels)
    {
        pixels = Array.Empty<uint>();
        if (words == null)
            return false;
        if (words.Length == 0)
            return true;
        if (words[0] > PixelCount * 16 || words[0] == 0 || Scale((int) words[0]) == 0 ||
            words.Length > words[0] + 1)
            return false;

        var result = new uint[(int) words[0]];
        var position = 0;
        for (var i = 1; i < words.Length; i++)
        {
            var word = words[i];
            if (position == result.Length)
                return false;
            if (word == 0 || (word & 255) == 255)
            {
                result[position++] = word;
                continue;
            }

            var count = (int) (word >> 8);
            if ((word & 255) != 1 || position == 0 || count == 0 || count > result.Length - position)
                return false;
            Array.Fill(result, result[position - 1], position, count);
            position += count;
        }

        if (position != result.Length)
            return false;
        pixels = result;
        return true;
    }

    // Average each block on white so that fine strokes survive at world scale.
    public static uint[] Preview(uint[] pixels)
    {
        var scale = Scale(pixels.Length);
        if (scale <= 1)
            return pixels;

        var result = new uint[PixelCount];
        var area = scale * scale;
        for (var i = 0; i < result.Length; i++)
        {
            var start = (i / Width * Width * scale + i % Width) * scale;
            uint r = 0, g = 0, b = 0;
            var marked = false;
            for (var j = 0; j < area; j++)
            {
                var pixel = pixels[start + j / scale * Width * scale + j % scale];
                marked |= pixel != 0;
                if (pixel == 0)
                    pixel = uint.MaxValue;
                r += pixel >> 24;
                g += (pixel >> 16) & 255;
                b += (pixel >> 8) & 255;
            }
            if (marked)
                result[i] = (r / (uint) area << 24) | (g / (uint) area << 16) | (b / (uint) area << 8) | 255u;
        }
        return result;
    }

    public static bool IsValid(uint[]? pixels, bool artistCanvas = false)
    {
        if (pixels == null || Scale(pixels.Length) == 0 || !artistCanvas && pixels.Length > PixelCount)
            return false;

        foreach (var pixel in pixels)
        {
            // Zero is the eraser. Partial transparency is not part of RGB drawing.
            if (pixel != 0 && (pixel & 0xFFu) != 0xFFu)
                return false;
        }
        return true;
    }
}

[Serializable, NetSerializable]
public enum ElfiryPaintingUiKey : byte { Drawing }

[Serializable, NetSerializable]
public enum ElfiryPaintingVisualLayers : byte { Drawing }

[Serializable, NetSerializable]
public sealed class ElfiryPaintingDrawingState(uint[] pixels, int revision) : BoundUserInterfaceState
{
    public readonly uint[] Pixels = pixels;
    public readonly int Revision = revision;
}

[Serializable, NetSerializable]
public sealed class ElfiryPaintingDrawingSaveMessage(uint[] pixels, int revision, Guid requestId) : BoundUserInterfaceMessage
{
    public readonly uint[] Pixels = pixels;
    public readonly int Revision = revision;
    public readonly Guid RequestId = requestId;
}

[Serializable, NetSerializable]
public sealed class ElfiryPaintingDrawingResult(uint[] pixels, int revision, Guid requestId, string? error) : BoundUserInterfaceMessage
{
    public readonly uint[] Pixels = pixels;
    public readonly int Revision = revision;
    public readonly Guid RequestId = requestId;
    public readonly string? Error = error;
}
