using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Http;
using Diligent.Json;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App;

/// One sample game a release offers.
public sealed class SampleInfo
{
    /// Its folder in the repository ("SkyHopper"), and the one made for it.
    public string Folder = string.Empty;

    /// Its project's name ("Sky Hopper").
    public string Name = string.Empty;

    /// One line on what it is.
    public string Description = string.Empty;

    /// Its zip in the release ("sample-SkyHopper.zip").
    public string Archive = string.Empty;

    /// Its picture in the release.
    public string Picture = string.Empty;

    /// The zip's digest, 64 lowercase hex digits.
    public string Sha256 = string.Empty;

    /// The zip's bytes.
    public ulong Size;

    /// What it extracts to.
    public ulong UnpackedSize;

    public void CopyFrom(SampleInfo other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Folder = other.Folder;
        Name = other.Name;
        Description = other.Description;
        Archive = other.Archive;
        Picture = other.Picture;
        Sha256 = other.Sha256;
        Size = other.Size;
        UnpackedSize = other.UnpackedSize;
    }
}

/// A release's samples.json: the sample games the project manager's Samples tab offers, as the
/// sample packing script writes them.
public sealed class SampleCatalog
{
    public string Version = string.Empty;

    public List<SampleInfo> Samples { get; } = [];

    /// Reads `json` into `outCatalog`, replacing what it held. False with `outError`, said for a
    /// person, when it is not a catalog: a sample missing its folder, archive or digest, or a folder
    /// or archive that is not a plain name, refuses the whole of it.
    public static bool Parse(string json, SampleCatalog outCatalog, out string outError)
    {
        ArgumentNullException.ThrowIfNull(outCatalog);
        outError = string.Empty;
        outCatalog.Version = string.Empty;
        outCatalog.Samples.Clear();
        JsonParseResult parsed = new JsonParseResult();
        JsonParser.Parse(json, parsed);
        JsonValue? samples = parsed.Ok ? parsed.Value.Get("samples") : null;
        if (!parsed.Value.IsObject || (samples == null) || !samples.IsArray)
        {
            outError = "the samples list could not be read";
            return false;
        }

        JsonValue? version = parsed.Value.Get("version");
        if (version != null)
        {
            outCatalog.Version = version.AsString();
        }

        for (int i = 0; i < samples.Count; i++)
        {
            JsonValue? item = samples.At(i);
            SampleInfo info = new SampleInfo
            {
                Folder = Text(item, "folder"),
                Name = Text(item, "name"),
                Description = Text(item, "description"),
                Archive = Text(item, "archive"),
                Picture = Text(item, "picture"),
                Sha256 = Text(item, "sha256"),
                Size = (ulong)System.Math.Max(0L, Number(item, "size")),
                UnpackedSize = (ulong)System.Math.Max(0L, Number(item, "unpackedSize")),
            };
            outCatalog.Samples.Add(info);
            if (info.Name.Length == 0)
            {
                info.Name = info.Folder;
            }

            if (!PlainName(info.Folder) || !PlainName(info.Archive)
                || (info.Sha256.Length != 64)
                || ((info.Picture.Length > 0) && !PlainName(info.Picture)))
            {
                outError = "the samples list names a sample this editor cannot fetch";
                outCatalog.Version = string.Empty;
                outCatalog.Samples.Clear();
                return false;
            }
        }

        return true;
    }

    private static string Text(JsonValue? item, string key) =>
        item?.Get(key)?.AsString() ?? string.Empty;

    private static long Number(JsonValue? item, string key) =>
        item?.Get(key)?.AsInt() ?? 0;

    /// A file or folder name alone: nothing that walks out of where it is put.
    private static bool PlainName(string name)
    {
        if ((name.Length == 0) || (name == ".") || (name == ".."))
        {
            return false;
        }

        foreach (char c in name)
        {
            if ((c == '/') || (c == '\\') || (c == ':'))
            {
                return false;
            }
        }

        return true;
    }
}

/// A folder of release files served for --release-files &lt;folder&gt; (a copy the sample packing
/// script made, to try the Samples tab before a release has them): the file a GET names, by a plain
/// name in the folder alone, or a 404.
public static class ReleaseFolder
{
    /// The response to `request`.
    public static HttpResponse Serve(string folder, HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        HttpResponse response = new HttpResponse();
        string name = request.Target;
        if (name.StartsWith('/'))
        {
            name = name[1..];
        }

        bool plain = (name.Length > 0) && (name != ".") && (name != "..")
            && (request.Method == "GET");
        foreach (char c in name)
        {
            plain = plain && (c != '/') && (c != '\\') && (c != ':') && (c != '?');
        }

        if (!plain || FileSystem.ReadFile(CorePath.Join(folder, name), response.Body).IsError)
        {
            response.Body.Clear();
            response.Status = 404;
        }

        return response;
    }
}
