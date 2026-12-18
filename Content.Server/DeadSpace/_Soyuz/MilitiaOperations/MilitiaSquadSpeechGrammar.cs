// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT

using Robust.Shared.Map;

namespace Content.Server.DeadSpace._Soyuz.MilitiaOperations;

public sealed partial class MilitiaSquadSpeechSystem
{
    private string Compose(MilitiaSpeechSquad squad, MilitiaSquadSpeechComponent speaker, MilitiaSpeechLine line, EntityUid listener)
    {
        const int standardVariants = 4;
        var kind = line.Key.Kind;
        var recipient = squad.Members.GetValueOrDefault(listener)?.Callsign;
        var variant = _random.Next(standardVariants + 1);
        if (variant == standardVariants)
            variant = speaker.PreferredPhraseVariant;
        if (kind is MilitiaSpeechKind.Contact or MilitiaSpeechKind.BlockedSector or MilitiaSpeechKind.Reloading
            or MilitiaSpeechKind.Reloaded or MilitiaSpeechKind.Covering or MilitiaSpeechKind.Retreating
            or MilitiaSpeechKind.Wounded or MilitiaSpeechKind.Treating or MilitiaSpeechKind.NoPath
            && _random.Next(20) == 0)
            variant = standardVariants;
        if (speaker.LastPhraseKind == kind && speaker.LastPhraseVariant == variant)
            variant = (variant + _random.Next(1, standardVariants)) % standardVariants;
        speaker.LastPhraseKind = kind;
        speaker.LastPhraseVariant = variant;

        LocId key = kind switch
        {
            MilitiaSpeechKind.Contact => "militia-speech-contact",
            MilitiaSpeechKind.LostContact => "militia-speech-lost-contact",
            MilitiaSpeechKind.Grenade => "militia-speech-grenade",
            MilitiaSpeechKind.UnderFire => "militia-speech-under-fire",
            MilitiaSpeechKind.ThroughGlass => "militia-speech-through-glass",
            MilitiaSpeechKind.BlockedSector => "militia-speech-blocked-sector",
            MilitiaSpeechKind.Reloading => "militia-speech-reloading",
            MilitiaSpeechKind.Reloaded => "militia-speech-reloaded",
            MilitiaSpeechKind.Covering => "militia-speech-covering",
            MilitiaSpeechKind.Retreating => "militia-speech-retreating",
            MilitiaSpeechKind.Wounded => "militia-speech-wounded",
            MilitiaSpeechKind.Approaching => "militia-speech-approaching",
            MilitiaSpeechKind.Treating => "militia-speech-treating",
            MilitiaSpeechKind.Treated => "militia-speech-treated",
            MilitiaSpeechKind.NoPath => "militia-speech-no-path",
            _ => "militia-speech-reloaded",
        };
        var phrase = kind is MilitiaSpeechKind.Approaching or MilitiaSpeechKind.NoPath
            ? Loc.GetString(key, ("variant", variant),
                ("toward", Loc.GetString(recipient == null ? "militia-speech-to-patient" : "militia-speech-toward-you")))
            : Loc.GetString(key, ("variant", variant));

        var location = Direction(line.Speaker, line.Position);
        if (location != null)
            phrase = Loc.GetString("militia-speech-locate", ("statement", phrase), ("where", location));
        if (recipient != null)
        {
            if (kind == MilitiaSpeechKind.Approaching && line.Call?.Delivered == true)
                phrase = Loc.GetString("militia-speech-ack", ("variant", variant), ("statement", phrase));
            phrase = Loc.GetString("militia-speech-address", ("recipient", recipient), ("statement", phrase));
        }
        return phrase + (line.Urgent ? "!" : ".");
    }

    private string? Direction(EntityUid speaker, MapCoordinates? position)
    {
        if (position is not { } target)
            return null;
        var origin = _transform.GetMapCoordinates(speaker);
        if (origin.MapId != target.MapId)
            return null;
        var offset = target.Position - origin.Position;
        if (offset.LengthSquared() < 1f)
            return Loc.GetString("militia-speech-nearby");
        if (Transform(speaker).GridUid is { } grid)
            offset = new Angle(-_transform.GetWorldRotation(grid).Theta).RotateVec(offset);
        return Loc.GetString(MathF.Abs(offset.X) > MathF.Abs(offset.Y)
            ? offset.X > 0 ? "militia-speech-east" : "militia-speech-west"
            : offset.Y > 0 ? "militia-speech-north" : "militia-speech-south");
    }
}
