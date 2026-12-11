using System;
using Xunit;

namespace Diligent.Engine.Project.Tests;

/// The quality level a game starts at: the player's saved choice while the game still lists it,
/// else the manifest's default (a dist's is its export preset's) while listed, else the list's
/// last; none at all when the game lists no levels (the engine's own highest).
public sealed class QualityLevelTests
{
    [Fact]
    public void TheLevelAGameStartsAtInOrderOfWhoChoseIt()
    {
        ProjectSettings settings = new ProjectSettings();
        Guid low = new Guid(0x11, 0x12, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        Guid medium = new Guid(0x13, 0x14, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        Guid high = new Guid(0x15, 0x16, 0, 0, 0, 0, 0, 0, 0, 0, 0);

        // No levels: none, whatever a save says.
        Assert.Equal(Guid.Empty, settings.StartupQuality(Guid.Empty));
        Assert.Equal(Guid.Empty, settings.StartupQuality(low));

        // Levels without a default: the list's last.
        settings.QualityLevelIds.Add(low);
        settings.QualityLevelIds.Add(medium);
        settings.QualityLevelIds.Add(high);
        Assert.Equal(high, settings.StartupQuality(Guid.Empty));

        // The manifest's default (the project's, or a dist's from its preset).
        settings.DefaultQualityId = medium;
        Assert.Equal(medium, settings.StartupQuality(Guid.Empty));

        // The player's own choice over both.
        Assert.Equal(low, settings.StartupQuality(low));

        // A saved level the game no longer lists is ignored, and so is a default it does not list.
        Guid gone = new Guid(0x17, 0x18, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        Assert.Equal(medium, settings.StartupQuality(gone));
        settings.DefaultQualityId = gone;
        Assert.Equal(high, settings.StartupQuality(Guid.Empty));
        Assert.True(settings.IsQualityLevel(medium));
        Assert.False(settings.IsQualityLevel(gone));
    }
}
