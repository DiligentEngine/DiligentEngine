using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Content;
using Diligent.Engine.Behavior;
using Diligent.Engine.Composition;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

namespace Diligent.Editor.Project;

/// A behaviour class a scene, a prefab or the project names that would not run: where it is named
/// and why.
public sealed class BehaviorClassProblem
{
    /// The scene or prefab that names it; null for the project's settings.
    public Instance? Source { get; init; }

    /// Where in it ("entity 'guard' behaviour 1", "the scene's Level", "the project's run
    /// behaviour").
    public string Where { get; init; } = string.Empty;

    public string ClassName { get; init; } = string.Empty;

    /// Why it would not run, with the classes of its kind the game declares whose names are
    /// nearest.
    public string Problem { get; init; } = string.Empty;

    public override string ToString() => (Source != null)
        ? $"{Source.GetPath()}: {Where}: {Problem}"
        : $"{Where}: {Problem}";
}

/// The check that what a project names as behaviour classes is what the game's code declares:
/// every entity behaviour and Level in every scene and prefab, and the run behaviour. A class is
/// code, so a name the code does not declare is not a cook failure but a behaviour that would not
/// run: the editor runs this when the game's code loads, an export before it builds, and the MCP
/// tools when a scene is validated or the project's health is asked.
///
/// Asked only of a host with the game's code loaded: with none, every class would read as missing.
public static class BehaviorClassCheck
{
    /// The most nearest names a problem offers.
    private const int MostSuggestions = 3;

    /// One class named in a scene: where, the name, the kind its slot takes.
    public readonly record struct Named(string Where, string ClassName, BehaviorKind Kind);

    /// Every problem in `project`, in the order its scenes and prefabs are found, then the run
    /// behaviour's.
    [RequiresUnreferencedCode("A scene's components are read by reflection.")]
    public static void Run(EditorProject project, BehaviorClassCatalog classes,
        List<BehaviorClassProblem> outProblems)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(classes);
        ArgumentNullException.ThrowIfNull(outProblems);

        List<Instance> scenes = [];
        ExportStaging.CollectScenes(project.SourceDb.RootGroup, scenes);
        List<Named> named = [];
        foreach (Instance scene in scenes)
        {
            named.Clear();
            using Scene loaded = new Scene("check");
            EngineSceneComposition.AddAllSceneManagers(loaded);

            // A scene that does not load is project_health's and the cook's to report.
            if (SceneStorage.LoadScene(scene, loaded).IsError)
            {
                continue;
            }

            Collect(loaded, named);
            foreach (Named one in named)
            {
                Add(classes, scene, one.Where, one.ClassName, one.Kind, outProblems);
            }
        }

        Add(classes, null, "the project's run behaviour", project.Settings.RunBehaviorClass,
            BehaviorKind.Run, outProblems);
    }

    /// Every class `scene` names: each entity's behaviours, then its Level.
    public static void Collect(Scene scene, List<Named> outNamed)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outNamed);
        BehaviorComponentManager? behaviors = scene.GetSystem<BehaviorComponentManager>();
        behaviors?.ForEach((in BehaviorComponent component, EntityHandle owner) =>
        {
            if (component.Behaviors == null)
            {
                return;
            }

            for (int i = 0; i < component.Behaviors.Count; i++)
            {
                string className = component.Behaviors[i].BehaviorClass;
                if (className.Length != 0)
                {
                    outNamed.Add(new Named(string.Create(CultureInfo.InvariantCulture,
                        $"entity '{scene.GetEntityName(owner)}' behaviour {i}"), className,
                        BehaviorKind.Entity));
                }
            }
        });

        if ((scene.GetSystem<BehaviorSystem>()?.Settings is SceneBehaviorSettings level)
            && (level.BehaviorClass.Length != 0))
        {
            outNamed.Add(new Named("the scene's Level", level.BehaviorClass, BehaviorKind.Scene));
        }
    }

    /// Why a slot of `kind` naming `className` would not run; null when it would (or names none).
    public static string? ProblemOf(BehaviorClassCatalog classes, string className,
        BehaviorKind kind)
    {
        ArgumentNullException.ThrowIfNull(classes);
        ArgumentNullException.ThrowIfNull(className);
        if (className.Length == 0)
        {
            return null;
        }

        BehaviorClass? found = classes.Find(className);
        if (found == null)
        {
            if (BehaviorClassNames.IsFormerAssetId(className))
            {
                return $"names a class asset by its id ({className}); opening the project in the editor names the class by its type";
            }

            string nearest = Nearest(classes, className, kind);
            return (nearest.Length != 0)
                ? $"no behaviour class '{className}' is declared by the game's code (nearest: {nearest}) - it would not run"
                : $"no behaviour class '{className}' is declared by the game's code - it would not run";
        }

        return (found.Kind != kind)
            ? $"'{className}' derives from {BehaviorKinds.TypeName(found.Kind)}, and this slot needs {BehaviorKinds.TypeName(kind)} - it would not run"
            : null;
    }

    private static void Add(BehaviorClassCatalog classes, Instance? source, string where,
        string className, BehaviorKind kind, List<BehaviorClassProblem> outProblems)
    {
        string? problem = ProblemOf(classes, className, kind);
        if (problem != null)
        {
            outProblems.Add(new BehaviorClassProblem
            {
                Source = source,
                Where = where,
                ClassName = className,
                Problem = problem,
            });
        }
    }

    /// The declared classes of `kind` whose names are nearest `className`'s, comma-joined: those
    /// whose short name is the same first (a class moved to another namespace), then by how few
    /// edits their short names are apart, within a third of the name's length.
    private static string Nearest(BehaviorClassCatalog classes, string className, BehaviorKind kind)
    {
        string shortName = ShortName(className);
        int reach = Math.Max(2, shortName.Length / 3);
        List<BehaviorClass> candidates = [];
        classes.ClassesOf(kind, candidates);
        List<(int Distance, string Name)> near = [];
        foreach (BehaviorClass candidate in candidates)
        {
            int distance = Distance(ShortName(candidate.ClassName), shortName);
            if (distance <= reach)
            {
                near.Add((distance, candidate.ClassName));
            }
        }

        near.Sort((a, b) => (a.Distance != b.Distance)
            ? a.Distance.CompareTo(b.Distance)
            : string.CompareOrdinal(a.Name, b.Name));
        List<string> names = [];
        for (int i = 0; (i < near.Count) && (i < MostSuggestions); i++)
        {
            names.Add(near[i].Name);
        }

        return string.Join(", ", names);
    }

    private static string ShortName(string className)
    {
        int dot = className.LastIndexOf('.');
        return (dot < 0) ? className : className[(dot + 1)..];
    }

    /// Edits (insert, delete, replace) between `a` and `b`, ignoring case.
    private static int Distance(string a, string b)
    {
        int[] previous = new int[b.Length + 1];
        int[] current = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (int i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int replace = (char.ToLowerInvariant(a[i - 1]) == char.ToLowerInvariant(b[j - 1]))
                    ? 0
                    : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + replace);
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }
}
