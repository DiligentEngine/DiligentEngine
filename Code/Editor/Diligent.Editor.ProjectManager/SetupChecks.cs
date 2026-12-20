using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Diligent.Engine.Project;

using CorePath = Diligent.Core.IO.Path;
using Process = Diligent.Core.Process;

namespace Diligent.Editor.ProjectManager;

/// What Setup shows a line for.
public enum SetupItem
{
    /// The .NET SDK a game's build needs.
    Dotnet,

    /// The workload a web export needs.
    Web,

    /// The Android SDK and NDK an Android export needs.
    Android,

    /// Where the engine's packages are restored from.
    Packages,
}

public enum SetupState
{
    Checking,
    Ready,
    Missing,
}

/// One line of Setup: what it is, its state, what was found, and what to do about it.
public sealed class SetupLine
{
    public SetupItem Item;

    public SetupState State = SetupState.Checking;

    public string Title = string.Empty;

    /// What was found.
    public string Detail = string.Empty;

    /// What to do; empty when nothing is to be done.
    public string Advice = string.Empty;

    /// A command that does it, to copy; empty when there is none.
    public string Command = string.Empty;
}

/// Runs a tool with its arguments, each whole, into the result: Process.Run with a timeout, or a
/// test's answers.
public delegate void ToolRunner(string executable, IReadOnlyList<string> arguments,
    ProcessResult outResult);

public sealed class SetupChecksConfig
{
    /// Null: the tool itself, given 60 seconds.
    public ToolRunner? Run;

    /// The editors' registry, whose editors say which .NET their games build for.
    public EditorRegistry? Registry;

    /// The editor's store, whose export preferences name the Android SDK. Empty: the user's.
    public string EditorSettingsPath = string.Empty;

    /// The user's NuGet configuration, where a feed's credentials are kept. Empty: the user's.
    public string NugetConfigPath = string.Empty;

    /// The organisation whose GitHub Packages feed holds the engine's packages.
    public string FeedOwner = string.Empty;

    /// True on Windows, where NuGet encrypts a stored password; elsewhere it keeps it in clear text
    /// and has to be told so.
    public bool PasswordsEncrypted = OperatingSystem.IsWindows();

    public void ResolveUserPaths()
    {
        if (EditorSettingsPath.Length == 0)
        {
            EditorSettingsPath = ProjectsStore.DefaultEditorSettingsPath();
        }

        if (NugetConfigPath.Length == 0)
        {
            NugetConfigPath = DefaultNugetConfigPath();
        }

        if (FeedOwner.Length == 0)
        {
            string repository = EngineVersion.ReleaseRepository;
            int slash = repository.IndexOf('/', StringComparison.Ordinal);
            FeedOwner = (slash > 0) ? repository[..slash] : repository;
        }
    }

    /// NuGet's own user configuration: %APPDATA%\NuGet\NuGet.Config on Windows,
    /// ~/.nuget/NuGet/NuGet.Config elsewhere.
    public static string DefaultNugetConfigPath() =>
        OperatingSystem.IsWindows()
            ? CorePath.Join(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "NuGet/NuGet.Config")
            : CorePath.Join(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".nuget/NuGet/NuGet.Config");
}

/// What a project's build and exports need besides an editor, a line each: the .NET SDK of the
/// version the editors build games for, the web's workload, the Android SDK and NDK, and the
/// package feed. The dotnet tool is asked off the frame, and a check's lines are replaced together
/// when it ends (Tick). The launcher says what to install; it installs nothing but a feed, which
/// is NuGet's configuration and not a download.
public sealed class SetupChecks : IDisposable
{
    /// The name the GitHub Packages feed is added under.
    public const string GitHubFeedName = "DiligentEngine";

    /// The name a local folder feed is added under.
    public const string LocalFeedName = "DiligentLocal";

    private readonly SetupChecksConfig m_config;
    private readonly List<SetupLine> m_lines = [];
    private Task<List<SetupLine>>? m_check;
    private Task<string>? m_action;

    /// What the running action says when it goes through.
    private string m_pendingSuccess = string.Empty;

    public SetupChecks(SetupChecksConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        m_config = config;
        m_config.ResolveUserPaths();
        m_config.Run ??= (executable, arguments, result) =>
            Process.Run(executable, arguments, result, 60000);
        foreach (SetupItem item in Enum.GetValues<SetupItem>())
        {
            m_lines.Add(new SetupLine { Item = item, Title = TitleOf(item) });
        }
    }

