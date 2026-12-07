using System;
using Xunit;

namespace Diligent.Models.IO.Tests;

/// A loader that records what it was asked and claims whichever extensions it is told to.
public sealed class FakeLoader : IModelLoader
{
    public FakeLoader(string handles) => Handles = handles;

    public string Handles { get; }

    public string LastPath { get; private set; } = string.Empty;

    public int Loads { get; private set; }

    public ModelLoadResult Answer { get; set; } = ModelLoadResult.Ok;

    public bool SupportsExtension(ReadOnlySpan<char> extension) =>
        extension.SequenceEqual(Handles);

    public ModelLoadResult Load(string path, Model model)
    {
        Loads++;
        LastPath = path;
        return Answer;
    }
}

/// Dispatch by extension, which is what lets a caller load a model without naming a
/// format and lets a new format touch nothing that already exists.
///
/// The registry is PROCESS WIDE, as the Beef's was, and every case here clears it on the way
/// in and the way out. One class holds them all, and xunit runs a class's methods one at a
/// time, so nothing else can be mid-registration while one runs.
public class ModelLoaderRegistryTests
{
    public ModelLoaderRegistryTests() => ModelLoaderRegistry.Clear();

    [Fact]
    public void ALoaderIsChosenByExtension()
    {
        try
        {
            FakeLoader gltf = new FakeLoader(".gltf");
            FakeLoader fbx = new FakeLoader(".fbx");
            ModelLoaderRegistry.Register(gltf);
            ModelLoaderRegistry.Register(fbx);

            Assert.True(ModelLoaderRegistry.HasLoaders);
            Assert.Equal(2, ModelLoaderRegistry.LoaderCount);

            Model model = new Model();
            Assert.Equal(ModelLoadResult.Ok,
                ModelLoaderRegistry.Load("assets/hero.fbx", model));

            Assert.Equal(1, fbx.Loads);
            Assert.Equal(0, gltf.Loads);
            Assert.Equal("assets/hero.fbx", fbx.LastPath);
        }
        finally
        {
            ModelLoaderRegistry.Clear();
        }
    }

    /// An extension nothing claims is reported as unsupported rather than silently doing
    /// nothing, so a caller can tell "no loader" from "loaded an empty model".
    [Fact]
    public void AnUnknownExtensionIsReportedAsUnsupported()
    {
        try
        {
            ModelLoaderRegistry.Register(new FakeLoader(".gltf"));

            Model model = new Model();
            Assert.Equal(ModelLoadResult.UnsupportedFormat,
                ModelLoaderRegistry.Load("thing.obj", model));
            Assert.Equal(ModelLoadResult.UnsupportedFormat,
                ModelLoaderRegistry.Load("noextension", model));
        }
        finally
        {
            ModelLoaderRegistry.Clear();
        }
    }

    /// With no loaders at all it is still unsupported, not a crash: a headless tool that
    /// never registered one still gets an answer.
    [Fact]
    public void AnEmptyRegistryAnswersRatherThanTrapping()
    {
        Assert.False(ModelLoaderRegistry.HasLoaders);
        Model model = new Model();
        Assert.Equal(ModelLoadResult.UnsupportedFormat,
            ModelLoaderRegistry.Load("thing.gltf", model));
    }

    /// A loader's own failure comes back as its own result, not flattened into
    /// "unsupported": a corrupt file and an unknown format are different problems.
    [Fact]
    public void ALoadersFailureIsReportedAsItsOwn()
    {
        try
        {
            FakeLoader loader = new FakeLoader(".gltf") { Answer = ModelLoadResult.ParseError };
            ModelLoaderRegistry.Register(loader);

            Model model = new Model();
            Assert.Equal(ModelLoadResult.ParseError,
                ModelLoaderRegistry.Load("broken.gltf", model));
            Assert.Equal(1, loader.Loads);
        }
        finally
        {
            ModelLoaderRegistry.Clear();
        }
    }

    /// Registering the same loader twice does not get it consulted twice, which is what
    /// happens when a module is brought up more than once.
    [Fact]
    public void RegisteringTwiceRegistersOnce()
    {
        try
        {
            FakeLoader loader = new FakeLoader(".gltf");
            ModelLoaderRegistry.Register(loader);
            ModelLoaderRegistry.Register(loader);
            ModelLoaderRegistry.Register(loader);

            Assert.Equal(1, ModelLoaderRegistry.LoaderCount);
            ModelLoaderRegistry.Register(null);
            Assert.Equal(1, ModelLoaderRegistry.LoaderCount);
        }
        finally
        {
            ModelLoaderRegistry.Clear();
        }
    }

    /// A loader can be taken back out. It lives in the library that registered it, so a
    /// host closing that library must remove it first.
    [Fact]
    public void ALoaderCanBeUnregistered()
    {
        try
        {
            FakeLoader loader = new FakeLoader(".gltf");
            ModelLoaderRegistry.Register(loader);
            Assert.True(ModelLoaderRegistry.Unregister(loader));
            Assert.False(ModelLoaderRegistry.HasLoaders);

            Model model = new Model();
            Assert.Equal(ModelLoadResult.UnsupportedFormat,
                ModelLoaderRegistry.Load("thing.gltf", model));

            Assert.False(ModelLoaderRegistry.Unregister(loader));
        }
        finally
        {
            ModelLoaderRegistry.Clear();
        }
    }

    /// The FIRST loader claiming an extension wins, so registration order decides and a
    /// later loader is a fallback rather than an override.
    [Fact]
    public void TheFirstClaimingLoaderWins()
    {
        try
        {
            FakeLoader first = new FakeLoader(".gltf");
            FakeLoader second = new FakeLoader(".gltf");
            ModelLoaderRegistry.Register(first);
            ModelLoaderRegistry.Register(second);

            Model model = new Model();
            _ = ModelLoaderRegistry.Load("thing.gltf", model);

            Assert.Equal(1, first.Loads);
            Assert.Equal(0, second.Loads);
        }
        finally
        {
            ModelLoaderRegistry.Clear();
        }
    }

    /// The extension is taken from the last dot in the FILE NAME. A dot in a directory
    /// name must not be mistaken for an extension on a file that has none.
    [Fact]
    public void TheExtensionComesFromTheFileNameOnly()
    {
        Assert.Equal(".gltf", ModelLoaderRegistry.GetExtension("model.gltf").ToString());
        Assert.Equal(".fbx", ModelLoaderRegistry.GetExtension("a/b/c/model.fbx").ToString());

        // Two dots: the LAST one is the extension.
        Assert.Equal(".gz", ModelLoaderRegistry.GetExtension("archive.tar.gz").ToString());

        // A dotted directory and a file with no extension of its own.
        Assert.True(ModelLoaderRegistry.GetExtension("v1.2/model").IsEmpty);
        Assert.True(ModelLoaderRegistry.GetExtension("also\\v1.2\\model").IsEmpty,
            "the backslash counts as a separator too");
        Assert.True(ModelLoaderRegistry.GetExtension("").IsEmpty);

        // A dotfile is all extension, which is what the last dot rule says.
        Assert.Equal(".gltf", ModelLoaderRegistry.GetExtension(".gltf").ToString());
    }
}
