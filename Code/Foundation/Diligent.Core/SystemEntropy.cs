using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Diligent.Core;

/// The OS entropy source: what a secret or an id nobody may predict is drawn from. A seeded
/// <see cref="Random"/> is for reproducible generation, never for this.
///
/// The Beef called getentropy and BCryptGenRandom itself, because Beef has no crypto library and
/// its own Guid.Create seeds a Mersenne Twister from one 32 bit draw, which a neighbour can
/// enumerate. The framework's RandomNumberGenerator is a wrapper over those same two OS calls, so
/// the platform ifdefs and the 256 byte chunking that getentropy needs are gone rather than
/// translated.
///
/// Android is the exception. A player built for linux-bionic carries Linux's framework, whose
/// RandomNumberGenerator is OpenSSL's and aborts the process where there is no libssl, as on every
/// phone. There the draw is bionic's arc4random_buf, which reads the kernel and cannot fail.
public static partial class SystemEntropy
{
    /// Fills <paramref name="destination"/> from the OS. False when the OS refused; the buffer is
    /// unspecified then.
    public static bool Fill(Span<byte> destination)
    {
        if (RunningSystem.IsAndroid)
        {
            unsafe
            {
                fixed (byte* bytes = destination)
                {
                    BionicRandomFill(bytes, (nuint)destination.Length);
                }
            }

            return true;
        }

        try
        {
            RandomNumberGenerator.Fill(destination);
            return true;
        }
        catch (CryptographicException)
        {
            // The framework throws where the Beef returned false. A caller asking for entropy
            // has a fallback or a failure path either way, so the bool signature its callers
            // were written against is kept.
            return false;
        }
    }

    [LibraryImport("libc", EntryPoint = "arc4random_buf")]
    private static unsafe partial void BionicRandomFill(byte* destination, nuint length);
}
