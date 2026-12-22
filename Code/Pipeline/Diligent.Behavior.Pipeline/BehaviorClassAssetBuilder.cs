using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Diligent.Behavior.Resource;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Pipeline.Core;
using Diligent.VFS;

namespace Diligent.Behavior.Pipeline;

/// Cooks a behaviour class: builds the game's project, describes what it produced, and writes the
/// one class this asset names.
///
/// THE LAST OF DECISION 34's THREE. With this, behavior_add has a cooked class to read, the
/// inspector's behaviour rows have properties and types, and the export's scan has something to
/// walk. Without it a game's behaviours were reachable only by compiling them into a host
/// assembly by hand.
///
/// THE BUILD IS SHARED ACROSS AN ASSET'S SIBLINGS, which matters because a game has one project
/// and many classes: cooking twenty classes must not run twenty builds. The cache is keyed by the
/// project and its last write time, so an untouched project is built once per cook and a changed
/// one is built again.
public sealed class BehaviorClassAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(BehaviorClassAsset);

    public Type ProductType => typeof(BehaviorClassSource);

    /// TRUE, AND IT IS NOT A LIE: the only thing this build reads INSIDE the content mount is the
    /// asset itself. What it really depends on, a game's .csproj and every .cs beside it, cannot be
    /// a file dependency at all: SourcePath is mount relative by construction, normalising an
    /// absolute path to empty and rejecting "..", and a game's Code folder is a SIBLING of the
    /// Sources mount rather than inside it. Measured rather than assumed: a scan that added those
    /// paths produced two dependencies with empty names.
    public bool ScanReadsOnlyTheAsset => true;

    /// 2: how each property shows. 3: the class by its full type name, as the registry knows it.
    public int Version => 3;

    /// What the build compiles against beyond the mount: the state of every game project this cook
    /// has described. IAssetBuilder documents this property for exactly that, naming a script cook
    /// as its example, and it is the only way an out of mount input reaches the recipe.
    ///
    /// A FRESH PROCESS RECOOKS ONCE, which is the deliberate cost: the cache is per process, so the
    /// first cook in a new one hashes nothing, differs from the stored recipe and rebuilds, while
    /// every cook after it compares a real state and rebuilds only when a source changed. Eager
    /// rather than stale, which is the right way round for code.
    public ulong EnvironmentHash => BehaviorProjectCache.StateHash;


    /// SUPPRESSED RATHER THAN DECLARED: IAssetBuilder.Build carries no requirement, so an
    /// implementation cannot add one. The describe below does load a game's assembly at run time,
    /// which is why this assembly is not one the player links; see the project's own comment.
    [UnconditionalSuppressMessage("Trimming", "IL2046",
        Justification = "Pipeline only: a game's assembly is described at cook time, and this "
            + "assembly is never linked into a trimmed or NativeAOT player.")]
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Pipeline only, as above.")]
    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(context);

        BehaviorClassAsset authored = (BehaviorClassAsset)asset;
        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        // A class asset made before its class is named (New Asset, then the name) cooks to the
        // empty class: nothing to instantiate, which the engine reads as no class rather than a
        // fault. No project is built for it.
        if (authored.ClassName.Length == 0)
        {
            context.Output.WriteObject(new BehaviorClassSource());
            return Result.Ok;
        }

        string project = ProjectFor(authored, context);
        if (project.Length == 0)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Behavior: '{authored.ClassName}' names no project and the cook found none, so "
                + $"it cannot be built");
            return Result.Fail(ErrorCode.NotFound);
        }

        BehaviorAssemblyDescription description = BehaviorProjectCache.Describe(project);
        if (description.IsFaulted)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Behavior: '{Path.GetFileName(project)}' could not be read: {description.Fault}");
            return Result.Fail(ErrorCode.Unknown);
        }

        BehaviorClassDescription? found = null;
        foreach (BehaviorClassDescription candidate in description.Classes)
        {
            if (string.Equals(candidate.ClassName, authored.ClassName, StringComparison.Ordinal)
                || string.Equals(candidate.FullName, authored.ClassName, StringComparison.Ordinal))
            {
                found = candidate;
                break;
            }
        }

        if (found == null)
        {
            // NAMES WHAT IS THERE, since the usual cause is a rename or a class that was never
            // registered, and a list is the difference between a guess and a fix.
            GlobalLogger.Log(LogLevel.Error,
                $"Behavior: '{authored.ClassName}' is not in '{Path.GetFileName(project)}'. "
                + $"It has: {NamesOf(description.Classes)}");
            return Result.Fail(ErrorCode.NotFound);
        }

        if (found.IsFaulted)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Behavior: '{authored.ClassName}' cannot be described: {found.Fault}");
            return Result.Fail(ErrorCode.Unknown);
        }

        BehaviorClassSource cooked = new BehaviorClassSource
        {
            // The name the registry knows it by, which is its full one: the asset may name it
            // short.
            ClassName = found.FullName,
            // The cooked product's SourceName is the FILE THE CLASS WAS DECLARED IN, which the
            // asset carries as DeclaredIn; the asset's own SourceName() is its own file and a
            // different thing entirely.
            SourceName = (authored.DeclaredIn.Length != 0)
                ? authored.DeclaredIn
                : found.ClassName + ".cs",
            Kind = found.Kind,
        };

        foreach (BehaviorPropertyDescription property in found.Properties)
        {
            cooked.Properties.Add(new BehaviorPropertyDescriptor
            {
                Name = property.Name,
                Hash = BehaviorPropertyNames.HashOf(property.Name),
                Kind = property.Kind,
                AssetType = property.AssetType,
                Default = property.Default,
                Description = property.Description,
                Replicated = property.Replicated,
                Display = property.Display,
            });
        }

        context.Output.WriteObject(cooked);
        return Result.Ok;
    }

    /// The project this class is built by: the asset's own when it names one, else the project's
    /// game project (BehaviorProjectHost.FindProject), which is where a game's code lives by
    /// convention.
    private static string ProjectFor(BehaviorClassAsset authored, AssetBuildContext? context)
    {
        // A REAL FOLDER IS REQUIRED, which the VFS deliberately hides: dependencies are mount
        // relative SourcePaths, but `dotnet build` wants a path on disk. So the cook asks whether
        // the mount is a native one and refuses otherwise, rather than pretending a pak-mounted
        // project could be compiled.
        string root = (context?.Sources as NativeFileSystem)?.Root ?? string.Empty;
        if (authored.ProjectPath.Length != 0)
        {
            return (root.Length != 0)
                ? Path.GetFullPath(Path.Combine(root, "..", authored.ProjectPath))
                : Path.GetFullPath(authored.ProjectPath);
        }

        // Beside Sources rather than under it: the project's folder holds both. With no single
        // game project the asset must say which, since picking the first would be a coin toss an
        // author could not see.
        return (root.Length != 0)
            ? BehaviorProjectHost.FindProject(Path.GetFullPath(Path.Combine(root, "..")))
            : string.Empty;
    }

    /// What the project does have, for a refusal to name: the usual cause of a class not being
    /// found is a rename, and a list is the difference between a guess and a fix.
    private static string NamesOf(IReadOnlyList<BehaviorClassDescription> classes)
    {
        if (classes.Count == 0)
        {
            return "no behaviour classes at all";
        }

        List<string> names = [];
        foreach (BehaviorClassDescription description in classes)
        {
            names.Add(description.FullName);
        }

        return string.Join(", ", names);
    }
}
