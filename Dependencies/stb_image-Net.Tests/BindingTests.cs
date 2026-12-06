using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;
using static StbImage.Stbi;

namespace StbImage.Tests;

/// The binding against the real stb_image, before anything is built on it.
///
/// A round trip is the strongest check available without shipping fixture files: four texels
/// written to a PNG by stb's own writer, loaded back by stb's own loader, and compared byte for
/// byte. That exercises the pointer shapes of both halves at once, and a wrong signature shows as
/// a crash or a mismatch rather than as nothing.
///
/// The suite is serialized: stb's flip and knob state is process-wide.
[Collection("Stbi")]
public unsafe class BindingTests
{
    /// Two by two, RGBA, written row 0 first, which is the TOP row for stb.
    private static readonly byte[] Texels =
    [
        255, 0, 0, 255,      10, 200, 30, 128,
        0, 0, 255, 255,      90, 90, 90, 255,
    ];

    /// What a write callback collected, which the callback cannot hold itself: an
    /// UnmanagedCallersOnly method reaches no instance state.
    private static readonly List<byte> s_written = [];

    [UnmanagedCallersOnly]
    private static void Collect(void* context, void* data, int size)
    {
        byte* at = (byte*)data;
        for (int i = 0; i < size; i++)
        {
            s_written.Add(at[i]);
        }
    }

    /// The four texels as a PNG, through stb's writer, in memory.
    private static byte[] WritePng()
    {
        s_written.Clear();
        fixed (byte* texels = Texels)
        {
            int ok = stbi_write_png_to_func(&Collect, null, 2, 2, 4, texels, 2 * 4);
            Assert.NotEqual(0, ok);
        }

        Assert.True(s_written.Count > 8);
        return [.. s_written];
    }

    private static string FailureReason()
    {
        byte* reason = stbi_failure_reason();
        return (reason == null) ? string.Empty : Marshal.PtrToStringUTF8((nint)reason) ?? string.Empty;
    }

    [Fact]
    public void WhatStbWritesStbReadsBackTexelForTexel()
    {
        byte[] png = WritePng();

        // A PNG, by its own magic, so the writer wrote the format it was asked for.
        Assert.Equal(0x89, png[0]);
        Assert.Equal((byte)'P', png[1]);
        Assert.Equal((byte)'N', png[2]);
        Assert.Equal((byte)'G', png[3]);

        fixed (byte* buffer = png)
        {
            int x;
            int y;
            int channels;
            byte* pixels = stbi_load_from_memory(buffer, png.Length, &x, &y, &channels, 4);
            Assert.True(pixels != null, FailureReason());
            try
            {
                Assert.Equal(2, x);
                Assert.Equal(2, y);
                Assert.Equal(4, channels);
                for (int i = 0; i < Texels.Length; i++)
                {
                    Assert.Equal(Texels[i], pixels[i]);
                }
            }
            finally
            {
                stbi_image_free(pixels);
            }
        }
    }

    /// stbi_info reports the size and channel count without decoding, which is what an importer
    /// reads before it decides anything.
    [Fact]
    public void InfoReportsTheSizeWithoutADecode()
    {
        byte[] png = WritePng();
        fixed (byte* buffer = png)
        {
            int x;
            int y;
            int comp;
            Assert.NotEqual(0, stbi_info_from_memory(buffer, png.Length, &x, &y, &comp));
            Assert.Equal(2, x);
            Assert.Equal(2, y);
            Assert.Equal(4, comp);

            // Eight bits a channel, and not HDR.
            Assert.Equal(0, stbi_is_16_bit_from_memory(buffer, png.Length));
            Assert.Equal(0, stbi_is_hdr_from_memory(buffer, png.Length));
        }
    }

    /// desired_channels is honoured, and channels_in_file still reports what the file held, which
    /// is the one part of the contract easiest to get backwards.
    [Fact]
    public void DesiredChannelsConvertsWhileChannelsInFileStaysTheFilesOwn()
    {
        byte[] png = WritePng();
        fixed (byte* buffer = png)
        {
            int x;
            int y;
            int channels;
            byte* grey = stbi_load_from_memory(buffer, png.Length, &x, &y, &channels, 1);
            Assert.True(grey != null, FailureReason());
            try
            {
                // One channel out, four in the file.
                Assert.Equal(4, channels);
                Assert.Equal(2, x);
                Assert.Equal(2, y);

                // The third texel was pure blue, whose grey is dark but not nought.
                Assert.True(grey[2] > 0);
                Assert.True(grey[2] < 128);
            }
            finally
            {
                stbi_image_free(grey);
            }
        }
    }

