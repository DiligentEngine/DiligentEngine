using System.Runtime.InteropServices;
using Xunit;
using static SDL3.SDL;

namespace SDL3.Tests;

/// The generated SDL3 binding, against the SDL3 the engine ships.
///
/// What is being checked is not SDL. It is that the declarations the generator wrote agree with
/// the library: a wrong structure size, a wrong enum value or a wrong calling convention is
/// invisible at compile time and wrong at run time, and only a call finds it out.
///
/// The video cases run on SDL's dummy driver, which is what both source trees do: Sedulous sets
/// SDL_VIDEODRIVER through SDL_setenv_unsafe before any init and Raptor's shell tests do the
/// same, so a suite needs no display and never flashes a window at whoever is running it. A
/// window actually on screen is a visual check, and those belong to the user.
[Collection("SDL")]
public unsafe class BindingTests
{
    /// SDL's own environment, not the managed one: a managed SetEnvironmentVariable never
    /// reaches the C library on Unix. Set before SDL_Init, since that is where the driver is
    /// chosen.
    private static void UseDummyDriver()
    {
        SDL_Environment environment = SDL_GetEnvironment();
        Assert.False(environment.IsNull);
        Assert.True(SDL_SetEnvironmentVariable(environment, Utf8("SDL_VIDEODRIVER"),
            Utf8("dummy"), true));
    }

    /// The engine's rule is that an allocation is visible where it happens, so the binding takes
    /// byte* and not string. A test may allocate, so this is where the transcoding goes.
    private static byte* Utf8(string text) => (byte*)Marshal.StringToCoTaskMemUTF8(text);

    private static string? Text(byte* utf8) => Marshal.PtrToStringUTF8((nint)utf8);

    /// The headers this binding was generated from and the library it calls have to be the same
    /// version, or every other case here is checking the wrong thing. SDL_VERSION is the
    /// constant the generator worked out of the header's own arithmetic, five macro expansions
    /// deep; SDL_GetVersion asks the library.
    ///
    /// Exact where the engine ships its own SDL (Windows). Linux links the SYSTEM's, which a
    /// distribution moves along patch releases (3.4.2 on the box this was measured on), and SDL
    /// keeps its ABI across them: there the library has to be the same major and minor version,
    /// and no older than the headers.
    [Fact]
    public void TheLibraryIsTheVersionTheHeadersDescribe()
    {
        Assert.Equal((3 * 1000000) + (4 * 1000) + 0, SDL_VERSION);
        int library = SDL_GetVersion();
        if (System.OperatingSystem.IsWindows())
        {
            Assert.Equal(SDL_VERSION, library);
            return;
        }

        Assert.Equal(SDL_VERSION / 1000, library / 1000);
        Assert.True(library >= SDL_VERSION, $"the library is {library}, older than {SDL_VERSION}");
    }

    [Fact]
    public void AnErrorIsSetAndReadBack()
    {
        Assert.True(SDL_ClearError());
        Assert.Equal(string.Empty, Text(SDL_GetError()));

        // SDL_SetError is variadic in C. The binding declares the format parameter alone, so the
        // caller formats first and the text goes through as it is. It answers false always: it
        // is written to be returned from a function that failed.
        Assert.False(SDL_SetError(Utf8("the shape of a failure")));
        Assert.Equal("the shape of a failure", Text(SDL_GetError()));

        Assert.True(SDL_ClearError());
    }

    [Fact]
    public void VideoComesUpOnTheDummyDriverAndGoesDownAgain()
    {
        UseDummyDriver();

        Assert.True(SDL_Init(SDL_INIT_VIDEO), Text(SDL_GetError()));
        try
        {
            Assert.Equal(SDL_INIT_VIDEO, SDL_WasInit(SDL_INIT_VIDEO));
            Assert.Equal("dummy", Text(SDL_GetCurrentVideoDriver()));
        }
        finally
        {
            SDL_Quit();
        }

        Assert.Equal(0u, SDL_WasInit(0));
    }

    [Fact]
    public void AWindowKeepsTheSizeAndTitleItWasGiven()
    {
        UseDummyDriver();
        Assert.True(SDL_Init(SDL_INIT_VIDEO), Text(SDL_GetError()));

        try
        {
            SDL_Window window = SDL_CreateWindow(Utf8("Diligent stage 0"), 800, 600,
                SDL_WINDOW_HIDDEN);
            Assert.False(window.IsNull, Text(SDL_GetError()));

            try
            {
                Assert.NotEqual(0u, SDL_GetWindowID(window));
                Assert.Equal("Diligent stage 0", Text(SDL_GetWindowTitle(window)));

                int width = 0;
                int height = 0;
                Assert.True(SDL_GetWindowSize(window, &width, &height));
                Assert.Equal(800, width);
                Assert.Equal(600, height);

                Assert.True(SDL_SetWindowTitle(window, Utf8("renamed")));
                Assert.Equal("renamed", Text(SDL_GetWindowTitle(window)));

                // The flag asked for on creation is a flag the window reports.
                Assert.Equal(SDL_WINDOW_HIDDEN, SDL_GetWindowFlags(window) & SDL_WINDOW_HIDDEN);
            }
            finally
            {
                SDL_DestroyWindow(window);
            }
        }
        finally
        {
            SDL_Quit();
        }
    }