    public IReadOnlyList<SetupLine> Lines => m_lines;

    /// A check or an action is running.
    public bool Busy => (m_check != null) || (m_action != null);

    /// A check has ended at least once.
    public bool Checked { get; private set; }

    /// What an action came to; empty when it went through.
    public string Message { get; private set; } = string.Empty;

    public bool MessageIsProblem { get; private set; }

    public int MessageSerial { get; private set; }

    /// Bumped whenever the lines change.
    public int ChangeSerial { get; private set; }

    public SetupLine Line(SetupItem item) => m_lines[(int)item];

    /// Checks every line again, off the frame; false while one is running.
    public bool Check()
    {
        if (Busy)
        {
            return false;
        }

        foreach (SetupLine line in m_lines)
        {
            line.State = SetupState.Checking;
        }

        ChangeSerial++;
        SetupChecksConfig config = m_config;
        m_check = Task.Run(() => Probe(config));
        return true;
    }

    /// Adds the folder as a package feed, then checks again.
    public bool AddLocalFeed(string folder, out string why)
    {
        ArgumentNullException.ThrowIfNull(folder);
        if (Busy)
        {
            why = "Setup is checking; try again when it is done";
            return false;
        }

        if (!FileSystem.DirectoryExists(folder))
        {
            why = "that folder is not there";
            return false;
        }

        List<string> arguments = ["nuget", "add", "source", folder, "--name", LocalFeedName];
        Start(arguments, "The folder is a package feed now.");
        why = string.Empty;
        return true;
    }

    /// Stores the user's GitHub token for the organisation's feed (adding the feed when it is not
    /// listed), then checks again. The token goes into NuGet's own configuration, where every
    /// restore reads it; it is never logged or shown.
    public bool SaveGitHubToken(string user, string token, out string why)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(token);
        if (Busy)
        {
            why = "Setup is checking; try again when it is done";
            return false;
        }

        if ((user.Trim().Length == 0) || (token.Trim().Length == 0))
        {
            why = "it needs your GitHub user name and a token that can read packages";
            return false;
        }

