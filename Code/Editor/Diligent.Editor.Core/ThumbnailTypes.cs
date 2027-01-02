namespace Diligent.Editor.Core;

using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Resource;
using Diligent.Scene;
using Diligent.VFS;

/// A shared behaviour debugger breakpoint: a code page's gutter toggles them per source file and
/// line, a Game run applies them to its debugger. Plain data, so a remote debugger consumes the
/// same set.
public sealed class ScriptBreakpoint
{
    public ScriptBreakpoint(string file, int line)
    {
        File = file;
        Line = line;
    }

    /// The source file name, the section the runtime reports.
    public string File { get; }

    /// 1 based.
    public int Line { get; }
}

/// The paused debugger's location, the innermost frame: set by a Game run's debugger listener on a
/// breakpoint or a step, cleared on resume or stop. The code page editing that file shows it as the
/// execution line marker.
public sealed class ScriptExecutionPoint
{
    public string File = string.Empty;

    /// 1 based.
    public int Line;

    public bool Active;
}

/// A page that plays something back: a clip, a cue, an effect, a graph preview. The playback actions
/// (playback.play, playback.stop, playback.restart) drive any page that implements this, so every
/// page's transport is the same three toolbar buttons with the same meaning:
/// - Play is a toggle, checked while playing: it starts, pauses and resumes;
/// - Stop stops and rewinds to the start;
/// - Restart plays from the start.
public interface IPlaybackPage
{
    /// Whether there is anything to play: a clip loaded, an effect built.
    bool CanPlay { get; }

    bool IsPlaying { get; }

    /// Starts from the start when stopped, or resumes where it paused.
    void Play();

    void Pause();

    /// Stops and rewinds to the start.
    ///
    /// NOT `Stop`, which the Beef called it: CA1716 refuses a virtual or interface member named for
    /// a reserved word in another language, VB's Stop here, and the rule is a build error in this
    /// solution. The other three keep their names.
    void StopPlayback();

    /// Plays from the start.
    void Restart();
}

/// How the stage views a staged job. The default is an orthographic camera along (1,1,1) aimed at
/// Center, sized from Radius. A generator with a view of its own (a scene document, as its page last
/// showed it) sets HasView with that camera's View and Projection (a square aspect), its Eye and its
/// FarZ, and the stage renders through it instead. PrewarmSteps simulation ticks, 1/60 s each, run
/// before the render, for content that is empty at t=0: particles.
public struct ThumbnailFraming
{
    public ThumbnailFraming()
    {
    }

    public Float3 Center = Float3.Zero;

    public float Radius = 1.0f;

    public bool HasView;

    public Float4x4 View = Float4x4.Identity();

    public Float4x4 Projection = Float4x4.Identity();

    public Float3 Eye = Float3.Zero;

    public float FarZ = 1000.0f;

    public uint PrewarmSteps;
}

/// What a thumbnail generator's MAIN thread half hands to its worker half.
///
/// The point of the split is that reading is the expensive part. Prepare opens what it needs and
/// composes a small header; the worker reads the stream and the generator sees the header followed
/// by the bytes. Reading the source whole on the main thread, which is what a payload of bytes
/// forced, froze the asset browser for as long as the file took: a large image, a wave, a font, up
/// to a burst of them per frame.
///
/// Either half may be empty. A generator whose whole input is small enough to compose on the main
/// thread, or which reads from the instance's own streams, can fill only the header.
public sealed class ThumbnailPrepared
{
    /// Composed on the MAIN thread, and handed to Generate first.
    public List<byte> Header { get; } = [];

    /// Read on the LIGHT worker: its bytes follow the header.
    ///
    /// Opening a stream is cheap and touches the content database, which is why it happens on the
    /// main thread; draining it is what moves.
    public IStream? Stream { get; private set; }

    /// Takes the stream, which the caller must not keep.
    public void TakeStream(IStream? stream)
    {
        (Stream as IDisposable)?.Dispose();
        Stream = stream;
    }
}

/// One per asset type thumbnail producer, split across threads: Prepare runs on the MAIN thread and
/// gathers everything the worker needs, content access being main thread only since a cook or a
/// delete can run beside the light lane; Generate runs on the LIGHT worker over that payload, CPU
/// only, no UI, no GPU. The output is already thumbnail sized; the service saves it verbatim.
public interface IThumbnailGenerator
{
    /// The content asset type names covered, full names as an instance carries them.
    void AssetTypeNames(List<string> outNames);

    /// MAIN thread: what the worker will need, WITHOUT reading it. `sources` is the project's
    /// Sources/ mount, where imported source files live by mount relative path; embedded data lives
    /// in the instance's streams.
    ///
    /// Open a stream and hand it over rather than draining it: the read is the expensive part and
    /// belongs on the worker. A header composed here arrives before those bytes.
    Result Prepare(Instance instance, IFileSystem sources, ThumbnailPrepared outPrepared);

    /// LIGHT worker: the thumbnail pixels from the prepared payload.
    Result Generate(ReadOnlySpan<byte> payload, Diligent.Image.Image outImage);
}

/// A GPU thumbnail producer: populates an offscreen preview scene for one asset; the STAGE in the
/// preview module owns the camera, the render and the readback around it. Every call is MAIN thread.
/// Stage is called once per frame until it returns Ready or Failed, the stage bounding the retries;
/// Unstage removes exactly what Stage added.
///
/// NeedsPrivateScene false stages into the SHARED persistent scene, cheap, the generator owning
/// persistent entities toggled active per job. True gives each job a FRESH scene with the app's full
/// manager set, destroyed at the job's end: for a generator instantiating arbitrary content,
/// prefabs, scene documents, simulated effects, where teardown by hand or leaked scene state would
/// be the bug.
public interface ISceneThumbnailGenerator
{
    bool NeedsPrivateScene { get; }

    void AssetTypeNames(List<string> outNames);

    ThumbnailStageStep Stage(Guid id, Scene scene, ResourceManager resources,
        ref ThumbnailFraming outFraming);

    void Unstage(Scene scene);

    /// A hash of what the thumbnail shows, for a type the cook keeps no record of (a scene or a
    /// prefab document, which no builder cooks): the cache file is named by it, so a change to it
    /// makes a new thumbnail. Nought, the default, leaves it to the cook's recipe hash.
    ulong ContentHash(Instance instance) => 0;

    /// The assets the thumbnail shows (a scene's meshes and materials), for a type named by
    /// ContentHash: their cooked state goes into the cache file's name, so a cook that makes or
    /// remakes one draws the thumbnail again. None, the default.
    void Dependencies(Instance instance, List<Guid> outIds)
    {
    }
}

/// One queued GPU thumbnail job: the stage drives it, the service keeps the books.
public struct SceneThumbnailJob
{
    public Guid Id;

    /// Borrowed; lives on the service.
    public ISceneThumbnailGenerator? Generator;

    public bool IsEmpty => Id == Guid.Empty;
}

// THE BEEF'S `OwnedThumbnailDrawable` IS GONE. It was an ImageDrawable subclass whose only job was
// to own its pixels, so the thumbnail service's map could drop an entry while the UI still drew it.
// Here `ImageDrawable` holds its ImageData by reference and is sealed: a drawable handed out keeps
// its image alive by itself, which is the property that type existed to provide.
