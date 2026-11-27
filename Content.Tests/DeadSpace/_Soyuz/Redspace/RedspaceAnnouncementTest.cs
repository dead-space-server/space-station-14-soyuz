// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.DeadSpace._Soyuz.Redspace;
using NUnit.Framework;

namespace Content.Tests.DeadSpace._Soyuz.Redspace;

[TestFixture]
[TestOf(typeof(RedspaceAnnouncementEntry))]
public sealed class RedspaceAnnouncementTest
{
    private static RedspaceAnnouncementEntry Entry(string rising, string falling)
    {
        return new RedspaceAnnouncementEntry { Rising = rising, Falling = falling };
    }

    [Test]
    public void Rising_UsesRisingText()
    {
        Assert.That(Entry("up", "down").GetMessage(true), Is.EqualTo("up"));
    }

    [Test]
    public void Falling_UsesFallingText()
    {
        Assert.That(Entry("up", "down").GetMessage(false), Is.EqualTo("down"));
    }

    [Test]
    public void EmptyText_ReturnsNull()
    {
        var entry = Entry("up", string.Empty);

        Assert.That(entry.GetMessage(false), Is.Null);
        Assert.That(entry.GetMessage(true), Is.Not.Null);
    }

    [Test]
    public void DefaultEntry_HasNoMessages()
    {
        var entry = new RedspaceAnnouncementEntry();

        Assert.That(entry.GetMessage(true), Is.Null);
        Assert.That(entry.GetMessage(false), Is.Null);
    }
}