        ToolRunner run = m_config.Run!;
        string url = DotnetTool.GitHubFeed(m_config.FeedOwner);
        bool encrypted = m_config.PasswordsEncrypted;
        m_action = Task.Run(() =>
        {
            ProcessResult listed = new ProcessResult();
            run(DotnetTool.Executable, ["nuget", "list", "source"], listed);
            List<NugetSource> sources = [];
            DotnetTool.ParseSources(listed.Output, sources);
            bool present = sources.Exists(s =>
                string.Equals(s.Name, GitHubFeedName, StringComparison.Ordinal));
            List<string> arguments = present
                ? ["nuget", "update", "source", GitHubFeedName, "--source", url]
                : ["nuget", "add", "source", url, "--name", GitHubFeedName];
            arguments.AddRange(["--username", user.Trim(), "--password", token.Trim()]);
            if (!encrypted)
            {
                arguments.Add("--store-password-in-clear-text");
            }

            ProcessResult stored = new ProcessResult();
            run(DotnetTool.Executable, arguments, stored);
            return stored.Ok ? string.Empty : Failure(stored);
        });
        m_pendingSuccess = "The token is stored for the GitHub Packages feed.";
        why = string.Empty;
        return true;
    }

    /// Once a frame: a check that ended replaces the lines; an action that ended says how it went
    /// and checks again.
    public void Tick()
    {
        if ((m_action != null) && m_action.IsCompleted)
        {
            string failure = m_action.IsCompletedSuccessfully
                ? m_action.Result
                : "it could not be run";
            m_action = null;
            Say((failure.Length == 0) ? m_pendingSuccess : "That did not work: " + failure,
                failure.Length != 0);
            _ = Check();
        }

        if ((m_check != null) && m_check.IsCompleted)
        {
            List<SetupLine>? lines = m_check.IsCompletedSuccessfully ? m_check.Result : null;
            m_check = null;
            Checked = true;
            for (int i = 0; i < m_lines.Count; i++)
            {
                if (lines != null)
                {
                    m_lines[i] = lines[i];
                }
                else
                {
                    m_lines[i].State = SetupState.Missing;
                    m_lines[i].Detail = "The check did not finish.";
                }
            }

            ChangeSerial++;
        }
    }

    /// Waits for what is running (a check's tools have a timeout); nothing is applied after.
    public void Dispose()
    {
        try
        {
            m_action?.Wait();
            m_check?.Wait();
        }
        catch (AggregateException)
        {
            // Its failure has nothing left to tell.
        }

        m_action = null;
        m_check = null;
    }

    /// Every line, from what the tool and this machine say now.
    internal static List<SetupLine> Probe(SetupChecksConfig config)
    {
        ToolRunner run = config.Run!;
        List<SetupLine> lines = [];
        foreach (SetupItem item in Enum.GetValues<SetupItem>())
        {
            lines.Add(new SetupLine { Item = item, Title = TitleOf(item) });
        }

        string dotnet = DotnetWanted(config.Registry);
        ProcessResult sdkList = new ProcessResult();
        run(DotnetTool.Executable, ["--list-sdks"], sdkList);
        List<Version> sdks = [];
        DotnetTool.ParseSdks(sdkList.Output, sdks);
        bool hasDotnet = sdkList.Ran;
        bool hasSdk = DotnetTool.HasSdkFor(sdks, dotnet);
        DotnetLine(lines[(int)SetupItem.Dotnet], dotnet, hasDotnet, sdks, hasSdk);

        if (hasSdk)
        {
            ProcessResult workloadList = new ProcessResult();
            run(DotnetTool.Executable, ["workload", "list"], workloadList);
            List<string> workloads = [];
            DotnetTool.ParseWorkloads(workloadList.Output, workloads);
            WebLine(lines[(int)SetupItem.Web], workloads.Contains("wasm-tools"));

            ProcessResult sourceList = new ProcessResult();
            run(DotnetTool.Executable, ["nuget", "list", "source"], sourceList);
            List<NugetSource> sources = [];
            DotnetTool.ParseSources(sourceList.Output, sources);
            PackagesLine(lines[(int)SetupItem.Packages], config, sources);
        }
        else
        {
            foreach (SetupItem item in (ReadOnlySpan<SetupItem>)[SetupItem.Web, SetupItem.Packages])
            {
                SetupLine line = lines[(int)item];
                line.State = SetupState.Missing;
                line.Detail = "Not checked: it needs the .NET SDK first.";
            }
        }

        AndroidLine(lines[(int)SetupItem.Android],
            ProjectsStore.EditorSection<EditorExportSettings>(config.EditorSettingsPath));
        return lines;
    }

    /// The newest .NET the listed editors build games for; with none that says, this launcher's
    /// own, which the editor of its version shares.
    internal static string DotnetWanted(EditorRegistry? registry)
    {
        Version? newest = null;
        List<ListedEditor> listed = [];
        if ((registry != null) && registry.ReadListed(listed))
        {
            foreach (ListedEditor editor in listed)
            {
                if ((editor.Info != null) && Version.TryParse(editor.Info.Dotnet, out Version? v)
                    && ((newest == null) || (v > newest)))
                {
                    newest = v;
                }
            }
        }

        newest ??= new Version(Environment.Version.Major, Environment.Version.Minor);
        return string.Create(CultureInfo.InvariantCulture, $"{newest.Major}.{newest.Minor}");
    }

    private static void DotnetLine(SetupLine line, string dotnet, bool hasDotnet,
        List<Version> sdks, bool hasSdk)
    {
        string install = string.Create(CultureInfo.InvariantCulture,
            $"Install the .NET {dotnet} SDK from https://dotnet.microsoft.com/download/dotnet/{dotnet}, and make it the dotnet on your PATH.");
        if (!hasDotnet)
        {
            line.State = SetupState.Missing;
            line.Detail = "There is no dotnet on the PATH.";
            line.Advice = install;
            return;
        }

        StringBuilder found = new StringBuilder();
        foreach (Version sdk in sdks)
        {
            _ = found.Append((found.Length == 0) ? string.Empty : ", ");
            _ = found.Append(sdk.ToString());
        }

        if (!hasSdk)
        {
            line.State = SetupState.Missing;
            line.Detail = string.Create(CultureInfo.InvariantCulture,
                $"The editors build games for .NET {dotnet}; the dotnet on the PATH has {((found.Length == 0) ? "no SDK" : "SDK " + found)}.");
            line.Advice = install;
            return;
        }

        line.State = SetupState.Ready;
        line.Detail = string.Create(CultureInfo.InvariantCulture,
            $"Games build for .NET {dotnet}. Installed: {found}.");
    }

    private static void WebLine(SetupLine line, bool installed)
    {
        if (installed)
        {
            line.State = SetupState.Ready;
            line.Detail = "The wasm-tools workload is installed.";
            return;
        }

        line.State = SetupState.Missing;
        line.Detail = "A web export needs the wasm-tools workload.";
        line.Advice = "Install it:";
        line.Command = "dotnet workload install wasm-tools";
    }

    private static void AndroidLine(SetupLine line, EditorExportSettings? settings)
    {
        string sdk = AndroidTools.SdkFolder(settings);
        if ((sdk.Length == 0) || !FileSystem.DirectoryExists(sdk))
        {
            line.State = SetupState.Missing;
            line.Detail = (sdk.Length == 0)
                ? "No Android SDK is named."
                : "The Android SDK named is not there: " + sdk;
            line.Advice = "Install the Android SDK (Android Studio installs one), then set ANDROID_HOME to it or name it in the editor's Preferences > Export.";
            return;
        }

        if (!AndroidTools.FindNdk(sdk, out string ndk))
        {
            line.State = SetupState.Missing;
            line.Detail = "The Android SDK is at " + sdk + ", with no NDK.";
            line.Advice = "Install an NDK with the SDK's manager (Android Studio's SDK Manager, SDK Tools, NDK), or set ANDROID_NDK_HOME to one.";
            return;
        }

        line.State = SetupState.Ready;
        line.Detail = "SDK " + sdk + ", NDK " + ndk + ".";
    }

    private static void PackagesLine(SetupLine line, SetupChecksConfig config,
        List<NugetSource> sources)
    {
        string url = DotnetTool.GitHubFeed(config.FeedOwner);
        NugetSource? github = sources.Find(s => s.Enabled
            && string.Equals(s.Url, url, StringComparison.OrdinalIgnoreCase));
        NugetSource? local = sources.Find(s => s.Enabled && FileSystem.DirectoryExists(s.Url));
        bool token = (github != null) && HasCredentials(config.NugetConfigPath, github.Name);

        List<string> found = [];
        if (github != null)
        {
            found.Add(token ? "GitHub Packages, with a token" : "GitHub Packages, with no token");
        }

        if (local != null)
        {
            found.Add("the folder " + local.Url);
        }

        if (((github != null) && token) || (local != null))
        {
            line.State = SetupState.Ready;
            line.Detail = "The engine's packages restore from " + string.Join(" and ", found) + ".";
            return;
        }

        line.State = SetupState.Missing;
        line.Detail = (github != null)
            ? "GitHub Packages is listed, with no token: it asks for one even to read."
            : "No feed of the engine's packages is listed.";
        line.Advice = "Store a GitHub token that can read packages (read:packages), or add a folder of the engine's packages.";
    }

    /// Whether the NuGet configuration at `path` keeps credentials for the source `name`.
    internal static bool HasCredentials(string path, string name)
    {
        List<byte> bytes = [];
        if (!FileSystem.FileExists(path) || FileSystem.ReadFile(path, bytes).IsError)
        {
            return false;
        }

        string text = Encoding.UTF8.GetString(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(bytes));
        int section = text.IndexOf("<packageSourceCredentials>", StringComparison.Ordinal);
        if (section < 0)
        {
            return false;
        }

        int end = text.IndexOf("</packageSourceCredentials>", section, StringComparison.Ordinal);
        string inside = (end < 0) ? text[section..] : text[section..end];
        string element = "<" + name.Replace(" ", "_x0020_", StringComparison.Ordinal) + ">";
        return inside.Contains(element, StringComparison.Ordinal);
    }

    private static string TitleOf(SetupItem item) => item switch
    {
        SetupItem.Dotnet => ".NET SDK",
        SetupItem.Web => "Web export",
        SetupItem.Android => "Android export",
        _ => "Engine packages",
    };

    private static string Failure(ProcessResult result)
    {
        if (!result.Ran)
        {
            return "dotnet could not be run";
        }

        string output = result.Output.Trim();
        int newline = output.LastIndexOf('\n');
        return (newline < 0) ? output : output[(newline + 1)..].Trim();
    }

    private void Start(List<string> arguments, string success)
    {
        ToolRunner run = m_config.Run!;
        m_pendingSuccess = success;
        m_action = Task.Run(() =>
        {
            ProcessResult result = new ProcessResult();
            run(DotnetTool.Executable, arguments, result);
            return result.Ok ? string.Empty : Failure(result);
        });
    }

    private void Say(string message, bool problem)
    {
        Message = message;
        MessageIsProblem = problem;
        MessageSerial++;
    }
}
