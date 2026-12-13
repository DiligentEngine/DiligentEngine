using System;
using System.Text;
using Xunit;

namespace Imgui.Tests;

/// The label marshalling the panel wrappers do: what a C API reads is NUL terminated UTF-8, and
/// a buffer too small for one says so rather than writing a label with no terminator.
///
/// ADDED BY THE PORT, with ImguiUi: Beef handed a StringView to a `char8*` parameter and C#
/// cannot, so the conversion is the engine's and is checked here. The widgets themselves need a
/// context and a device, which the playground samples exercise.
public class ImguiUiTests
{
    [Fact]
    public void ALabelIsWrittenAsNulTerminatedUtf8()
    {
        Span<byte> buffer = stackalloc byte[16];
        int written = ImguiUi.WriteUtf8("voices", buffer);

        // Six bytes and the terminator.
        Assert.Equal(7, written);
        Assert.Equal("voices", Encoding.UTF8.GetString(buffer[..6]));
        Assert.Equal(0, buffer[6]);
    }

    [Fact]
    public void AMultibyteLabelIsMeasuredInBytesNotCharacters()
    {
        Span<byte> buffer = stackalloc byte[16];

        // Two characters, four bytes, and the terminator.
        int written = ImguiUi.WriteUtf8("éè", buffer);
        Assert.Equal(5, written);
        Assert.Equal(0, buffer[4]);
    }

    [Fact]
    public void ALabelThatDoesNotFitIsRefusedRatherThanTruncated()
    {
        Span<byte> tooSmall = stackalloc byte[4];

        // Four bytes of text leave no room for the terminator.
        Assert.Equal(-1, ImguiUi.WriteUtf8("abcd", tooSmall));

        Span<byte> exact = stackalloc byte[5];
        Assert.Equal(5, ImguiUi.WriteUtf8("abcd", exact));
    }
}
