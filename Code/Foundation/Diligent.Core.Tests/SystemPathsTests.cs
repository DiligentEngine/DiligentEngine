using System;
using Xunit;
using Path = Diligent.Core.IO.Path;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.SystemPaths;

namespace Diligent.Core.Tests;

/// Get and SetEnvironmentVariable, the home folder and the user data directory.
public class SystemPathsTests
{
    [Fact]
    public void AnEnvironmentVariableIsFoundOrReportedAbsent()
    {
        Assert.True(GetEnvironmentVariable("PATH").TryGetValue(out string? value));
        Assert.False(
            string.IsNullOrEmpty(value), "PATH is set on every platform we target");

        Assert.True(GetEnvironmentVariable("ENV_DEFINITELY_NOT_SET_XYZ_123").IsError);
    }

    /// A variable set here reads back, and a value set again replaces it.
    [Fact]
    public void AnEnvironmentVariableSetHereReadsBack()
    {
        if (OperatingSystem.IsBrowser())
        {
            Assert.Skip("a browser has no environment");
        }

        const string Name = "DILIGENT_SET_ENVIRONMENT_TEST";
        try
        {
            Assert.True(SetEnvironmentVariable(Name, "first"));
            Assert.True(GetEnvironmentVariable(Name).TryGetValue(out string? first));
            Assert.Equal("first", first);

            Assert.True(SetEnvironmentVariable(Name, "second"));
            Assert.True(GetEnvironmentVariable(Name).TryGetValue(out string? second));
            Assert.Equal("second", second);
        }
        finally
        {
            // The Beef left it set, since its test process ended with it. This one runs beside
            // others in the same process.
            _ = SetEnvironmentVariable(Name, string.Empty);
        }
    }

    [Fact]
    public void TheHomeFolderNamesTheUsersHomeWhichExists()
    {
        string home = HomeDirectory;
        if (OperatingSystem.IsBrowser())
        {
            Assert.Skip("a browser has no home folder");
        }

        Assert.NotEmpty(home);
        Assert.True(Path.IsAbsolute(home), home);
        Assert.True(DirectoryExists(home), home);
    }

    [Fact]
    public void TheUserDataDirectoryResolves()
    {
        string path = GetUserDataDirectory();
        Assert.NotEmpty(path);
        Assert.EndsWith(
            UserDataDirectoryName,
            path,
            StringComparison.Ordinal);
    }

    /// A caller can ask for another name, which is what a tool shipping beside the engine does so
    /// it does not share the engine's folder.
    [Fact]
    public void ADifferentApplicationNameGetsADifferentFolder()
    {
        string mine = GetUserDataDirectory("SomeTool");
        string theirs = GetUserDataDirectory("OtherTool");
        Assert.NotEqual(mine, theirs);
        Assert.EndsWith("SomeTool", mine, StringComparison.Ordinal);
    }

    private static int s_persisted;

    /// The user data persister is the web player's to set: with none, persisting does nothing;
    /// with one, each call reaches it.
    [Fact]
    public void PersistingUserDataReachesThePersisterWhenThereIsOne()
    {
        Assert.Null(UserDataPersister);
        PersistUserData(); // nothing to reach, and no fault

        s_persisted = 0;
        UserDataPersister = Persisted;
        try
        {
            PersistUserData();
            PersistUserData();
        }
        finally
        {
            UserDataPersister = null;
        }

        Assert.Equal(2, s_persisted);
    }

    private static void Persisted() => s_persisted++;
}
