// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Generic;
using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Credits;

[Serializable, NetSerializable]
public sealed class SoyuzCreditRowDto
{
    public string Id = "";
    public string Title = "";
    public string Text = "";
    public string Value = "";
    public bool Highlight;
    public float Progress = -1f;
}

[Serializable, NetSerializable]
public sealed class SoyuzCreditExtrasDto
{
    public List<SoyuzCreditRowDto> Emotes = new();
    public List<SoyuzCreditRowDto> Sounds = new();
    public List<SoyuzCreditRowDto> Wishes = new();
    public List<SoyuzCreditRowDto> Achievements = new();
    public List<SoyuzCreditRowDto> Records = new();
    public List<SoyuzCreditRowDto> Characters = new();
    public List<SoyuzCreditRowDto> Dossier = new();
    public string Streak = "";
    public bool HasSignature;
}

[Serializable, NetSerializable]
public sealed class SoyuzCreditsWishMessage : EuiMessageBase
{
    public string ProductId = "";
    public bool Add;
}

[Serializable, NetSerializable]
public sealed class SoyuzCreditsUseMessage : EuiMessageBase
{
    public string ProductId = "";
}

[Serializable, NetSerializable]
public sealed class SoyuzCreditsCharacterMessage : EuiMessageBase
{
    public string Name = "";
}

[Serializable, NetSerializable]
public sealed class SoyuzCreditsSignatureMessage : EuiMessageBase
{
    public string Text = "";
}
