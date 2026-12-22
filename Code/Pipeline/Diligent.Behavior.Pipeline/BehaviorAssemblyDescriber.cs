using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using Diligent.Behavior.Resource;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Resource;

namespace Diligent.Behavior.Pipeline;

/// Describes the behaviour classes in a game's built assembly.
///
/// BY CONSTRUCTING THEM, which is forced by the contract rather than chosen: the default of a
/// tunable is whatever a fresh instance holds, and a class may declare tunables and subscriptions
/// in code, which no metadata says. So the describer makes one of each class, asks it, and throws
/// it away. How a [BehaviorProperty] field shows is read from its attributes here, once, so the
/// player never reflects over it.
///
/// WHICH MEANS A TUNABLE DECLARED IN CODE MUST BE DECLARED IN THE CONSTRUCTOR to reach the
/// inspector. The contract allows declaring in Start as well, and the engine is happy either way,
/// but Start wants a scene and an entity that an editor describing a class does not have. A class
/// that declares only in Start describes as having no tunables, which is a limitation of the
/// describer and is said in the editor rather than guessed at.
public static class BehaviorAssemblyDescriber
{
    /// Describes `assemblyPath`, unloading what it loaded before returning.
    ///
    /// Nothing from the game's assembly escapes: the descriptions are plain values, so the caller
    /// cannot be holding a type that keeps the context alive.
    [RequiresUnreferencedCode("Reflects over a game's own assembly to find its behaviours.")]
    public static BehaviorAssemblyDescription Describe(string assemblyPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(assemblyPath);

        if (!File.Exists(assemblyPath))
        {
            return new BehaviorAssemblyDescription { Fault = $"no assembly at '{assemblyPath}'" };
        }

        BehaviorAssemblyDescription description = DescribeInContext(assemblyPath, out WeakReference alive);

        // UNLOADED BEFORE RETURNING, and the collection is what makes it true: Unload() only marks
        // the context, and the assembly goes when nothing references it. Two passes because a
        // finalizer may resurrect a reference for one.
        for (int attempt = 0; (attempt < 10) && alive.IsAlive; ++attempt)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        if (alive.IsAlive)
        {
            // Said rather than swallowed: a context that will not go means the next build's
            // assembly cannot replace this one, which is the whole point of the collectible load.
            GlobalLogger.Log(LogLevel.Warning,
                $"Behavior: the context for '{Path.GetFileName(assemblyPath)}' did not unload, so "
                + $"a rebuild will not replace it. Something is holding one of its types.");
        }

        return description;
    }

    /// The load, the reflection and the unload, in a method of its own so every local that could
    /// hold the context is out of scope before the caller collects.
    [MethodImpl(MethodImplOptions.NoInlining)]
    [RequiresUnreferencedCode("Reflects over a game's own assembly to find its behaviours.")]
    private static BehaviorAssemblyDescription DescribeInContext(string assemblyPath,
        out WeakReference alive)
    {
        BehaviorLoadContext context = new BehaviorLoadContext(assemblyPath);
        alive = new WeakReference(context);

        try
        {
            Assembly assembly = context.LoadFromAssemblyPath(Path.GetFullPath(assemblyPath));
            List<BehaviorClassDescription> classes = [];

            foreach (Type type in assembly.GetTypes())
            {
                BehaviorKind kind = KindOf(type);
                if (kind == BehaviorKind.None)
                {
                    continue;
                }

                classes.Add(DescribeClass(type, kind));
            }

            classes.Sort((a, b) => string.CompareOrdinal(a.FullName, b.FullName));
            return new BehaviorAssemblyDescription { Classes = classes };
        }
        catch (BadImageFormatException e)
        {
            return new BehaviorAssemblyDescription { Fault = $"not a managed assembly: {e.Message}" };
        }
        catch (FileLoadException e)
        {
            return new BehaviorAssemblyDescription { Fault = $"could not be loaded: {e.Message}" };
        }
        catch (ReflectionTypeLoadException e)
        {
            // A reference the game has and the editor does not: named, because the fix is the
            // game's project rather than the editor's.
            return new BehaviorAssemblyDescription
            {
                Fault = $"its types could not all be loaded: {e.Message}",
            };
        }
        finally
        {
            context.Unload();
        }
    }

    /// Which base a class derives from, or None for anything that is not a behaviour: an abstract
    /// base of the game's own, a helper, or a type that merely sits in the same assembly.
    private static BehaviorKind KindOf(Type type)
    {
        if (type.IsAbstract || !type.IsClass || type.IsGenericTypeDefinition)
        {
            return BehaviorKind.None;
        }

        if (typeof(EntityBehavior).IsAssignableFrom(type))
        {
            return BehaviorKind.Entity;
        }

        if (typeof(SceneBehavior).IsAssignableFrom(type))
        {
            return BehaviorKind.Scene;
        }

        if (typeof(RunBehavior).IsAssignableFrom(type))
        {
            return BehaviorKind.Run;
        }

        return BehaviorKind.None;
    }

