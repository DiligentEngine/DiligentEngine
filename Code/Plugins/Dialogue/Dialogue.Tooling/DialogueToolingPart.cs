using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Runtime;

namespace Dialogue;

/// Dialogue.Tooling: the Tooling part of the engine's official dialogue package, which the editor,
/// the exporter and the MCP host load. It adds two MCP tools that every MCP host serves while the
/// plugin is loaded, over the open project:
///   * dialogue_validate: the cook's checks over one dialogue file or every one, each problem with
///     its line, without cooking.
///   * dialogue_read: one dialogue file's conversations as the cook reads them: their lines with
///     ids, choices, commands, jumps and the flags each reads and writes.
/// Writing stays the text's (asset_data_write, or the file itself), then dialogue_validate.
public sealed class DialogueToolingPart : PluginPart
{
    public const string ValidateTool = "dialogue_validate";
    public const string ReadTool = "dialogue_read";

    /// The package's manifest, carried as this part's own resource: see DialoguePipelinePart.
    public const string ManifestResource = "Dialogue.Tooling.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => "dialogue";

    public override PluginPartKind Kind => PluginPartKind.Tooling;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        McpPluginServices? tools = context.Find<McpPluginServices>();
        DialogueSettings? settings = context.Settings<DialogueSettings>();
        if ((tools == null) || (settings == null))
        {
            return;
        }

