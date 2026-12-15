using System;
using System.Collections.Generic;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// After each cook, the references its reload revealed cook in rounds: each round asks for those
/// that wait for the cook and were not asked for yet, and the rounds end, and start over, when one
/// adds nothing new.
public sealed class ReferenceCookRoundsTests
{
    [Fact]
    public void EachRoundAsksForTheRevealedReferencesOnceUntilARoundAddsNone()
    {
        Guid terrain = Guid.NewGuid();
        Guid weights = Guid.NewGuid();
        Guid albedo = Guid.NewGuid();
        Guid deleted = Guid.NewGuid(); // a reference with no source: it never waits for the cook
        bool Waits(Guid id) => id != deleted;

        ReferenceCookRounds rounds = new ReferenceCookRounds();

        // The page's first bind: only the terrain is known, and the deleted reference does not cook.
        Assert.Equal([terrain], rounds.Next([terrain, deleted], Waits));

        // The terrain cooked and reloaded: its product names the weights and the albedo.
        Assert.Equal([weights, albedo], rounds.Next([weights, albedo, deleted], Waits));

        // The albedo's cook made no product: it is not asked for again, and the rounds end.
        Assert.Empty(rounds.Next([albedo], Waits));

        // A later cook starts the rounds over: the albedo may be asked for once more.
        Assert.Equal([albedo], rounds.Next([albedo], Waits));
    }
}