    /// One class: constructed, asked, and described.
    [RequiresUnreferencedCode("Constructs a game's behaviour to read what it declares.")]
    private static BehaviorClassDescription DescribeClass(Type type, BehaviorKind kind)
    {
        string className = type.Name;
        string fullName = BehaviorRegistry.NameOf(type);

        if (type.GetConstructor(Type.EmptyTypes) == null)
        {
            // The registry creates behaviours with no arguments, so a class without such a
            // constructor cannot be made by the engine either. A fault rather than an omission.
            return new BehaviorClassDescription
            {
                ClassName = className,
                FullName = fullName,
                Kind = kind,
                Fault = "it has no parameterless constructor, so the engine cannot create it",
            };
        }

        Diligent.Behavior.Behavior? instance;
        try
        {
            instance = Activator.CreateInstance(type) as Diligent.Behavior.Behavior;
        }
        catch (TargetInvocationException e)
        {
            // A constructor that throws: the game's bug, reported where an author can see it
            // rather than taking the describe down with it.
            return new BehaviorClassDescription
            {
                ClassName = className,
                FullName = fullName,
                Kind = kind,
                Fault = $"its constructor threw {e.InnerException?.GetType().Name}: "
                    + $"{e.InnerException?.Message}",
            };
        }
        catch (MissingMethodException e)
        {
            return new BehaviorClassDescription
            {
                ClassName = className,
                FullName = fullName,
                Kind = kind,
                Fault = $"it could not be created: {e.Message}",
            };
        }

        if (instance == null)
        {
            return new BehaviorClassDescription
            {
                ClassName = className,
                FullName = fullName,
                Kind = kind,
                Fault = "it is not a Behavior, though it derives from one of the bases",
            };
        }

        List<BehaviorPropertyDescription> properties = [];
        foreach (BehaviorPropertyBinding binding in instance.Properties.Bindings)
        {
            // THE DEFAULT IS READ, NOT INFERRED: the getter answers the field the author
            // initialised, which is the only place that value exists.
            BehaviorValue value = BehaviorValue.None;
            try
            {
                value = binding.Read();
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // A getter that throws on a fresh instance still leaves a usable description: the
                // tunable is listed with no default rather than the class being dropped.
                GlobalLogger.Log(LogLevel.Warning,
                    $"Behavior: '{fullName}.{binding.Name}' threw reading its default: {e.Message}");
            }

            FieldInfo? field = binding.Field?.OwnerType.GetField(binding.Field.FieldName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
                    | BindingFlags.DeclaredOnly);
            properties.Add(new BehaviorPropertyDescription
            {
                Name = binding.Name,
                Kind = binding.Kind,
                Replicated = binding.Replicated,
                Default = value,
                AssetType = AssetTypeOf(field),
                Description = field?.GetCustomAttribute<DescriptionAttribute>()?.Text
                    ?? string.Empty,
                Display = DisplayOf(field),
            });
        }

        foreach (BehaviorPropertyDescription property in properties)
        {
            string condition = property.Display.VisibleWhen;
            string other = condition.Split('=')[0];
            if ((condition.Length != 0)
                && !properties.Exists(p => string.Equals(p.Name, other, StringComparison.Ordinal)))
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Behavior: '{fullName}.{property.Name}' is visible when '{condition}', and "
                    + $"'{other}' is not a property of the class: it always shows");
            }
        }

        List<string> messages = [];
        foreach (string name in instance.Messages.Names)
        {
            messages.Add(name);
        }

        return new BehaviorClassDescription
        {
            ClassName = className,
            FullName = fullName,
            Kind = kind,
            Properties = properties,
            Messages = messages,
        };
    }

    /// The type the field refers to, in full: a Ref&lt;T&gt;'s T, or what a Guid's [References]
    /// names. Empty for any other.
    private static string AssetTypeOf(FieldInfo? field)
    {
        if (ReferenceShape.IsBound(field?.FieldType))
        {
            return ReferenceShape.Target(field!.FieldType)!.FullName ?? string.Empty;
        }

        ReferencesAttribute? references = field?.GetCustomAttribute<ReferencesAttribute>();
        return references?.Target?.FullName ?? references?.TargetName ?? string.Empty;
    }

    /// How the field's attributes say it shows; the plain display for a property declared in code.
    [RequiresUnreferencedCode("Reads an enum's names from a game's own assembly.")]
    private static BehaviorPropertyDisplay DisplayOf(FieldInfo? field)
    {
        BehaviorPropertyDisplay display = new BehaviorPropertyDisplay();
        if (field == null)
        {
            return display;
        }

        display.DisplayName = field.GetCustomAttribute<DisplayNameAttribute>()?.Name
            ?? string.Empty;
        display.VisibleWhen = field.GetCustomAttribute<VisibleWhenAttribute>()?.Condition
            ?? string.Empty;
        display.Hidden = field.GetCustomAttribute<HiddenAttribute>() != null;
        display.ReadOnly = field.GetCustomAttribute<ReadOnlyAttribute>() != null;

        RangeAttribute? range = field.GetCustomAttribute<RangeAttribute>();
        if (range != null)
        {
            display.HasRange = true;
            display.Min = range.Min;
            display.Max = range.Max;
            display.Step = range.Step;
        }

        if (field.FieldType == typeof(Float4))
        {
            AsColorAttribute? color = field.GetCustomAttribute<AsColorAttribute>();
            display.IsColor = color != null;
            display.ShowsAlpha = color?.ShowsAlpha ?? true;
        }

        if (field.FieldType.IsEnum)
        {
            display.ChoicesAreFlags = field.FieldType.GetCustomAttribute<FlagsAttribute>() != null;
            display.ChoiceNames.AddRange(Enum.GetNames(field.FieldType));
            foreach (object value in Enum.GetValuesAsUnderlyingType(field.FieldType))
            {
                display.ChoiceValues.Add((value is ulong bits)
                    ? unchecked((long)bits)
                    : Convert.ToInt64(value, CultureInfo.InvariantCulture));
            }
        }

        return display;
    }
}
