using System;
using System.Collections.Generic;
using System.Threading;

namespace Diligent.Pipeline.Importer;

/// What kind of asset an import plan entry would create, which is how the review dialog groups
/// them. The built-in kinds are named here; others are registered (ImportResourceKinds: a
/// plugin's part of a model import) and take values from FirstRegistered up, which differ between
/// runs, so a stored plan names a registered kind by its id.
public enum ImportResourceKind : byte
{
    Texture = 0,
    Material = 1,
    Mesh = 2,
    Skeleton = 3,
    AnimationClip = 4,

    // 5 was a model's collision shapes, a kind physics registers now
    // (ImportResourceKinds.FormerCollisionKindId); a stored plan's 5 reads as that.

    /// A single asset importer's one product, being a texture, an image, audio, a font, and so on:
    /// the whole file is the resource.
    Asset = 6,

    /// The first value a registered kind takes.
    FirstRegistered = 32,
}

/// What the Beef declared as an `extension` on the enum: C# has extension methods for the same
/// job, and the names keep their property spelling.
public static class ImportResourceKindExtensions
{
    /// The heading the review dialog puts this group under.
    public static string Label(this ImportResourceKind kind) => kind switch
    {
        ImportResourceKind.Texture => "Textures",
        ImportResourceKind.Material => "Materials",
        ImportResourceKind.Mesh => "Meshes",
        ImportResourceKind.Skeleton => "Skeleton",
        ImportResourceKind.AnimationClip => "Animation Clips",
        ImportResourceKind.Asset => "Asset",
        _ => ImportResourceKinds.Info(kind)?.Label ?? "Resources",
    };

    /// One resource of this kind, as a heading over it says ("Material", "Animation clip").
    public static string ItemName(this ImportResourceKind kind) => kind switch
    {
        ImportResourceKind.Texture => "Texture",
        ImportResourceKind.Material => "Material",
        ImportResourceKind.Mesh => "Mesh",
        ImportResourceKind.Skeleton => "Skeleton",
        ImportResourceKind.AnimationClip => "Animation clip",
        ImportResourceKind.Asset => "Asset",
        _ => ImportResourceKinds.Info(kind)?.Name ?? "Resource",
    };
}

/// A registered kind: its id (stable, stored), how a heading over its parts reads ("Collision")
/// and what one of them is called ("Collision shape").
public sealed class ImportResourceKindInfo
{
    public ImportResourceKind Kind = ImportResourceKind.FirstRegistered;

    public string Id = string.Empty;

    public string Label = string.Empty;

    public string Name = string.Empty;

    /// Registered now; an unregistered kind keeps its value for the run.
    public bool Live = true;
}

/// The kinds registered beside the built-in ones.
///
/// LOCKED where the Beef's list was not: xunit runs a suite's classes in parallel, and one that
/// registers a kind would otherwise change the list under another reading it.
public static class ImportResourceKinds
{
    /// The id a stored plan's kind 5 (from before the collision shapes were registered) reads as.
    public const string FormerCollisionKindId = "physics.collision";

    /// Every kind registered this run, in the order first registered.
    private static readonly List<ImportResourceKindInfo> s_kinds = [];

    private static readonly Lock s_lock = new Lock();

    /// Registers the kind `id`, or returns it when it is registered already (its label and name
    /// replaced). Its value stays the same for the run, unregistered or not.
    public static ImportResourceKind Register(string id, string label, string name)
    {
        lock (s_lock)
        {
            foreach (ImportResourceKindInfo info in s_kinds)
            {
                if (info.Id == id)
                {
                    info.Label = label;
                    info.Name = name;
                    info.Live = true;
                    return info.Kind;
                }
            }

            ImportResourceKindInfo added = new ImportResourceKindInfo
            {
                Kind = (ImportResourceKind)((int)ImportResourceKind.FirstRegistered
                    + s_kinds.Count),
                Id = id,
                Label = label,
                Name = name,
            };
            s_kinds.Add(added);
            return added.Kind;
        }
    }

    /// Removes `id` from the kinds shown (its value stays reserved); false when it is not there.
    public static bool Unregister(string id)
    {
        lock (s_lock)
        {
            foreach (ImportResourceKindInfo info in s_kinds)
            {
                if ((info.Id == id) && info.Live)
                {
                    info.Live = false;
                    return true;
                }
            }

            return false;
        }
    }

    /// The kind registered as `id`; false when none is.
    public static bool Find(string id, out ImportResourceKind outKind)
    {
        lock (s_lock)
        {
            foreach (ImportResourceKindInfo info in s_kinds)
            {
                if ((info.Id == id) && info.Live)
                {
                    outKind = info.Kind;
                    return true;
                }
            }

            outKind = ImportResourceKind.Asset;
            return false;
        }
    }

    /// The registered kind `kind`, or null (a built-in kind, or one unregistered).
    public static ImportResourceKindInfo? Info(ImportResourceKind kind)
    {
        lock (s_lock)
        {
            foreach (ImportResourceKindInfo info in s_kinds)
            {
                if (info.Kind == kind)
                {
                    return info.Live ? info : null;
                }
            }

            return null;
        }
    }

    /// The registered kinds, in the order they were first registered, appended.
    public static void Registered(List<ImportResourceKind> outKinds)
    {
        ArgumentNullException.ThrowIfNull(outKinds);

        lock (s_lock)
        {
            foreach (ImportResourceKindInfo info in s_kinds)
            {
                if (info.Live)
                {
                    outKinds.Add(info.Kind);
                }
            }
        }
    }

    /// Every kind a plan may hold, in the order the import window shows them, appended: the
    /// built-in ones, then the registered ones, then a single-asset import's.
    public static void InOrder(List<ImportResourceKind> outKinds)
    {
        ArgumentNullException.ThrowIfNull(outKinds);

        outKinds.Add(ImportResourceKind.Mesh);
        outKinds.Add(ImportResourceKind.Material);
        outKinds.Add(ImportResourceKind.Texture);
        outKinds.Add(ImportResourceKind.Skeleton);
        outKinds.Add(ImportResourceKind.AnimationClip);
        Registered(outKinds);
        outKinds.Add(ImportResourceKind.Asset);
    }
}
