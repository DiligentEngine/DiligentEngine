using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Http;
using Diligent.Http.Client;
using Diligent.Json;
using Diligent.Zip;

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

/// One sample's download into `target` (made if need be; a new or empty folder, as New Project's
/// check requires): streamed to `&lt;target's parent&gt;/.&lt;folder&gt;.download`, hashing it as it
/// arrives, checked against the catalog's SHA-256, extracted, the zip deleted. Cancelled or failed,
/// it keeps nothing it wrote. Everything happens inside the HTTP client's Pump, on the caller's
/// thread; its callbacks hold it, so it must outlive its request (cancelling stops one still
/// running).
public sealed class SampleDownload : IDisposable
{
    /// BORROWED: the caller's, outliving the download.
    private readonly IHttpClient m_client;

    private readonly SampleInfo m_sample = new SampleInfo();

    private readonly string m_url;

    private readonly string m_target;

    private readonly string m_partial;

    private readonly Sha256 m_hash = new Sha256();

    private readonly bool m_targetExisted;

    private FileStream? m_file;

    private ulong m_request;

    public SampleDownload(IHttpClient client, SampleInfo sample, string url, string target)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(sample);
        m_client = client;
        m_sample.CopyFrom(sample);
        m_url = url;
        m_target = target;
        m_targetExisted = FileSystem.DirectoryExists(m_target);
        m_partial = CorePath.Join(new string(CorePath.Parent(m_target)),
            string.Create(CultureInfo.InvariantCulture, $".{m_sample.Folder}.download"));
        Total = m_sample.Size;
    }

    public enum DownloadState : byte
    {
        Downloading,

        /// The project is in Target.
        Done,

        /// Error says why; nothing it wrote is left.
        Failed,

        /// Nothing it wrote is left.
        Cancelled,
    }

    public DownloadState State { get; private set; } = DownloadState.Downloading;

    public SampleInfo Sample => m_sample;

    public string Target => m_target;

    public string Error { get; private set; } = string.Empty;

    /// Bytes so far.
    public ulong Received { get; private set; }

    /// Of how many (the catalog's size, or the response's length).
    public ulong Total { get; private set; }

    /// How far along it is, 0 to 1.
    public float Progress =>
        (Total == 0) ? 0.0f : System.Math.Min(1.0f, (float)((double)Received / Total));

    /// Sends the request; what it hears comes inside the client's Pump.
    public void Start()
    {
        string parent = new string(CorePath.Parent(m_partial));
        if (!FileSystem.CreateDirectory(parent))
        {
            Fail(string.Create(CultureInfo.InvariantCulture, $"{parent} could not be made"));
            return;
        }

        HttpClientRequest request = HttpClientRequest.Get(m_url);
        request.TimeoutSeconds = 600.0f;

        // Its size, with room.
        request.MaxResponseBytes =
            (int)((System.Math.Max(m_sample.Size, 1UL) * 2) + (1024 * 1024));
        request.OnHead = (status, headers, length) => OnHead(status, length);
        request.OnBody = OnBody;
        m_request = m_client.Send(request, OnDone);
    }

    /// Stops it and deletes what it wrote; the folder it would have filled is left as it was.
    public void Cancel()
    {
        if (State != DownloadState.Downloading)
        {
            return;
        }

        m_client.Cancel(m_request);
        Discard();
        State = DownloadState.Cancelled;
    }

    private void OnHead(int status, long length)
    {
        if (State != DownloadState.Downloading)
        {
            return;
        }

        if (status != 200)
        {
            m_client.Cancel(m_request);
            Fail((status == 404)
                ? "the release does not have this sample"
                : string.Create(CultureInfo.InvariantCulture,
                    $"the download was refused ({status})"));
            return;
        }

        if (length > 0)
        {
            Total = (ulong)length;
        }

        m_file = new FileStream(m_partial, FileMode.Write);
        if (!m_file.IsValid)
        {
            m_client.Cancel(m_request);
            Fail(string.Create(CultureInfo.InvariantCulture,
                $"{m_partial} could not be written"));
        }
    }

    private void OnBody(ReadOnlySpan<byte> piece)
    {
        if ((State != DownloadState.Downloading) || (m_file == null))
        {
            return;
        }

        if (m_file.Write(piece) != piece.Length)
        {
            m_client.Cancel(m_request);
            Fail("the download could not be written (is the disk full?)");
            return;
        }

        m_hash.Update(piece);
        Received += (ulong)piece.Length;
    }

    private void OnDone(HttpClientResponse response)
    {
        if (State != DownloadState.Downloading)
        {
            return;
        }

        if (!response.Ok)
        {
            Fail(string.Create(CultureInfo.InvariantCulture,
                $"the download failed: {response.Error}"));
            return;
        }

        // Closed, before it is read back.
        m_file?.Dispose();
        m_file = null;
        if (m_hash.Finish().ToString() != m_sample.Sha256)
        {
            Fail("the download does not match its checksum: try again");
            return;
        }

        string error = string.Empty;
        bool unpacked;
        using (FileStream archive = new FileStream(m_partial, FileMode.Read))
        {
            ZipArchive zip = new ZipArchive();
            unpacked = archive.IsValid && zip.Open(archive, out error)
                && zip.ExtractAll(m_target, out error);
        }

        if (!unpacked)
        {
            // A part of a project is no project.
            ClearTarget();
            Fail(string.Create(CultureInfo.InvariantCulture,
                $"the sample could not be unpacked: {error}"));
            return;
        }

        _ = FileSystem.DeleteFile(m_partial);
        State = DownloadState.Done;
    }

    /// Dispose by another name: a download under way is cancelled, which deletes what it wrote,
    /// and the hash goes with it.
    public void Dispose()
    {
        Cancel();
        m_hash.Dispose();
    }

    private void Fail(string why)
    {
        Discard();
        Error = why;
        State = DownloadState.Failed;
    }

    private void Discard()
    {
        m_file?.Dispose();
        m_file = null;
        _ = FileSystem.DeleteFile(m_partial);
    }

    /// Takes back what extracting wrote: a folder it made goes; one that was there (empty, as the
    /// check requires) is emptied and kept.
    private void ClearTarget()
    {
        if (!m_targetExisted)
        {
            _ = FileSystem.RemoveDirectoryRecursive(m_target);
            return;
        }

        List<string> paths = [];
        _ = FileSystem.ListDirectory(m_target,
            (name, isDirectory) => paths.Add(CorePath.Join(m_target, name)));
        foreach (string path in paths)
        {
            if (FileSystem.DirectoryExists(path))
            {
                _ = FileSystem.RemoveDirectoryRecursive(path);
            }
            else
            {
                _ = FileSystem.DeleteFile(path);
            }
        }
    }
}
