using System;
using Xunit;

namespace Diligent.Editor.Core.Tests;

/// Every editor filter field finds a thing by its name or its guid.
public sealed class SearchFilterTests
{
    [Fact]
    public void ANamePartOrAGuidWholeOrByItsFirstDigits()
    {
        Guid id = Guid.Parse("3f2a9c1e-7b44-4d0e-9a51-0c6e2b8d7f13");
        Assert.True(SearchFilter.NameOrGuidMatches("Crate", id, string.Empty));
        Assert.True(SearchFilter.NameOrGuidMatches("Crate", id, "RAT"));
        Assert.False(SearchFilter.NameOrGuidMatches("Crate", id, "barrel"));
        Assert.True(SearchFilter.NameOrGuidMatches("Crate", id, "3f2a"));
        Assert.True(SearchFilter.NameOrGuidMatches("Crate", id, "3F2A9C1E-7B44"));
        Assert.True(
            SearchFilter.NameOrGuidMatches("Crate", id, "{3f2a9c1e7b444d0e9a510c6e2b8d7f13}"));

        // Under four digits: a name only.
        Assert.False(SearchFilter.NameOrGuidMatches("Crate", id, "3f2"));

        // Not the guid's beginning.
        Assert.False(SearchFilter.NameOrGuidMatches("Crate", id, "4d0e"));

        Assert.True(SearchFilter.FilterAsGuid(" {3F2A9C1E-7B44-4D0E-9A51-0C6E2B8D7F13} ",
            out Guid whole));
        Assert.Equal(id, whole);
        Assert.False(SearchFilter.FilterAsGuid("3f2a9c1e", out _));
        Assert.False(SearchFilter.FilterAsGuid("Crate", out _));
    }
}