        _ = tools.AddTools(target =>
        {
            ProjectSession session = target.Session;
            _ = target.RegisterTool(ValidateTool,
                "The cook's checks over a dialogue file (`asset`, its guid) or, with no `asset`, "
                    + "every one in the open project, without cooking: each file's problems with "
                    + "their lines (errors stop its cook; warnings do not). Run it after writing "
                    + "a dialogue file's text.",
                new SchemaBuilder()
                    .Str("asset", "A dialogue file's guid; none checks every one")
                    .Build(),
                ToolAnnotations.ReadOnly,
                (JsonValue arguments, JsonValue outResult, out string outError) =>
                    Validate(session, settings, arguments, outResult, out outError));
            _ = target.RegisterTool(ReadTool,
                "A dialogue file's conversations as the cook reads them (`asset`, its guid): each "
                    + "conversation's lines with their ids, speakers and texts, its choices and "
                    + "their answers, its commands with their arguments, its jumps, and the flags "
                    + "it reads and writes; and the file's problems.",
                new SchemaBuilder().Str("asset", "A dialogue file's guid", true).Build(),
                ToolAnnotations.ReadOnly,
                (JsonValue arguments, JsonValue outResult, out string outError) =>
                    Read(session, settings, arguments, outResult, out outError));
        });
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new DialogueToolingPart());

    private static ToolOutcome Validate(ProjectSession session, DialogueSettings settings,
        JsonValue arguments, JsonValue outResult, out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return ToolOutcome.Failed;
        }

        EditorProject project = session.Project!;
        List<Instance> files = [];
        if (McpTools.ArgString(arguments, "asset").Length != 0)
        {
            Instance? one = FileArgument(project, arguments, out outError);
            if (one == null)
            {
                return ToolOutcome.Failed;
            }

            files.Add(one);
        }
        else
        {
            Group? root = project.SourceDb.RootGroup;
            if (root != null)
            {
                DialogueProject.DialogueAssetsOf(root, files);
            }
        }

        JsonValue results = JsonValue.MakeArray();
        int errors = 0;
        foreach (Instance instance in files)
        {
            JsonValue result = JsonValue.MakeObject();
            result.Set("asset", JsonValue.MakeString(instance.Id.ToString()));
            result.Set("name", JsonValue.MakeString(instance.Name));
            DialogueParse parse = new DialogueParse();
            if (Check(project, settings, instance, parse, out string error))
            {
                int fileErrors = 0;
                result.Set("problems", Problems(parse, ref fileErrors));
                result.Set("ok", JsonValue.MakeBool(fileErrors == 0));
                errors += fileErrors;
            }
            else
            {
                result.Set("ok", JsonValue.MakeBool(false));
                result.Set("error", JsonValue.MakeString(error));
                errors++;
            }

            results.Add(result);
        }

        outResult.Set("files", results);
        outResult.Set("errors", JsonValue.MakeNumber(errors));
        return ToolOutcome.Answered;
    }

    private static ToolOutcome Read(ProjectSession session, DialogueSettings settings,
        JsonValue arguments, JsonValue outResult, out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return ToolOutcome.Failed;
        }

        Instance? instance = FileArgument(session.Project!, arguments, out outError);
        if (instance == null)
        {
            return ToolOutcome.Failed;
        }

        DialogueParse parse = new DialogueParse();
        if (!Check(session.Project!, settings, instance, parse, out outError))
        {
            return ToolOutcome.Failed;
        }

        JsonValue conversations = JsonValue.MakeArray();
        foreach (DialogueConversation conversation in parse.Conversations)
        {
            conversations.Add(Conversation(parse, conversation));
        }

        int errors = 0;
        outResult.Set("asset", JsonValue.MakeString(instance.Id.ToString()));
        outResult.Set("name", JsonValue.MakeString(instance.Name));
        outResult.Set("conversations", conversations);
        outResult.Set("problems", Problems(parse, ref errors));
        return ToolOutcome.Answered;
    }

    /// The dialogue file `instance`'s text, checked as the cook checks it, into `outParse`; false
    /// when its source cannot be read (`outError` says why).
    private static bool Check(EditorProject project, DialogueSettings settings, Instance instance,
        DialogueParse outParse, out string outError)
    {
        outError = string.Empty;
        if (instance.ReadObject() is not DialogueAsset file)
        {
            outError = "not a dialogue file";
            return false;
        }

        Result<string> Read(string fileName)
        {
            List<byte> bytes = [];
            if (FileSystem.ReadFile(project.SourceFile(fileName), bytes).IsError)
            {
                return Result<string>.Fail(ErrorCode.NotFound);
            }

            return Result<string>.Ok(Encoding.UTF8.GetString(bytes.ToArray()));
        }

        Result<string> text = Read(file.FileName.Value);
        if (text.IsError)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"its source {file.FileName.Value} is missing");
            return false;
        }

        DialogueCook.CheckDialogueText(text.Value, settings, instance.Id, project.SourceDb, Read,
            outParse);
        return true;
    }

    /// The file's problems, each with its line and severity; its errors counted into `errors`.
    private static JsonValue Problems(DialogueParse parse, ref int errors)
    {
        JsonValue problems = JsonValue.MakeArray();
        foreach (DialogueProblem problem in parse.Problems)
        {
            JsonValue entry = JsonValue.MakeObject();
            entry.Set("line", JsonValue.MakeNumber(problem.Line));
            entry.Set("severity", JsonValue.MakeString(problem.Warning ? "warning" : "error"));
            entry.Set("message", JsonValue.MakeString(problem.Message));
            problems.Add(entry);
            if (!problem.Warning)
            {
                errors++;
            }
        }

        return problems;
    }

    private static JsonValue Strings(List<string> values)
    {
        JsonValue array = JsonValue.MakeArray();
        foreach (string value in values)
        {
            array.Add(JsonValue.MakeString(value));
        }

        return array;
    }

    private static void AddOnce(List<string> list, string value)
    {
        if (!list.Contains(value))
        {
            list.Add(value);
        }
    }

    private static string TextOf(DialogueParse parse, string id)
    {
        foreach (DialogueLineText line in parse.Lines)
        {
            if (line.Id == id)
            {
                return line.Text;
            }
        }

        return string.Empty;
    }

    /// A conversation as dialogue_read gives it.
    private static JsonValue Conversation(DialogueParse parse, DialogueConversation conversation)
    {
        JsonValue lines = JsonValue.MakeArray();
        JsonValue choices = JsonValue.MakeArray();
        JsonValue commands = JsonValue.MakeArray();
        JsonValue jumps = JsonValue.MakeArray();
        List<string> reads = [];
        List<string> writes = [];
        List<DialogueStep> steps = conversation.Steps;
        for (int i = 0; i < steps.Count; i++)
        {
            DialogueStep step = steps[i];
            switch (step.Kind)
            {
                case DialogueStepKind.Line:
                {
                    JsonValue line = JsonValue.MakeObject();
                    line.Set("id", JsonValue.MakeString(step.LineId));
                    line.Set("line", JsonValue.MakeNumber(step.SourceLine));
                    line.Set("speaker", JsonValue.MakeString(step.Speaker));
                    if (step.Mood.Length != 0)
                    {
                        line.Set("mood", JsonValue.MakeString(step.Mood));
                    }

                    line.Set("text", JsonValue.MakeString(TextOf(parse, step.LineId)));
                    lines.Add(line);
                    break;
                }

                case DialogueStepKind.Choice:
                {
                    JsonValue answers = JsonValue.MakeArray();
                    for (int a = 1; (a <= step.Count) && (i + a < steps.Count); a++)
                    {
                        JsonValue answer = JsonValue.MakeObject();
                        answer.Set("id", JsonValue.MakeString(steps[i + a].LineId));
                        answer.Set("text",
                            JsonValue.MakeString(TextOf(parse, steps[i + a].LineId)));
                        answers.Add(answer);
                    }

                    JsonValue choice = JsonValue.MakeObject();
                    choice.Set("line", JsonValue.MakeNumber(step.SourceLine));
                    choice.Set("answers", answers);
                    choices.Add(choice);
                    break;
                }

                case DialogueStepKind.Command:
                {
                    JsonValue given = JsonValue.MakeObject();
                    foreach (DialogueArgument argument in step.Arguments)
                    {
                        if (argument.Present)
                        {
                            given.Set(argument.Name, JsonValue.MakeString(argument.Text));
                        }
                    }

                    JsonValue command = JsonValue.MakeObject();
                    command.Set("name", JsonValue.MakeString(step.Name));
                    command.Set("line", JsonValue.MakeNumber(step.SourceLine));
                    command.Set("arguments", given);
                    if (step.Waits)
                    {
                        command.Set("waits", JsonValue.MakeBool(true));
                    }

                    if (step.Leaves)
                    {
                        command.Set("leaves", JsonValue.MakeBool(true));
                    }

                    commands.Add(command);
                    break;
                }

                case DialogueStepKind.Jump:
                    jumps.Add(JsonValue.MakeString((step.File.Length == 0)
                        ? step.Name
                        : string.Create(CultureInfo.InvariantCulture,
                            $"{step.Name} in {step.File}")));
                    break;

                case DialogueStepKind.If:
                    AddOnce(reads, step.Flag);
                    break;

                case DialogueStepKind.Set:
                case DialogueStepKind.Clear:
                    AddOnce(writes, step.Flag);
                    break;

                default:
                    break;
            }
        }

        JsonValue result = JsonValue.MakeObject();
        result.Set("id", JsonValue.MakeString(conversation.Id));
        if (conversation.Level.Length != 0)
        {
            result.Set("level", JsonValue.MakeString(conversation.Level));
        }

        result.Set("lines", lines);
        result.Set("choices", choices);
        result.Set("commands", commands);
        result.Set("jumps", jumps);
        result.Set("flagsRead", Strings(reads));
        result.Set("flagsWritten", Strings(writes));
        return result;
    }

    /// The dialogue file the `asset` argument names (its guid), or null with `outError` saying why.
    private static Instance? FileArgument(EditorProject project, JsonValue arguments,
        out string outError)
    {
        outError = string.Empty;
        string text = McpTools.ArgString(arguments, "asset");
        if (!Guid.TryParse(text, out Guid id))
        {
            outError = "`asset` is a dialogue file's guid";
            return null;
        }

        Instance? instance = project.SourceDb.GetInstance(id);
        if ((instance == null) || (instance.TypeName != typeof(DialogueAsset).FullName))
        {
            outError = string.Create(CultureInfo.InvariantCulture, $"no dialogue file {text}");
            return null;
        }

        return instance;
    }

    private static string ReadManifest()
    {
        using Stream? stream = typeof(DialogueToolingPart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
