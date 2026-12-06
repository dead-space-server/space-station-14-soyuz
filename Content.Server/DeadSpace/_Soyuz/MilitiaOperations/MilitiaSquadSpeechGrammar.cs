// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT

using Robust.Shared.Map;

namespace Content.Server.DeadSpace._Soyuz.MilitiaOperations;

public sealed partial class MilitiaSquadSpeechSystem
{
    private string Compose(MilitiaSpeechSquad squad, MilitiaSquadSpeechComponent speaker, MilitiaSpeechLine line, EntityUid listener)
    {
        var recipient = squad.Members.GetValueOrDefault(listener)?.Callsign;
        var location = Direction(line.Speaker, line.Position);
        var detailed = speaker.Style == MilitiaSpeechStyle.Formal ||
            speaker.Style == MilitiaSpeechStyle.Medic && line.Key.Kind is MilitiaSpeechKind.Treating or MilitiaSpeechKind.Treated;
        var variant = speaker.PhraseVariant++ % 2 == (detailed ? 1 : 0);
        var phrase = Build(variant);
        if (phrase == speaker.LastLine)
            phrase = Build(!variant);
        speaker.LastLine = phrase;
        return phrase;

        string Build(bool alternate)
        {
            var phrase = line.Key.Kind switch
            {
                MilitiaSpeechKind.Contact => alternate ? Clause("see", Word("hostile-object")) : Word("contact"),
                MilitiaSpeechKind.LostContact => alternate ? Clause("lost", Word("contact-object")) : Word("last-contact"),
                MilitiaSpeechKind.Grenade => Word("grenade"),
                MilitiaSpeechKind.UnderFire => Word("under-fire"),
                MilitiaSpeechKind.ThroughGlass => Clause("under-fire", Word("through-glass")),
                MilitiaSpeechKind.BlockedSector => alternate ? Word("sector-blocked") : Clause("cant-fire", Word("in-sector")),
                MilitiaSpeechKind.Reloading => alternate ? Clause("changing", Word("magazine")) : Word("reloading"),
                MilitiaSpeechKind.Reloaded => alternate ? Word("weapon-ready") : Word("ready"),
                MilitiaSpeechKind.Covering => alternate ? Clause("holding", Word("sector-object")) : Word("covering"),
                MilitiaSpeechKind.Retreating => alternate ? Clause("withdrawing", Word("to-cover")) : Word("withdrawing"),
                MilitiaSpeechKind.Wounded => alternate ? Clause("need", Word("help-object")) : Word("wounded"),
                MilitiaSpeechKind.Approaching => Clause("approaching", recipient == null ? Word("to-patient") : Word("toward-you")),
                MilitiaSpeechKind.Treating => alternate ? Clause("treating", Word("wound-object")) : Word("treatment-active"),
                MilitiaSpeechKind.Treated => alternate ? Word("treatment-done") : Word("help-given"),
                MilitiaSpeechKind.NoPath => Clause("cant-reach", recipient == null ? Word("to-patient") : Word("toward-you")),
                _ => Word("ready"),
            };
            if (location != null)
                phrase = Loc.GetString("militia-speech-locate", ("statement", phrase), ("where", location));
            if (line.Key.Kind == MilitiaSpeechKind.Approaching && line.Call?.Delivered == true && recipient != null)
                phrase = Loc.GetString("militia-speech-ack", ("acknowledgment", Word(alternate ? "understood" : "received")), ("statement", phrase));
            if (recipient != null)
                phrase = Loc.GetString("militia-speech-address", ("recipient", recipient), ("statement", phrase));
            return phrase + (line.Urgent ? "!" : ".");
        }

        string Word(string key) => Loc.GetString("militia-speech-word-" + key);
        string Clause(string verb, string argument)
            => Loc.GetString("militia-speech-clause", ("verb", Word(verb)), ("argument", argument));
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
