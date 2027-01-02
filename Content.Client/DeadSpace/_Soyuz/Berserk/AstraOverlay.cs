using System.Numerics;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Content.Client.Resources;
using Content.Shared.DeadSpace._Soyuz.Berserk;
using Content.Shared.DeadSpace.ThermalVision;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;

namespace Content.Client.DeadSpace._Soyuz.Berserk;

public sealed class AstraOverlay : Overlay
{
    private readonly IEntityManager _entities;
    private readonly SpriteSystem _sprite;
    private readonly EntityLookupSystem _lookup;
    private readonly SharedTransformSystem _transform;
    private readonly HashSet<Entity<ThermalVisibleComponent>> _targets = [];
    private readonly Font _font;
    private readonly Font _title;
    private readonly Texture _brain, _veins;
    private static readonly Color Green = Color.FromHex("#72FF38");
    private static readonly Color Cyan = Color.FromHex("#42FFAA");
    private static readonly Color Amber = Color.FromHex("#ffa559");
    private static readonly Color HeartAlert = Color.FromHex("#FF575D");
    private static readonly Color HeartPanel = Color.FromHex("#170507").WithAlpha(.86f);
    private const double HeartWarningSeconds = 3.0;
    private float _phraseStart, _phraseDelay, _phraseX, _phraseY;
    private int _phraseIndex = -1;
    private EntityUid _phraseViewer;
    private uint _phraseSeed;

    private float PhraseSample()
    {
        _phraseSeed = unchecked(_phraseSeed * 1664525u + 1013904223u);
        return (_phraseSeed >> 8) / 16777216f;
    }

    private static readonly string[] PsychosisLines =
    [
        "Ты хочешь крови.",
        "Слышишь их пульс?",
        "Они знают, что ты здесь.",
        "Не оборачивайся.",
        "Это не твои мысли.",
        "Кровь должна течь. Мне всё равно чья.",
        "Почему они всё ещё дышат?",
        "Ты не чувствуешь боли.",
        "Чьи это руки?",
        "Они уже рядом.",
        "Слышишь? Сердце сбивается.",
        "Ещё один удар.",
    ];
    private static readonly string[] Modules =
        ["SPINAL CONNECTION", "MOTOR AMPLIFIER", "TRAUMA BUFFER", "THERMAL CONTROL", "NEURAL VISION"];
    private static readonly string[] Tiers = ["STABLE", "AGGRESSION", "FRENZY", "BERSERK", "REDLINE"];
    public readonly List<AstraImage> Images = [];
    public EntityUid Viewer;
    public AstraComponent? State;
    public float Time, Flash;
    private EntityUid _traceViewer;
    private float _lastActive = -100f;
    private float _lastHeat;
    private float _lastSample;
    private float _ecgPhase;
    internal float BeatAge = 1f;

    public AstraOverlay(IEntityManager entities, IResourceCache cache)
    {
        _entities = entities;
        _brain = cache.GetResource<TextureResource>("/Textures/_DeadSpace/_Soyuz/Effects/Optimism/cortex.png").Texture;
        _veins = cache.GetResource<TextureResource>("/Textures/_DeadSpace/_Soyuz/Effects/Optimism/veins.png").Texture;
        _sprite = entities.System<SpriteSystem>();
        _lookup = entities.System<EntityLookupSystem>();
        _transform = entities.System<SharedTransformSystem>();
        _font = cache.GetFont("/Fonts/NotoSans/NotoSans-Bold.ttf", 12);
        _title = cache.GetFont("/Fonts/NotoSans/NotoSans-Bold.ttf", 20);
    }

    public override OverlaySpace Space => OverlaySpace.WorldSpace | OverlaySpace.ScreenSpace;

