using System;
using System.Collections.Generic;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Diligent.Core.IO;
using Diligent.Core;

namespace Diligent.Net.Tls;

/// The system's trusted roots: the distribution's bundle on Linux and SteamOS (the first of the
/// usual paths that exists), the ROOT store on Windows, the system's certificate folder on
/// Android; none where none is found (a web build, a box without a bundle).
///
/// The platform is asked at RUN TIME, as the host platform tag row sets out, and Android is
/// tested before Linux because a .NET Android build is also a Linux one.
///
/// The Windows store is read through X509Store rather than the Beef's three crypt32 imports and
/// its CertContext struct, the same trade the QueryPerformanceFrequency row records: .NET has
/// the facility, so the import and the conditional compilation both go.
public static class TlsSystemRoots
{
    /// The bundle a distribution keeps (Debian/Ubuntu/SteamOS/Arch, Fedora/RHEL, openSUSE,
    /// Alpine), the first that exists.
    private static readonly string[] Bundles =
    [
        "/etc/ssl/certs/ca-certificates.crt",
        "/etc/pki/tls/certs/ca-bundle.crt",
        "/etc/ssl/ca-bundle.pem",
        "/etc/pki/ca-trust/extracted/pem/tls-ca-bundle.pem",
        "/etc/ssl/cert.pem",
    ];

    /// Android keeps its roots as a folder of certificates: since Android 14 in the module the
    /// system updates for security, before that in the system image. Certificates a user added
    /// are left out, as Android leaves them out for an app unless it asks for them.
    private static readonly string[] AndroidFolders =
    [
        "/apex/com.android.conscrypt/cacerts",
        "/system/etc/security/cacerts",
    ];

    /// Fills <paramref name="outRoots"/> and answers what was read, or where it looked.
    ///
    /// The Beef filled an optional `outWhere` string the caller owned; the answer IS that string,
    /// and a caller with no use for it ignores it.
    public static string Load(TlsRoots outRoots)
    {
        ArgumentNullException.ThrowIfNull(outRoots);

        if (OperatingSystem.IsWindows())
        {
            return LoadWindowsStore(outRoots);
        }

        if (OperatingSystem.IsBrowser())
        {
            // A browser checks certificates itself; a web build has no TLS backend.
            return "none: the browser does TLS";
        }

        if (RunningSystem.IsAndroid)
        {
            foreach (string folder in AndroidFolders)
            {
                StringBuilder bundle = new StringBuilder();
                int count = ReadCertificateFolder(folder, bundle);
                if (bundle.Length == 0)
                {
                    continue;
                }

                outRoots.Pem = bundle.ToString();
                return $"{folder} ({count} certificates)";
            }

            return "no certificates in /apex/com.android.conscrypt/cacerts or "
                + "/system/etc/security/cacerts";
        }

        List<byte> bytes = [];
        foreach (string path in Bundles)
        {
            bytes.Clear();
            if (FileSystem.ReadFile(path, bytes).IsError || (bytes.Count == 0))
            {
                continue;
            }

            outRoots.Pem = Encoding.UTF8.GetString(bytes.ToArray());
            return path;
        }

        return "no bundle at /etc/ssl/certs/ca-certificates.crt or the other usual paths";
    }

    /// Appends the certificates in <paramref name="folder"/>, a PEM file each (Android keeps its
    /// roots so), to <paramref name="outBundle"/> as one bundle; text around a certificate is
    /// kept, as a PEM reader skips it. Nothing when the folder is missing or holds none. Returns
    /// the number of files read.
    public static int ReadCertificateFolder(string folder, StringBuilder outBundle)
    {
        ArgumentNullException.ThrowIfNull(outBundle);

        List<string> names = [];
        _ = FileSystem.ListDirectory(folder, (name, isDirectory) =>
        {
            if (!isDirectory)
            {
                names.Add(name.ToString());
            }
        });

        int read = 0;
        List<byte> bytes = [];
        foreach (string name in names)
        {
            bytes.Clear();
            if (FileSystem.ReadFile(Path.Join(folder, name), bytes).IsError
                || (bytes.Count == 0))
            {
                continue;
            }

            _ = outBundle.Append(Encoding.UTF8.GetString(bytes.ToArray()));
            _ = outBundle.Append('\n');
            read++;
        }

        return read;
    }

    /// The machine's trusted roots, as Windows' own TLS checks them. Every certificate the store
    /// hands is taken: one that is not X.509 DER fails its parse further down and does not count.
    private static string LoadWindowsStore(TlsRoots outRoots)
    {
        try
        {
            using X509Store store = new X509Store(StoreName.Root, StoreLocation.LocalMachine);
            store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);

            foreach (X509Certificate2 certificate in store.Certificates)
            {
                outRoots.Der.Add(certificate.RawData);
            }

            return $"the Windows ROOT store ({outRoots.Der.Count} certificates)";
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return "the Windows ROOT store did not open";
        }
    }
}