    /// The event union is the structure a binding is most likely to get wrong, because nothing
    /// says so until one field reads as another field's bytes. A pushed event polled back proves
    /// the layout from both sides at once.
    [Fact]
    public void AnEventPushedIsTheEventPolled()
    {
        UseDummyDriver();
        Assert.True(SDL_Init(SDL_INIT_VIDEO), Text(SDL_GetError()));

        try
        {
            SDL_Event drained = default;
            SDL_PumpEvents();
            while (SDL_PollEvent(&drained))
            {
                // Whatever the dummy driver had to say on startup, out of the way.
            }

            SDL_Event pushed = default;
            pushed.user.type = (uint)SDL_EventType.SDL_EVENT_USER;
            pushed.user.code = 4242;
            Assert.True(SDL_PushEvent(&pushed), Text(SDL_GetError()));

            bool seen = false;
            SDL_Event polled = default;
            while (SDL_PollEvent(&polled))
            {
                if (polled.type != (uint)SDL_EventType.SDL_EVENT_USER)
                {
                    continue;
                }

                Assert.Equal(4242, polled.user.code);
                seen = true;
            }

            Assert.True(seen, "the event that went in came back out");
        }
        finally
        {
            SDL_Quit();
        }
    }

    /// Sizes the ABI fixes, pinned here: these are what a wrong field type or a missed padding
    /// member would change, and the event union carries SDL's own padding member to hold it to
    /// 128 whatever the compiler would otherwise have done.
    [Fact]
    public void TheStructuresAreTheSizeTheAbiSaysTheyAre()
    {
        Assert.Equal(128, sizeof(SDL_Event));
        Assert.Equal(16, sizeof(SDL_Rect));
        Assert.Equal(16, sizeof(SDL_FRect));
        Assert.Equal(8, sizeof(SDL_Point));
        Assert.Equal(4, sizeof(SDL_Color));
        Assert.Equal(16, sizeof(SDL_FColor));
    }

    /// An opaque handle is a pointer in C and one field here, so it has to be one pointer wide,
    /// and a null one has to read as null rather than as something to call into.
    [Fact]
    public void AHandleIsOnePointerWideAndKnowsWhenItIsNull()
    {
        Assert.Equal(sizeof(nint), sizeof(SDL_Window));
        Assert.Equal(sizeof(nint), sizeof(SDL_Renderer));

        SDL_Window none = default;
        Assert.True(none.IsNull);
        Assert.Equal(none, default(SDL_Window));
        Assert.True(none == default(SDL_Window));
    }

    /// The constants the generator worked out from the headers' own macro arithmetic, against
    /// what the library makes of the same thing. SDL_PIXELFORMAT_RGBA8888 is one
    /// SDL_DEFINE_PIXELFORMAT over four enum members of three other enums.
    [Fact]
    public void TheComputedConstantsAreWhatTheLibrarySays()
    {
        Assert.Equal("SDL_PIXELFORMAT_RGBA8888",
            Text(SDL_GetPixelFormatName(SDL_PixelFormat.SDL_PIXELFORMAT_RGBA8888)));

        Assert.Equal(SDL_PixelFormat.SDL_PIXELFORMAT_RGBA8888,
            SDL_GetPixelFormatForMasks(32, 0xFF000000u, 0x00FF0000u, 0x0000FF00u, 0x000000FFu));

        // And the other direction, which also says the four out parameters are in the right
        // order: one wrong one would swap red and blue in every texture the engine uploads.
        int bits = 0;
        uint red = 0;
        uint green = 0;
        uint blue = 0;
        uint alpha = 0;
        Assert.True(SDL_GetMasksForPixelFormat(SDL_PixelFormat.SDL_PIXELFORMAT_RGBA8888,
            &bits, &red, &green, &blue, &alpha));
        Assert.Equal(32, bits);
        Assert.Equal(0xFF000000u, red);
        Assert.Equal(0x000000FFu, alpha);
    }
}

/// SDL is one library with one global state, so the cases that init it do not run beside each
/// other. xunit runs the classes of one collection in turn.
[CollectionDefinition("SDL", DisableParallelization = true)]
public class SdlCollection
{
}
