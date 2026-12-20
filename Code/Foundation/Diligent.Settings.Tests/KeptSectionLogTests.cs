using System;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Xunit;
using static Diligent.Xml.Serialization.XmlFormat;

namespace Diligent.Settings.Tests;

/// A section kept unread is a warning, unless the reader said the file holds other programs'
/// sections: then it is kept all the same, without one. Alone, since it listens on the global
/// logger.
[Collection("GlobalLogger")]
public class KeptSectionLogTests
{
    [Fact]
    public void AKeptSectionWarnsUnlessOthersAreExpected()
    {
        SerializerFactory factory = XmlSerializerFactory();
        MemoryStream stored = new MemoryStream();
        Settings source = new Settings();
        source.Section<SectionX>().X = 4;
        Assert.True(source.Save(stored, factory).IsOk);
        SerializableRegistry withoutX = new SerializableRegistry();

        ILogger? previous = GlobalLogger.Detach();
        RingLogger ring = new RingLogger(64, LogLevel.Debug, "test");
        GlobalLogger.Init(ring);
        try
        {
            Assert.Equal(1, Kept(stored, factory, withoutX, false));
            Assert.Equal(LogLevel.Warning, KeptLevel(ring));

            ring.Clear();
            Assert.Equal(1, Kept(stored, factory, withoutX, true));
            Assert.Equal(LogLevel.Debug, KeptLevel(ring));
        }
        finally
        {
            _ = GlobalLogger.Detach();
            if (previous != null)
            {
                GlobalLogger.Init(previous);
            }
        }
    }

    private static int Kept(MemoryStream stored, SerializerFactory factory,
        SerializableRegistry types, bool othersExpected)
    {
        Assert.Equal(0, stored.Seek(0, System.IO.SeekOrigin.Begin));
        Settings store = new Settings();
        Assert.True(store.Load(stored, factory, types, othersExpected).IsOk);
        return store.UnknownSectionCount;
    }

    /// The level the kept section was logged at.
    private static LogLevel KeptLevel(RingLogger ring)
    {
        for (int i = 0; i < ring.Count; i++)
        {
            if (ring.GetMessage(i).Contains("preserving unknown section", StringComparison.Ordinal))
            {
                return ring.GetLevel(i);
            }
        }

        Assert.Fail("the kept section was not logged");
        return LogLevel.None;
    }
}

[CollectionDefinition("GlobalLogger", DisableParallelization = true)]
public sealed class GlobalLoggerCollection
{
}
