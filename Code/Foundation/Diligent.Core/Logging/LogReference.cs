using System;
using System.Collections.Generic;
using System.Globalization;

namespace Diligent.Core.Logging;

/// A place a log line points at, which a tool can follow (open the file at the line, select the
/// asset): its kind and its fields, in the order the kind gives them. Start and Length are the
/// part of the message that stands for it, in characters; a reference a log call attached has no
/// part (Length 0) and stands for the whole line.
public sealed class LogReference
{
    /// The kinds the engine makes; a plugin or a language may add its own.
    ///
    /// Fields: file (on disk, or a project's source path), line, column.
    public const string Source = "source";

    /// Fields: guid.
    public const string Asset = "asset";

    /// Fields: scene, path.
    public const string Entity = "entity";

    /// Fields: document, id.
    public const string Node = "node";

    public LogReference(string kind)
    {
        Kind = kind;
    }

    public string Kind { get; }

    public List<string> Fields { get; } = [];

    public int Start { get; set; }

    public int Length { get; set; }

    /// Field <paramref name="index"/>, empty when it has fewer.
    public string Field(int index) => index < Fields.Count ? Fields[index] : string.Empty;

    public LogReference AddField(string value)
    {
        Fields.Add(value);
        return this;
    }

    /// A copy, the caller's.
    public LogReference Clone()
    {
        LogReference copy = new LogReference(Kind);
        copy.Fields.AddRange(Fields);
        copy.Start = Start;
        copy.Length = Length;
        return copy;
    }

    /// A file on disk, at a 1-based line and column (0: not given). The caller's.
    public static LogReference ForSource(string file, uint line = 0, uint column = 0)
    {
        LogReference reference = new LogReference(Source);
        _ = reference.AddField(file);
        _ = reference.AddField(line > 0 ? line.ToString(CultureInfo.InvariantCulture) : string.Empty);
        _ = reference.AddField(
            column > 0 ? column.ToString(CultureInfo.InvariantCulture) : string.Empty);
        return reference;
    }

    /// An asset, by its id. The caller's.
    public static LogReference ForAsset(Guid id) =>
        new LogReference(Asset).AddField(id.ToString("D", CultureInfo.InvariantCulture));
}