    protected override bool BeforeDraw(in OverlayDrawArgs args) =>
        State != null && _entities.TryGetComponent<EyeComponent>(Viewer, out var eye) && args.Viewport.Eye == eye.Eye;

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (State is not { } a)
            return;
        if (args.Space == OverlaySpace.ScreenSpace)
        {
            Panel(args.ScreenHandle, args.ViewportBounds.TopLeft, args.ViewportBounds.Size, a, false);
            return;
        }
        var world = (DrawingHandleWorld) args.DrawingHandle;
        var eye = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        if (a.Vision)
        {
            _targets.Clear();
            _lookup.GetEntitiesIntersecting(args.MapId, args.WorldBounds.Enlarged(1), _targets);
            foreach (var (uid, _) in _targets)
            {
                if (uid == Viewer || !_entities.HasComponent<MobStateComponent>(uid) ||
                    !_entities.TryGetComponent<SpriteComponent>(uid, out var sprite) || !sprite.Visible ||
                    !_entities.TryGetComponent<TransformComponent>(uid, out var xform))
                    continue;
                var parent = xform.ParentUid;
                var hidden = false;
                while (parent.IsValid() && !_entities.HasComponent<MapGridComponent>(parent))
                {
                    if (_entities.HasComponent<InventoryComponent>(parent))
                    {
                        hidden = true;
                        break;
                    }
                    parent = _entities.GetComponent<TransformComponent>(parent).ParentUid;
                }
                if (!hidden)
                    _sprite.RenderSprite((uid, sprite), world, eye, _transform.GetWorldRotation(xform), _transform.GetWorldPosition(xform));
            }
        }
        foreach (var image in Images)
            if (image.Map == args.MapId && _entities.TryGetComponent<SpriteComponent>(image.Dummy, out var sprite))
                _sprite.RenderSprite((image.Dummy, sprite), world, eye, Angle.Zero, image.Pos);
    }

    private void DrawVascularPulse(DrawingHandleScreen h, Vector2 origin, Vector2 size, float strength)
    {
        // A short systolic peak followed by a smaller echo, timed from the audio cue.
        var age = BeatAge;
        var peak = MathF.Exp(-age * 13f);
        var echo = Math.Max(0f, 1f - MathF.Abs(age - .16f) / .075f);
        var beat = Math.Min(1f, peak + .48f * echo);
        var bounds = new UIBox2(origin, origin + size);
        h.DrawTextureRect(_veins, bounds, Color.White.WithAlpha(strength * (.30f + .56f * beat)));
    }

    internal void DrawHud(DrawingHandleScreen handle, Vector2 size)
    {
        if (State is { } state)
            Panel(handle, Vector2.Zero, size, state, true);
    }

    private void Panel(DrawingHandleScreen h, Vector2 origin, Vector2 size, AstraComponent a, bool hud)
    {
        if (!a.Installed && !a.Engaged && a.Instability == 0 && a.Cooldown <= 0)
            return;
        if (size.X <= 0 || size.Y <= 0)
            return;
        var s = hud ? Math.Min(size.X / 1920f, size.Y / 1016f) : Math.Min(size.X / 1440f, size.Y / 810f);
        var w = size.X / s;
        var height = size.Y / s;
        var accent = a.Mode == 2 ? Cyan : Green;
        var ink = Color.FromHex("#D5FFD3");
        var dark = Color.FromHex("#031006").WithAlpha(.48f);
        var pulse = .76f + .22f * MathF.Sin(Time * (5 + a.Rage * .06f));
        var spike = !a.Engaged && a.Spasm is > 0 and <= 1;
        var boot = a.Boot > 0 && a.BootDuration > 0;
        // Normal activation starts at 25 rage. The vascular layer is independent of boot and instability.
        var strength = a.Engaged && !boot ? Math.Clamp((a.Rage-25f)/75f,0f,1f)*.94f : 0f;
        var screen = new UIBox2(origin, origin + size);
        if (!hud && strength > 0)
            DrawVascularPulse(h, origin, size, strength);
        if (!hud && Flash > 0)
            h.DrawRect(screen, Color.FromHex("#ff505a").WithAlpha(.23f * Flash));

        if (hud == boot)
            return;

        Vector2 P(float x, float y) => origin + new Vector2(x, y) * s;
        UIBox2 Rect(float x, float y, float width, float dy) => new(P(x,y), P(x+width,y+dy));
        void Box(float x, float y, float width, float dy, Color col) =>
            h.DrawRect(Rect(x,y,width,dy), col);
        void Text(float x, float y, string line, Color col, float width, float scale = 1f)
        {
            var k = s * scale * .90f;
            var measured = h.GetDimensions(_font, line, k).X;
            if (measured > width * s)
                k *= width * s / measured;
            if (scale >= .8f)
                h.DrawString(_font, P(x,y)+Vector2.One, line, k, Color.Black.WithAlpha(.65f));
            h.DrawString(_font, P(x,y), line, k, col.WithAlpha(scale < .8f ? .63f : .91f));
        }
        void Frame(float x, float y, float width, float dy)
        {
            Box(x,y,width,dy,dark);
            Box(x,y,width,2,accent);
            Box(x,y,3,18,accent);
            Box(x+width-18,y+dy-2,18,2,accent);
        }
        // Diagnostic trace and bus words are decorative. Gameplay values come from State.
        void Trace(float x, float y, float width, float amplitude, float phase, Color col)
        {
            Box(x,y,width,1,col.WithAlpha(.24f));
            var prev = P(x,y);
            for (var i = 0; i <= 144; i++)
            {
                var t = (i / 36f + Time * 1.24f + phase) % 1;
                var v = MathF.Max(0,1-MathF.Abs(t-.45f)*18)
                    - .46f*MathF.Max(0,1-MathF.Abs(t-.52f)*20)
                    + .19f*MathF.Max(0,1-MathF.Abs(t-.71f)*8);
                var next = P(x+width*i/144f,y-amplitude*v);
                h.DrawLine(prev,next,col.WithAlpha(.76f));
                prev = next;
            }
        }
        void Log(float x,float y,int count)
        {
            for (var i=0;i<count;i++)
            {
                var n = ((int)(Time*5)+i)&65535;
                Text(x,y+i*18,$"RX/{n:X4}    MAP  0x{(n*173+71)&65535:X4}    CRC {(n*31)&255:X2}",Green,215,.87f);
            }
        }
        void Center(float y, string line, Font font, Color color)
        {
            var scale = s * Math.Min(1f, 600f * s / Math.Max(1f, h.GetDimensions(font, line, s).X));
            var dim = h.GetDimensions(font, line, scale);
            var pos = origin + new Vector2((size.X - dim.X) * .5f, size.Y * y);
            h.DrawString(font, pos + Vector2.One, line, scale, Color.Black);
            h.DrawString(font, pos, line, scale, color);
        }
        static string L(string key) => Loc.GetString(key);
        if (boot)
        {
            var progress = Math.Clamp(1f-a.Boot/a.BootDuration,0f,1f);
            var done = Math.Min(1f,progress*1.08f);
            var x = w*.5f-650;
            var y = height*.5f-325;
            Frame(x,y,810,650);
            Text(x+28,y+20,"RASSVET   /   CYBERSUN INDUSTRIES      +      ZETA OC",ink,645,1.15f);
            Text(x+28,y+53,"OPTIMISM   //   MK.VII",Green,635,1.75f);
            Text(x+671,y+34,$"{(int)(done*100):000}%",Color.White,122,2f);
            h.DrawTextureRect(_brain,Rect(x+14,y+116,438,438),Color.White.WithAlpha(.38f+.36f*pulse));
            for (var i=0;i<45;i++)
            {
                Box(x+14,y+116+i*10,i%5==0?13:5,1,Green);
                if (i<44)
                    Box(x+30,y+116+i*10,412,1,Green.WithAlpha(.14f));
            }
            var scan = y+120+428*(.5f-.5f*MathF.Cos(progress*6*MathF.PI));
            Box(x+25,scan-6,416,13,Green.WithAlpha(.23f));
            Box(x+25,scan,416,2,ink);
            for (var i=0;i<Modules.Length;i++)
            {
                var ready = done*Modules.Length >= i+1;
                var row = y+140+i*43;
                Text(x+472,row,Modules[i],ready?Color.White:ink,230);
                Text(x+714,row,ready?"[ OK ]":done*Modules.Length>=i?"[ ... ]":"[ -- ]",Green,76);
            }
            Trace(x+472,y+393,302,28,0,Green);
            Trace(x+472,y+446,302,21,.2f,ink);
            Log(x+472,y+476,3);
            Text(x+28,y+567,done>=1?"SYSTEM ONLINE":"CORTEX SCAN    /    SYSTEM BOOT",ink,500);
            Text(x+608,y+572,"powered by MILITECH",Green,168,.72f);
            for (var i=0;i<63;i++)
                Box(x+28+i*12,y+606,9,14,i<done*63?Green:Green.WithAlpha(.2f));
            Box(x+810,y+388,22,2,accent);
            Frame(x+832,y+388,404,184);
            Text(x+850,y+405,"ECG   /   07      +      SIGNAL MATRIX",ink,365);
            for (var i=0;i<54;i++)
            {
                var amp = 12+MathF.Abs(MathF.Sin(i*.28f+Time*3)*MathF.Cos(i*.72f-Time))*89;
                Box(x+850+i*6.8f,y+553-amp,4,amp,Green);
            }
            return;
        }

        const float inset = 108f, panelWidth = 376f, panelHeight = 226f;
        const float left = inset, top = inset;
        var low = height - inset - panelHeight;
        var right = w - inset - panelWidth;
        var ax = right;
        var ay = top;
        if (_traceViewer != Viewer || Time < _lastSample)
        {
            _traceViewer = Viewer;
            _lastActive = -100f;
            _ecgPhase = 0f;
        }
        if (a.Engaged)
        {
            _lastActive = Time;
            _lastHeat = a.Heat;
        }
        var elapsed = Time - _lastActive;
        var decay = !a.Engaged && elapsed >= 0f && elapsed < 8f;
        var load = Math.Clamp(a.Instability / 100f, 0f, 1f);
        var heat = Math.Clamp(a.Heat / 100f, 0f, 1f);
        var total = 0f;
        var damageLine = "DMG   //   NO SIGNAL";
        var burnLine = "BURN  —";
        if (_entities.TryGetComponent<DamageableComponent>(Viewer, out var health))
        {
            var types = health.Damage.DamageDict;
            float Read(string id) => types.TryGetValue(id, out var value) ? value.Float() : 0f;
            total = Math.Max(0f, health.TotalDamage.Float());
            damageLine = $"SLASH {Read("Slash"):0.#}   PIERCING {Read("Piercing"):0.#}   BLUNT {Read("Blunt"):0.#}";
            burnLine = $"BURN  {Read("Heat"):0.#}";
        }
        var injury = Math.Clamp(total / 150f, 0f, 1f);
        _ecgPhase = (_ecgPhase + Math.Clamp(Time - _lastSample, 0f, .2f) * (1.1f + 1.65f * injury)) % 1f;
        _lastSample = Time;
        var tick = (int)(Time*4)&65535;
        var muted = accent.WithAlpha(.34f);
        var glass = dark.WithAlpha(.29f);
        void Bracket(float x,float y,float dx,float dy)
        {
            Box(x,y,dx,dy,glass);
            Box(x,y,66,2,accent);
            Box(x,y,2,23,accent);
            Box(x+dx-36,y+dy-2,36,2,muted);
            Box(x+dx-2,y+dy-19,2,19,muted);
        }
        Bracket(left,top,panelWidth,panelHeight);
        Text(left+15,top+9,"OPTIMISM    //    MK.VII",accent,328,1.55f);
        h.DrawTextureRect(_brain,Rect(left+12,top+53,100,100),Color.White.WithAlpha(.68f));
        Text(left+122,top+49,$"NEURAL   /   {a.Stage}",ink,222,1.25f);
        Text(left+122,top+80,$"INSTABILITY   {a.Instability}%",a.Stage>=4?Green:Color.White,222,1.18f);
        var neural = P(left+122,top+129);
        Box(left+122,top+129,238,1,muted);
        for (var i=0;i<=119;i++)
        {
            var t = i*.18f + Time*3f;
            var wave = 5f*MathF.Sin(t) + 2f*MathF.Cos(t*2.7f)
                + load*(8f*MathF.Sin(t*4.8f)+9f*MathF.Cos(i*2.9f+Time*19f)*MathF.Sin(t*.57f));
            var point = P(left+122+i*2,top+129-wave);
            if (i>0) h.DrawLine(neural,point,load>=.9f ? Amber : accent);
            neural = point;
        }
        for (var i=0;i<3;i++)
        {
            var n = tick+i;
            var op = (n%3) switch { 0=>"LD.R   V7, [SP+0C]",1=>"XOR    D3, 0xFF",_=>"MOV   AX, R08" };
            Text(left+16,top+157+i*20,$"{(n*16)&65535:X4}    {op}    //    {(n*173)&255:X2}",accent,322,.91f);
        }
        Bracket(ax,ay,panelWidth,panelHeight);
        var signal = decay ? Cyan : heat >= .9f && a.Engaged ? Amber : accent;
        Text(ax+16,ay+12,decay ? "AXON   /   DISCHARGE" : a.Engaged ? "AXON   /   THERMAL" : "AXON   /   STANDBY",signal,244,1.22f);
        Text(ax+280,ay+13,decay ? $"{8f-elapsed:0.0} s" : a.Engaged ? $"{a.Heat:0}%" : "IDLE",ink,84,1.15f);
        for (var i=0;i<=8;i++) Box(ax+16+i*43,ay+52,1,124,muted);
        for (var i=0;i<=4;i++) Box(ax+16,ay+52+i*31,344,1,muted);
        var last = P(ax+16,ay+114);
        for (var i=0;i<=172;i++)
        {
            var t = i/172f;
            var phase = t*22f-Time*4f;
            var wave = decay
                ? (25f+.3f*_lastHeat)*MathF.Exp(-elapsed*.36f-t*2f)*MathF.Sin(phase*1.7f)
                : a.Engaged
                    ? (10f+19f*heat)*MathF.Sin(phase+heat*MathF.Cos(phase*3f)) +
                        heat*heat*(17f*MathF.Sin(i*2.4f+Time*18f)+11f*MathF.Cos(phase*5.2f))
                    : 4f*MathF.Sin(phase*.5f);
            var point=P(ax+16+i*2,ay+114-wave);
            if (i>0) h.DrawLine(last,point,signal);
            last=point;
        }
        Text(ax+16,ay+188,decay ? "RX   //   BLEED OFF" : "PLL   //   LOCK     0xE7",ink,230,.93f);
        for (var i=0;i<12;i++)
            Box(ax+246+i*10,ay+194,6,9,i<12*(decay ? 1f-elapsed/8f : a.Engaged ? heat : 0f) ? signal : muted);

        var mid = w*.5f;
        var baseY = height-130f;
        void Rail(float y, string label, bool spectrum)
        {
            Box(mid-268,y,536,36,glass);
            var k = s*.82f;
            var labelWidth = h.GetDimensions(_font,label,k).X;
            h.DrawString(_font,P(mid,y+10)-new Vector2(labelWidth*.5f,0),label,k,accent);
            for (var side=-1;side<=1;side+=2)
            {
                Box(side<0?mid-268:mid+92,y+18,176,1,muted);
                for (var i=0;i<=21;i++)
                {
                    var amp = spectrum ? 3f+16f*MathF.Abs(MathF.Sin(Time*2+i*.55f)*MathF.Cos(i*.31f))
                        : i%5==0 ? 17f : 7f;
                    Box(mid+side*(96+i*8)-1,y+18-amp*.5f,2,amp,i%5==0?accent:muted);
                }
            }
        }
        Rail(32,"ZETA   /   SYS.07",false);
        Rail(baseY,"LINK   //   C7",true);
        void Side(float x,float y,float dx,float dy,bool mirror)
        {
            Box(x,y,dx,dy,glass);
            var edge = mirror ? x+dx-4 : x+2;
            Box(edge,y,2,dy,muted);
            for (var i=0;i<=30;i++)
            {
                var len = i%5==0?25:10;
                Box(mirror?edge+2-len:edge,y+i*(dy-2)/30,len,2,i%5==0?accent:muted);
            }
            Box(x+3,y+(dy-4)*(.5f+.45f*MathF.Sin(Time*.93f)),dx-6,3,accent);
            for(var i=0;i<18;i++)
            {
                var len = 6+22*MathF.Abs(MathF.Sin(i*.53f+Time*1.7f));
                Box(mirror?x+7:x+dx-7-len,y+50+i*(dy-100)/17,len,4,muted);
            }
            Text(x+12,y+12,mirror?"MUX":"DMA",ink,dx-23,.91f);
            Text(x+12,y+dy-37,mirror?"08":"04",accent,dx-23,.88f);
        }
        Bracket(left,low,panelWidth,panelHeight);
        Text(left+16,low+16,$"{L("astra-debt")}  {a.Trauma:0.0}",ink,297,1.34f);
        Text(left+16,low+183,$"reg[0x07]   <-   0x{(tick*79)&65535:X4}    |    DMA / 16",accent,296,.92f);
        var barY = low;
        Bracket(right,barY,panelWidth,panelHeight);
        Text(right+14,barY+152,damageLine,ink,257,.94f);
        Text(right+284,barY+152,burnLine,Amber,80,.94f);
        Box(right+14,barY+199,262,1,muted);
        var previous = P(right+14,barY+199);
        for (var i=0;i<=180;i++)
        {
            var t = (i/180f*(3f+2f*injury)+1f-_ecgPhase)%1f;
            var v = Math.Max(0f,1f-MathF.Abs(t-.44f)*18f)
                -.53f*Math.Max(0f,1f-MathF.Abs(t-.52f)*20f)
                +.18f*Math.Max(0f,1f-MathF.Abs(t-.73f)*9f);
            var point = P(right+14+262f*i/180f,barY+199-(12f+9f*injury)*v-3f*injury*MathF.Sin(i*1.4f+Time*10));
            if (i>0) h.DrawLine(previous,point,injury>=.67f ? Amber : accent);
            previous = point;
        }
        Text(right+286,barY+177,"DMG",accent,76,.84f);
        Text(right+286,barY+194,$"{total:0.#}",ink,76,1.03f);
        if (a.Engaged)
        {
            Side(inset,height*.5f-144,70,288,false);
            Side(w-inset-70,height*.5f-144,70,288,true);
            var mode = a.Blood > 0 ? "КИБЕРПСИХОЗ" : a.Mode switch { 3 => "LIMITER RELEASE", 2 => "EMERGENCY COOLING", _ => Tiers[AstraRules.Tier(a.Rage)] };
            Text(left+16,low+56,$"{L("astra-shield")}  {L(a.Protected ? "astra-yes" : "astra-no")}",Color.White,297,1.24f);
            Text(left+16,low+96,$"DMG ×{a.Power:0.##}    ATK ×{a.Rate:0.##}    MOV ×{a.Move:0.##}",ink,297,1.24f);
            var alive = _entities.TryGetComponent<MobStateComponent>(Viewer, out var wearer) &&
                wearer.CurrentState == Content.Shared.Mobs.MobState.Alive;
            var limiterStatus = AstraRules.LimiterStatus(a, alive);
            var status = limiterStatus switch
            {
                AstraLimiterStatus.Cooling => L("astra-cooling"),
                AstraLimiterStatus.Release => "LIMITER RELEASE",
                AstraLimiterStatus.Psychosis => "ОХЛАЖДЕНИЕ ОТКЛ.",
                AstraLimiterStatus.Automatic => "АВТОВЗВОД • БЕЗ ОТМЕНЫ",
                AstraLimiterStatus.Manual => "ВЗВЕДЁН ВРУЧНУЮ",
                _ when a.Heat >= 90 => L("astra-safe"),
                _ => $"{L("astra-slot")} • {L(a.Armor ? "astra-busy" : "astra-free")}",
            };
            Text(left+16,low+136,status,accent,297,1.24f);
            var y = barY;
            Text(right+14,y+12,mode,accent,236,1.4f);
            Text(right+267,y+12,$"{(a.Blood > 0 ? a.Blood : a.Mode == 1 ? a.Remaining : a.Phase):0.0} s",Color.White,100,1.4f);
            void Gauge(float dy,string label,float value,Color color)
            {
                Text(right+14,y+dy,label,ink,86,1.22f);
                Box(right+105,y+dy+8,173,7,color.WithAlpha(.22f));
                Box(right+105,y+dy+8,1.73f*Math.Clamp(value,0f,100f),6,color);
                Text(right+292,y+dy,$"{(int)value}%",Color.White,70,1.22f);
            }
            Gauge(42,"RAGE",a.Rage,Green);
            Gauge(68,"HEAT",a.Heat,a.Mode==2?Cyan:a.Heat>=90?Amber:Green);
            Box(right+14,y+95,344,1,accent);
            // Server countdowns pause during emergency cooling. A zero timer does not imply enough rage.
            void Skill(int slot, string label, float seconds)
            {
                var x = mid - 268 + slot*136;
                var row = baseY-56;
                var pending = seconds > 0f && a.Mode != 3;
                var tint = a.Mode != 1 ? muted : pending ? Amber : accent;
                Box(x,row,128,48,dark);
                Box(x,row,2,48,tint);
                Text(x+10,row+3,label,ink,114,.9f);
                var timer = a.Mode == 3 ? "LOCK" : pending ?
                    $"{MathF.Ceiling(seconds*10f)/10f:0.0} с" : a.Mode == 2 ? "ПАУЗА" : "КД  —";
                Text(x+10,row+21,timer,tint,114,1.08f);
            }
            Skill(0,"РЫВОК",a.Dash);
            Skill(1,"ВОЛНА",a.Pulse);
            Skill(2,"БОЛЬ",a.Pain);
            Skill(3,"ЛЕЧЕНИЕ",a.Repair);
            var limiter = limiterStatus switch
            {
                AstraLimiterStatus.Release => $"RELEASE   /   {a.Phase:0.0} с",
                AstraLimiterStatus.Cooling => $"COOLING   /   {a.Phase:0.0} с",
                AstraLimiterStatus.Psychosis => "BYPASS   //   КИБЕРПСИХОЗ",
                AstraLimiterStatus.Automatic => "АВТОМАТИЧЕСКИ ПРИ 100% НАГРЕВА",
                AstraLimiterStatus.Manual => "ВРУЧНУЮ • НАЖМИ ДЛЯ ОТМЕНЫ",
                AstraLimiterStatus.Available => "ВЫБОР ДОСТУПЕН",
                AstraLimiterStatus.NeedHeat => "ДОСТУП С 50% НАГРЕВА",
                _ when a.PsychosisIn > 0 => "БЛОКИРОВКА • ПСИХОЗ",
                _ when a.Stage >= 5 => "БЛОКИРОВКА • V СТАДИЯ",
                _ => "ВЫБОР ЗАБЛОКИРОВАН",
            };
            Text(right+14,y+99,"LIMITER   //   SYS.05",muted.WithAlpha(.85f),344,.9f);
            Text(right+14,y+119,limiter,a.Arm || a.Mode == 3 ? Amber : accent,344,1.05f);
        }
        else
        {
            Text(left+16,low+66,a.PsychosisIn > 0 ? "ДО ОТКАЗА НЕРВНОЙ СИСТЕМЫ" : a.Cooldown>0 ?
                $"{L("astra-cooldown")}   {a.Cooldown:0.0} s" : a.Locked ? L("astra-lock") : L("astra-ready"),accent,297,1.24f);
            Text(left+16,low+119,a.Stage==5 ? L("astra-lack") : $"{L("astra-rest")}   {a.Recovery:0.0} s",ink,297,1.24f);
            var bus = barY;
            Text(right+14,bus+8,"KING   /   CORTEX BUS     07",accent,297,1.24f);
            Log(right+14,bus+44,4);
            Box(right+14,bus+135,344,1,muted);
        }
        const float warningTitleY = 112f;
        const float warningDetailY = 151f;
        const string psychosisHeading = "CYBERPSYCHOSIS DETECTED";
        if (a.PsychosisIn > 0 && a.Blood <= 0)
        {
            var seconds = Math.Ceiling(a.PsychosisIn * 10) / 10;
            Center(warningTitleY / height, "CRITICAL WARNING", _title, HeartAlert.WithAlpha(pulse));
            Center(warningDetailY / height, $"ОТКАЗ НЕРВНОЙ СИСТЕМЫ   //   {seconds:0.0} с", _font, Color.White);
        }
        else if (a.Stage >= 3 && a.Blood <= 0)
        {
            h.DrawRect(new UIBox2(origin, origin + size), Green.WithAlpha(pulse), false);
            var (heading, detail) = a.Stage switch
            {
                3 => (psychosisHeading, "Обнаружены признаки киберпсихоза. Рекомендуется стабилизация."),
                4 => ("NEURAL FAILURE IMMINENT", "Нарушена работа нейроинтерфейса. Возможен самопроизвольный запуск."),
                _ => ("CRITICAL WARNING", "Риск отказа нервной системы. Киберпсихоз неизбежен."),
            };
            Center(warningTitleY / height, heading, _title, Green);
            Center(warningDetailY / height, detail, _font, Color.White);
            if (AstraRules.ReleaseTriggersPsychosis(a))
                Center((warningDetailY + 28f) / height, $"Снятие ограничителей вызовет киберпсихоз через {AstraRules.PsychosisDelay:0} с.", _font, Amber);
        }
        if (a.Blood > 0 && a.Engaged)
        {
            var wave = .65f + .35f * MathF.Sin(Time * 6f);
            if (_phraseIndex < 0 || _phraseViewer != Viewer || Time < _phraseStart)
            {
                _phraseViewer = Viewer;
                _phraseSeed = unchecked((uint)(Time * 1000f) + 71u);
                _phraseIndex = -1;
            }
            if (_phraseIndex < 0 || Time - _phraseStart >= _phraseDelay)
            {
                _phraseIndex = _phraseIndex < 0 ? 0 :
                    (_phraseIndex + 1 + (int)(PhraseSample() * (PsychosisLines.Length - 1))) % PsychosisLines.Length;
                _phraseStart = Time;
                _phraseDelay = 2.4f + 2.1f * PhraseSample();
                _phraseX = .32f + .36f * PhraseSample();
                _phraseY = .36f + .16f * PhraseSample();
                if (MathF.Abs(_phraseX - .5f) < .09f && _phraseY > .44f)
                    _phraseY -= .10f;
            }
            var phraseAge = Time - _phraseStart;
            if (phraseAge < 2f)
            {
                var phraseAlpha = Math.Clamp((2f - phraseAge) / .4f, 0f, 1f);
                var phraseText = PsychosisLines[_phraseIndex];
                var phraseScale = s * Math.Min(1f, 540f * s / Math.Max(1f, h.GetDimensions(_title, phraseText, s).X));
                var phraseSize = h.GetDimensions(_title, phraseText, phraseScale);
                var phrasePos = origin + new Vector2(size.X * _phraseX, size.Y * _phraseY) - phraseSize * .5f;
                h.DrawString(_title, phrasePos + Vector2.One, phraseText, phraseScale, Color.Black.WithAlpha(phraseAlpha));
                h.DrawString(_title, phrasePos, phraseText, phraseScale, Color.FromHex("#FF505A").WithAlpha(phraseAlpha));
            }
            Center(warningTitleY / height, psychosisHeading, _title, Green.WithAlpha(wave));
            Center(.62f, $"ДО ОСТАНОВКИ СЕРДЦА   {a.Blood:0.0} с", _font, Green.WithAlpha(wave));

            // A hit only matters when this deadline comes before the 60 s lifetime.
            var hitLeft = a.BloodHitSeconds;
            if (hitLeft is > 0 and <= HeartWarningSeconds && hitLeft < a.Blood)
            {
                const float alertY = warningDetailY;
                var alertColor = hitLeft <= 1.5 ? HeartAlert : Amber;
                var blink = .76f + .24f * MathF.Sin(Time * MathF.Tau * 1.5f);
                var alertInk = alertColor.WithAlpha(blink);
                var tenthsLeft = Math.Ceiling(hitLeft * 10) / 10;
                var fraction = (float) (hitLeft / HeartWarningSeconds);

                Box(mid - 304f, alertY, 608f, 78f, HeartPanel);
                Box(mid - 304f, alertY, 3f, 78f, alertInk);
                Box(mid + 301f, alertY, 3f, 78f, alertInk);
                Center((alertY + 6f) / height, $"УГРОЗА ИНФАРКТА   //   {tenthsLeft:0.0} с", _title, alertInk);
                Center((alertY + 41f) / height, "УДАРЬ ЖИВУЮ ЦЕЛЬ В БЛИЖНЕМ БОЮ", _font, Color.White);
                Box(mid - 284f, alertY + 69f, 568f, 3f, alertColor.WithAlpha(.22f));
                Box(mid - 284f * fraction, alertY + 69f, 568f * fraction, 3f, alertInk);
            }
        }
        else
            _phraseIndex = -1;
        if (a.Auto > 0 || spike)
            Center(.34f, spike ? "NEURAL SPIKE" : L("astra-auto"), _title, Green);
    }

}
