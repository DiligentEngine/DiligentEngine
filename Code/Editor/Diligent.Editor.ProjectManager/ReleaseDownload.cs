using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Http.Client;
using Diligent.Zip;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App;

/// One file of a release downloaded into `target`: streamed to `&lt;target's parent&gt;/.&lt;target's
/// name&gt;.download`, hashing it as it arrives, and checked against the SHA-256 the release's index
/// gives. Then, extracting (a sample, an editor), the zip unpacks into `target` (made if need be; a
/// new or empty folder), each file with the mode the zip keeps, and goes; else the file takes
/// `target`'s name. Cancelled or failed, it keeps nothing it wrote. Everything happens inside the
/// HTTP client's Pump, on the caller's thread; its callbacks hold it, so it must outlive its request
/// (cancelling stops one still running).
public sealed class ReleaseDownload : IDisposable
{
    /// BORROWED: the caller's, outliving the download.
    private readonly IHttpClient m_client;

    private readonly string m_url;

    private readonly string m_sha256;

    private readonly ulong m_size;

    private readonly bool m_extract;

    private readonly string m_target;

    private readonly string m_partial;

    private readonly Sha256 m_hash = new Sha256();

    private readonly bool m_targetExisted;

    private FileStream? m_file;

    private ulong m_request;

    /// `sha256` is the file's digest as 64 lowercase hex digits; `size` its bytes as the index
    /// gives them (0: unknown, the response's length then counts).
    public ReleaseDownload(IHttpClient client, string url, string sha256, ulong size,
        string target, bool extract = true)
    {
        ArgumentNullException.ThrowIfNull(client);
        m_client = client;
        m_url = url;
        m_sha256 = sha256;
        m_size = size;
        m_extract = extract;
        m_target = target;
        m_targetExisted = extract
            ? FileSystem.DirectoryExists(m_target)
            : FileSystem.FileExists(m_target);
        m_partial = CorePath.Join(new string(CorePath.Parent(m_target)),
            string.Create(CultureInfo.InvariantCulture,
                $".{new string(CorePath.Filename(m_target))}.download"));
        Total = m_size;
    }

    public enum DownloadState : byte
    {
        Downloading,

        /// What it fetched is at Target.
        Done,

        /// Error says why; nothing it wrote is left.
        Failed,

        /// Nothing it wrote is left.
        Cancelled,
    }

    public DownloadState State { get; private set; } = DownloadState.Downloading;

    public string Url => m_url;

    public string Target => m_target;

    public string Error { get; private set; } = string.Empty;

    /// Bytes so far.
    public ulong Received { get; private set; }

    /// Of how many (the index's size, or the response's length).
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
            (int)((System.Math.Max(m_size, 1UL) * 2) + (1024 * 1024));
        request.OnHead = (status, headers, length) => OnHead(status, length);
        request.OnBody = OnBody;
        m_request = m_client.Send(request, OnDone);
    }

    /// Stops it and deletes what it wrote; the target is left as it was.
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
                ? "the release does not have this file"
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
        if (m_hash.Finish().ToString() != m_sha256)
        {
            Fail("the download does not match its checksum: try again");
            return;
        }

        if (!m_extract)
        {
            if (m_targetExisted)
            {
                _ = FileSystem.DeleteFile(m_target);
            }

            if (!FileSystem.MoveFile(m_partial, m_target))
            {
                Fail(string.Create(CultureInfo.InvariantCulture,
                    $"{m_target} could not be written"));
                return;
            }

            State = DownloadState.Done;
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
            // A part of what it held is nothing usable.
            ClearTarget();
            Fail(string.Create(CultureInfo.InvariantCulture,
                $"it could not be unpacked: {error}"));
            return;
        }

        _ = FileSystem.DeleteFile(m_partial);
        State = DownloadState.Done;
    }

    /// Dispose by another name: a download under way is cancelled, which deletes what it wrote.
    public void Dispose()
    {
        Cancel();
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
    /// caller's check requires) is emptied and kept.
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
