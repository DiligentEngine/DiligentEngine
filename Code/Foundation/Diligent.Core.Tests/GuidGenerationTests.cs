namespace Diligent.Core.Tests;

using System;
using System.Text;
using Xunit;

public sealed class GuidGenerationTests
{
    /// RFC 9562, Appendix B.2: the DNS namespace and "www.example.com".
    [Fact]
    public void ANamesGuidIsTheRfcSha256FormTheSameForTheSameSpaceAndName()
    {
        Guid dns = Guid.Parse("6ba7b810-9dad-11d1-80b4-00c04fd430c8");
        Guid named = GuidGeneration.FromName(dns, Encoding.UTF8.GetBytes("www.example.com"));
        Assert.Equal(Guid.Parse("5c146b14-3c52-8afd-938a-375d0df1fbf6"), named);
        Assert.NotEqual(named, GuidGeneration.FromName(dns, Encoding.UTF8.GetBytes("www.example.org")));
    }

    /// A Guid named by a Guid: the C++ engine derives the same one, so a prefab member's id is
    /// the same whichever engine loaded the scene.
    [Fact]
    public void AGuidNamedByAGuidIsTheSameInEitherEngine()
    {
        Guid space = Guid.Parse("6ba7b811-9dad-11d1-80b4-00c04fd430c8");
        Guid name = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");
        Assert.Equal(Guid.Parse("55dfefbc-6978-8810-af45-652a7475ab36"), GuidGeneration.FromName(space, name));
        Assert.NotEqual(GuidGeneration.FromName(space, name), GuidGeneration.FromName(name, space));
    }
}
