namespace Diligent.Core.Tests;

using System.Collections.Generic;
using System.Text;
using Diligent.Core.Logging;
using Xunit;
using Path = Diligent.Core.IO.Path;
using static Diligent.Core.IO.FileSystem;

/// The Beef had no test for its file logger, which was fair while it was three lines over
/// corlib's FileStream. This one is on Core's own IO, appends rather than truncating, and encodes
/// each line to UTF-8 on the way out, so those are worth pinning.
public class FileLoggerTests
{
    private const string Scratch = "scratch_filelogger";

    private static string ReadText(string path)
    {
        List<byte> bytes = [];
        Assert.True(ReadFile(path, bytes).IsOk);
        return Encoding.UTF8.GetString([.. bytes]);
    }

    [Fact]
    public void WritesALinePerCallAndAppendsAcrossLoggers()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
        string path = Path.Join(Scratch, "engine.log");

        using (FileLogger logger = new FileLogger(path, LogLevel.Trace, "T"))
        {
            Assert.True(logger.IsOpen);
            logger.Formatter = new DefaultLogFormatter("[message]");
            ILogger log = logger;
            log.LogInformation($"first");
            log.LogWarning($"second");
        }

        Assert.Equal("first\nsecond\n", ReadText(path));

        // A second logger on the same path appends: Append is what the Beef's OpenOrCreate and
        // seek to the end were.
        using (FileLogger again = new FileLogger(path, LogLevel.Trace, "T"))
        {
            again.Formatter = new DefaultLogFormatter("[message]");
            ((ILogger)again).LogError($"third");
        }

        Assert.Equal("first\nsecond\nthird\n", ReadText(path));
        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// A logger that flushes each line has it in the file while it is still open, which is what
    /// a process that is about to die needs of its log.
    [Fact]
    public void AFlushingLoggerHasEachLineInTheFileAsItIsWritten()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
        string path = Path.Join(Scratch, "run.log");

        using (FileLogger logger = new FileLogger(path, LogLevel.Trace, "T", flushEachLine: true))
        {
            logger.Formatter = new DefaultLogFormatter("[message]");
            ((ILogger)logger).LogInformation($"before the crash");
            Assert.Equal("before the crash\n", ReadText(path));
        }

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// A line past the stack buffer goes through a rented one, and text past the ASCII range
    /// comes back as the characters that went in rather than as the bytes they encode to.
    [Fact]
    public void ALongLineAndOneOutsideAsciiRoundTrip()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
        string path = Path.Join(Scratch, "wide.log");

        string wide = new string('x', 2000);
        const string Accented = "café 中";

        using (FileLogger logger = new FileLogger(path, LogLevel.Trace, "T"))
        {
            logger.Formatter = new DefaultLogFormatter("[message]");
            ILogger log = logger;
            log.LogInformation($"{wide}");
            log.LogInformation($"{Accented}");
        }

        Assert.Equal(wide + "\n" + Accented + "\n", ReadText(path));
        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// A log that cannot write discards quietly rather than failing the caller, since a log is
    /// not the caller's error to handle mid-frame.
    [Fact]
    public void APathThatCannotBeOpenedDiscardsQuietly()
    {
        using FileLogger logger =
            new FileLogger("no_such_directory_at_all/engine.log", LogLevel.Trace, "T");
        Assert.False(logger.IsOpen);

        ILogger log = logger;
        log.LogCritical($"nowhere to go");
    }
}