    /// A failed load returns null and leaves the out parameters alone, and the reason is readable.
    [Fact]
    public void AFailedLoadIsNullWithAReadableReason()
    {
        byte[] junk = Encoding.ASCII.GetBytes("this is not an image at all, not even nearly");
        fixed (byte* buffer = junk)
        {
            int x = -7;
            int y = -7;
            int channels = -7;
            byte* pixels = stbi_load_from_memory(buffer, junk.Length, &x, &y, &channels, 4);
            Assert.True(pixels == null);

            // Unchanged, as stb documents.
            Assert.Equal(-7, x);
            Assert.Equal(-7, y);
            Assert.Equal(-7, channels);

            Assert.NotEqual(string.Empty, FailureReason());
            Assert.Equal(0, stbi_info_from_memory(buffer, junk.Length, &x, &y, &channels));
        }
    }

    /// The float loader reads an 8 bit image through stb's LDR to HDR conversion, which is the
    /// path an HDR consumer takes for a non HDR file.
    [Fact]
    public void TheFloatLoaderConvertsAnEightBitImage()
    {
        byte[] png = WritePng();
        fixed (byte* buffer = png)
        {
            int x;
            int y;
            int channels;
            float* pixels = stbi_loadf_from_memory(buffer, png.Length, &x, &y, &channels, 4);
            Assert.True(pixels != null, FailureReason());
            try
            {
                Assert.Equal(2, x);
                Assert.Equal(2, y);

                // The first texel is full red: alpha is linear, colour goes through the gamma, so
                // red lands at one and green and blue at nought either way.
                Assert.True(float.Abs(pixels[0] - 1.0f) < 0.01f);
                Assert.True(pixels[1] < 0.01f);
                Assert.True(float.Abs(pixels[3] - 1.0f) < 0.01f);
            }
            finally
            {
                stbi_image_free(pixels);
            }
        }
    }

    /// The three knobs are stb GLOBAL VARIABLES, which C# cannot declare and the binding reaches
    /// through their exported addresses.
    ///
    /// Reading stb's documented defaults back proves the export resolved AND that the address and
    /// width are right: a wrong one would read rubbish rather than 8, minus one and one.
    [Fact]
    public void TheGlobalKnobsResolveAndReadStbsDocumentedDefaults()
    {
        Assert.Equal(8, stbi_write_png_compression_level);
        Assert.Equal(-1, stbi_write_force_png_filter);
        Assert.Equal(1, stbi_write_tga_with_rle);

        // And they are writable, which is the only reason to bind them.
        int wasLevel = stbi_write_png_compression_level;
        try
        {
            stbi_write_png_compression_level = 3;
            Assert.Equal(3, stbi_write_png_compression_level);

            // Still a PNG stb can read, written at another level.
            byte[] png = WritePng();
            fixed (byte* buffer = png)
            {
                int x;
                int y;
                int channels;
                byte* pixels = stbi_load_from_memory(buffer, png.Length, &x, &y, &channels, 4);
                Assert.True(pixels != null, FailureReason());
                stbi_image_free(pixels);
            }
        }
        finally
        {
            stbi_write_png_compression_level = wasLevel;
        }
    }

    /// stb's own zlib, which its PNG decoder uses, inflates a raw deflate stream.
    ///
    /// The same hand-built stored block the zlib binding's suite uses, so the two bindings are
    /// checked against the same known bytes rather than against each other.
    [Fact]
    public void StbsOwnZlibInflatesARawDeflateStream()
    {
        byte[] payload = Encoding.ASCII.GetBytes("stb has a zlib in it");

        // One final stored block: 0x01, then the length and its complement, then the bytes.
        List<byte> deflate = [0x01, (byte)payload.Length, 0x00];
        deflate.Add((byte)~payload.Length);
        deflate.Add(0xFF);
        deflate.AddRange(payload);

        byte[] raw = [.. deflate];
        byte[] outBuffer = new byte[64];
        fixed (byte* input = raw)
        fixed (byte* output = outBuffer)
        {
            int written = stbi_zlib_decode_noheader_buffer(output, outBuffer.Length, input,
                raw.Length);
            Assert.Equal(payload.Length, written);
            for (int i = 0; i < payload.Length; i++)
            {
                Assert.Equal(payload[i], outBuffer[i]);
            }
        }
    }
}

/// stb's flip and knob state is process-wide, so these cases never run beside each other.
[CollectionDefinition("Stbi", DisableParallelization = true)]
public sealed class StbiCollection
{
}
