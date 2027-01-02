using System.Numerics;
using System.Linq;
using Content.Shared.Roles;
using Content.Shared.Prototypes;
using Robust.Shared.Prototypes;
using Content.Shared.DeadSpace._Soyuz.Berserk;
using Content.Shared.Examine;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Robust.Client.Audio;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.ResourceManagement;
using Robust.Shared.Audio;
using Robust.Shared.Map;

namespace Content.Client.DeadSpace._Soyuz.Berserk;

public sealed partial class AstraClientSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IOverlayManager _manager = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ExamineSystemShared _examine = default!;

    [Dependency] private IUserInterfaceManager _ui = default!;
    private AstraHudControl? _screen;

    [Dependency] private IPrototypeManager _gearPrototypes = default!;
    private StartingGearPrototype[]? _outfits;
    private static readonly string[] PhantomSlots =
        ["jumpsuit", "shoes", "outerClothing", "head", "gloves", "mask", "eyes", "neck"];
    private readonly Random _random = new();
    private AstraOverlay _hud = default!;
    private float _nextPhantom, _beat, _shot;
    private EntityUid? _viewer;
    private int _mode, _warning, _flash;
    private bool _spasm, _booting;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<AstraCueEvent>(OnAstraCue);
        _hud = new AstraOverlay(EntityManager, _cache);
        _manager.AddOverlay(_hud);
    }

    public override void Shutdown()
    {
        _manager.RemoveOverlay(_hud);
        Clear();
        base.Shutdown();
    }

    private const string SoundRoot = "/Audio/_DeadSpace/_Soyuz/Berserk/";
    private EntityUid? _implantTrack;
    private EntityUid? _bloodTrack;
    private bool _psychosisPlayed;

    private void StopImplantTrack()
    {
        if (_implantTrack is { } sound && !TerminatingOrDeleted(sound))
            QueueDel(sound);
        _implantTrack = null;
        if (_bloodTrack is { } blood && !TerminatingOrDeleted(blood))
            QueueDel(blood);
        _bloodTrack = null;
    }

    private void OnAstraCue(AstraCueEvent ev)
    {
        if (_player.LocalEntity is not { } target || GetNetEntity(target) != ev.Target)
            return;
        if (_viewer != null && _viewer != target)
            Clear();
        if (ev.Cue == AstraCue.Blood && _psychosisPlayed)
            return;
        if (ev.Cue is AstraCue.Inject or AstraCue.Start)
            _psychosisPlayed = false;
        // A transition into psychosis interrupts the normal activation clip.
        StopImplantTrack();
        var file = ev.Cue switch
        {
            AstraCue.Inject => "bssinject.ogg",
            AstraCue.Start => "berserkstart.ogg",
            AstraCue.Cool => "berserkstop.ogg",
            AstraCue.Blood => "bloodluststart.ogg",
            _ => null
        };
        if (file != null && _audio.PlayLocal(new SoundPathSpecifier(SoundRoot + file),
                target, null, AudioParams.Default.WithVolume(-4)) is { } playing)
        {
            var (sound, _) = playing;
            if (ev.Cue == AstraCue.Blood)
            {
                _psychosisPlayed = true;
                _bloodTrack = sound;
            }
            else
                _implantTrack = sound;
        }
    }

    private void Clear()
    {
        StopImplantTrack();
        foreach (var image in _hud.Images)
            if (!TerminatingOrDeleted(image.Dummy))
                QueueDel(image.Dummy);
        _hud.Images.Clear();
        _hud.State = null;
        if (_screen is { Parent: { } parent } screen)
            parent.RemoveChild(screen);
        _screen = null;
        _hud.BeatAge = 1f;
        _hud.Flash = _beat = _shot = _nextPhantom = 0;
        _mode = _warning = _flash = 0;
        _spasm = false;
        _booting = false;
        _psychosisPlayed = false;
        _viewer = null;
    }

    private void Play(string path, float volume) =>
        _audio.PlayLocal(new SoundPathSpecifier(path), _hud.Viewer, null, AudioParams.Default.WithVolume(volume));

    private void RingEars() =>
        Play(SoundRoot + "ear_ringing.ogg", -13);

    public override void FrameUpdate(float dt)
    {
        base.FrameUpdate(dt);
        if (_viewer != null && _viewer != _player.LocalEntity)
            Clear();
        if (_player.LocalEntity is not { } uid || !TryComp<AstraComponent>(uid, out var a)
            || !TryComp<MobStateComponent>(uid, out var m) || m.CurrentState == Content.Shared.Mobs.MobState.Dead)
        {
            if (_viewer != null)
                Clear();
            return;
        }
        _viewer = _hud.Viewer = uid;
        _hud.State = a;
        if (_screen == null || _screen.Parent == null)
        {
            _screen = new AstraHudControl(_hud);
            LayoutContainer.SetAnchorPreset(_screen, LayoutContainer.LayoutPreset.Wide);
            _ui.WindowRoot.AddChild(_screen);
        }
        _hud.Time += dt;
        _hud.BeatAge = Math.Min(1f, _hud.BeatAge + dt);
        _hud.Flash = Math.Max(0, _hud.Flash - dt * 3);
        if (_booting != (a.Boot > 0))
        {
            _booting = a.Boot > 0;
            if (a.Installed && _booting && a.BootDuration - a.Boot <= 1f)
                RingEars();
            else if (a.Installed && !_booting)
                Play("/Audio/Items/Defib/defib_safety_off.ogg", -9);
        }
        if (_flash != a.Flash)
        {
            _flash = a.Flash;
            _hud.Flash = 1;
        }
        if (_mode != a.Mode)
        {
            var previous = _mode;
            _mode = a.Mode;
            if (previous != 0 && !a.Engaged)
            {
                _psychosisPlayed = false;
                StopImplantTrack();
                RingEars();
            }
            else if (a.Mode == 3 && a.Blood <= 0)
                Play("/Audio/Machines/warning_buzzer.ogg", -7);
        }
        var warning = a.Blood > 0 ? 6 : a.Stage >= 3 ? a.Stage : 0;
        if (warning > _warning)
            Play("/Audio/Items/Defib/defib_failed.ogg", -5);
        _warning = warning;
        var spike = !a.Engaged && a.Spasm is > 0 and <= 1;
        if (spike && !_spasm)
            Play("/Audio/Effects/sparks1.ogg", -5);
        _spasm = spike;
        if (_booting || a.Engaged || a.Stage >= 3 || a.Auto > 0 || a.Recovery > 0)
        {
            _beat -= dt;
            if (_beat <= 0)
            {
                _hud.BeatAge = 0f;
                Play(SoundRoot + "optimism_beat.ogg", -9);
                _beat = a.Engaged ? 1f - .006f * Math.Clamp(a.Rage, 0f, 100f) :
                    a.Stage == 5 ? .4f + _random.NextSingle() : a.Stage == 4 ? .8f : 1.8f;
            }
        }
        else
            _beat = 0;
        if (a.Stage >= 2 && (_shot -= dt) <= 0)
        {
            _shot = _random.Next(9, 21);
            Play("/Audio/Weapons/Guns/Gunshots/pistol.ogg", -16);
        }
        UpdateImages(uid, a, dt);
    }

    private void UpdateImages(EntityUid uid, AstraComponent a, float dt)
    {
        var limit = a.Stage switch { 5 => 5, 4 => 3, 3 when a.Vision => 1, _ => 0 };
        var origin = _transform.GetMapCoordinates(uid);
        var images = _hud.Images;
        for (var i = images.Count - 1; i >= 0; i--)
        {
            var image = images[i];
            image.Life -= dt;
            image.Pos += image.Speed * dt;
            if (i < limit && image.Life > 0 && image.Map == origin.MapId && !TerminatingOrDeleted(image.Dummy) &&
                Vector2.DistanceSquared(image.Pos, origin.Position) > 2.25f)
                continue;
            if (!TerminatingOrDeleted(image.Dummy))
                QueueDel(image.Dummy);
            images.RemoveAt(i);
        }
        if (limit == 0 || (_nextPhantom -= dt) > 0)
            return;
        _nextPhantom = a.Stage switch { 3 => _random.Next(5, 9), 4 => _random.Next(2, 5), _ => 1f + _random.NextSingle() };
        var angle = _random.NextSingle() * MathF.Tau;
        var axis = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        var pos = origin.Position + axis * _random.Next(4, 9);
        var count = _random.Next(a.Stage == 5 ? 2 : 1, limit + 1);
        for (var i = 0; i < count && images.Count < limit; i++)
        {
            var point = pos + new Vector2(axis.Y, -axis.X) * i;
            var speed = axis * (_random.Next(2) == 0 ? -1f : 1f) * (.8f + .2f * _random.NextSingle());
            if (!_examine.InRangeUnOccluded(origin, new MapCoordinates(point, origin.MapId), 15, null))
                speed *= .5f;
            var life = a.Stage switch { 3 => _random.Next(2, 5), 4 => _random.Next(3, 7), _ => _random.Next(4, 9) };
            images.Add(new AstraImage(Doll(), origin.MapId, point, speed, life));
        }
    }

    // Local preview dolls live in nullspace, never on a station grid.
    private EntityUid Doll()
    {
        var dummy = EntityManager.SpawnEntity("MobHumanDummy", MapCoordinates.Nullspace);
        void Wear(string slot, string id)
        {
            var item = EntityManager.SpawnEntity(id, MapCoordinates.Nullspace);
            if (!_inventory.TryEquip(dummy, item, slot, true, true))
                QueueDel(item);
        }
        _outfits ??= _gearPrototypes.EnumeratePrototypes<StartingGearPrototype>()
            .Where(set => set.Equipment.ContainsKey("jumpsuit"))
            .ToArray();
        if (_outfits.Length > 0)
        {
            var set = _outfits[_random.Next(_outfits.Length)];
            foreach (var slot in PhantomSlots)
            {
                if (!set.Equipment.TryGetValue(slot, out var entry))
                    continue;
                var id = entry.ToString();
                if (!string.IsNullOrEmpty(id) && id.StartsWith("Clothing", StringComparison.Ordinal)
                    && _gearPrototypes.TryIndex<EntityPrototype>(id, out var prototype) && !prototype.Abstract)
                    Wear(slot, id);
            }
        }
        else
        {
            Wear("jumpsuit", "ClothingUniformJumpsuitColorGrey");
            Wear("shoes", "ClothingShoesColorBlack");
        }
        return dummy;
    }

    public static bool Mask(IEntityManager manager, EntityUid? viewer, EntityUid target)
    {
        if (viewer is not { } uid || uid == target || !manager.HasComponent<MobStateComponent>(target) ||
            !manager.TryGetComponent<AstraComponent>(uid, out var a))
            return false;
        return a.Stage >= 4 || a.Stage == 3 && a.Spasm % 8 < 2;
    }
}

public sealed class AstraImage(EntityUid dummy, MapId map, Vector2 pos, Vector2 speed, float life)
{
    public readonly EntityUid Dummy = dummy;
    public readonly MapId Map = map;
    public Vector2 Pos = pos;
    public readonly Vector2 Speed = speed;
    public float Life = life;
}

internal sealed partial class AstraHudControl : Control
{
    private readonly AstraOverlay _overlay;

    public AstraHudControl(AstraOverlay overlay)
    {
        _overlay = overlay;
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        _overlay.DrawHud(handle, PixelSize);
    }
}
