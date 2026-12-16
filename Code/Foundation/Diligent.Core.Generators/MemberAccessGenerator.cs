using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Diligent.Core.Generators;

/// Emits field accessors, a get and a set per public instance field, for the types a project's
/// code reads or writes by NAME: a property track's path, a replicated field. Registered with
/// FieldAccessors from a module initializer.
///
/// THE OTHER HALF OF OPEN QUESTION 6's ACCESSORS. Those consumers resolved a name with
/// Type.GetField and read and wrote through FieldInfo; under NativeAOT the trimmer strips the
/// fields, so a property track found no 'Position' on Transform and switched itself off. Generated
/// code names every field it reaches, so the trimmer keeps them.
///
/// WHICH TYPES, without asking anyone to mark them: every component, found as the T of each
/// ComponentManager&lt;T&gt; the project derives a manager from or names in code; every [Reflect] type the project
/// declares, the opt in for anything else (a settings block, Transform); and every struct one of
/// those holds in a public field, so a path can walk into it. A type two projects both reach is
/// registered by whichever loads first, the same either way.
[Generator(LanguageNames.CSharp)]
public sealed class MemberAccessGenerator : IIncrementalGenerator
{
    private const string AccessorsTypeName = "Diligent.Core.Reflection.FieldAccessors";
    private const string ReflectAttributeName = "Diligent.Core.Reflection.ReflectAttribute";

    private const string Reflection = "global::Diligent.Core.Reflection";

    private static readonly SymbolDisplayFormat Qualified =
        SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
            SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers
            | SymbolDisplayMiscellaneousOptions.UseSpecialTypes
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    public void Initialize(IncrementalGeneratorInitializationContext context) =>
        context.RegisterSourceOutput(context.CompilationProvider,
            static (spc, compilation) => Emit(spc, compilation));

    private static void Emit(SourceProductionContext context, Compilation compilation)
    {
        if (compilation.GetTypeByMetadataName(AccessorsTypeName) == null)
        {
            return;
        }

        List<INamedTypeSymbol> declared = [];
        CollectTypes(compilation.Assembly.GlobalNamespace, declared);

        // The roots: components named by this project's managers, and its [Reflect] types.
        HashSet<INamedTypeSymbol> chosen =
            new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        Queue<INamedTypeSymbol> pending = new Queue<INamedTypeSymbol>();
        foreach (INamedTypeSymbol type in declared)
        {
            for (INamedTypeSymbol? at = type.BaseType; at != null; at = at.BaseType)
            {
                if (IsComponentManager(at) && at.TypeArguments[0] is INamedTypeSymbol component)
                {
                    Add(component);
                }
            }

            if (type.GetAttributes().Any(a =>
                a.AttributeClass?.ToDisplayString() == ReflectAttributeName))
            {
                Add(type);
            }
        }

        // And every manager the project names in code without deriving one, as a game that adds
        // a ComponentManager<T> of its component directly does.
        foreach (SyntaxTree tree in compilation.SyntaxTrees)
        {
            SemanticModel? model = null;
            foreach (GenericNameSyntax name in tree.GetRoot().DescendantNodes()
                .OfType<GenericNameSyntax>())
            {
                if (!name.Identifier.ValueText.EndsWith("ComponentManager", System.StringComparison.Ordinal))
                {
                    continue;
                }

                model ??= compilation.GetSemanticModel(tree);
                if (model.GetSymbolInfo(name).Symbol is not INamedTypeSymbol named)
                {
                    continue;
                }

                for (INamedTypeSymbol? at = named; at != null; at = at.BaseType)
                {
                    if (IsComponentManager(at) && at.TypeArguments[0] is INamedTypeSymbol component)
                    {
                        Add(component);
                    }
                }
            }
        }

        // And every struct they hold in a public field, so a path walks into it.
        while (pending.Count != 0)
        {
            foreach (IFieldSymbol field in PublicFields(pending.Dequeue()))
            {
                if (IsPlainStruct(field.Type) && field.Type is INamedTypeSymbol nested)
                {
                    Add(nested);
                }
            }
        }

        List<INamedTypeSymbol> types = chosen
            .OrderBy(t => t.ToDisplayString(), System.StringComparer.Ordinal)
            .ToList();
        if (types.Count == 0)
        {
            return;
        }

        context.AddSource("MemberAccessors.g.cs", Write(types));

        void Add(INamedTypeSymbol type)
        {
            if (IsCandidate(type) && Nameable(type) && chosen.Add(type))
            {
                pending.Enqueue(type);
            }
        }

        bool Nameable(ITypeSymbol type) => type switch
        {
            INamedTypeSymbol named => compilation.IsSymbolAccessibleWithin(named,
                    compilation.Assembly)
                && named.TypeArguments.All(Nameable),
            IArrayTypeSymbol array => Nameable(array.ElementType),
            ITypeParameterSymbol => false,
            _ => compilation.IsSymbolAccessibleWithin(type, compilation.Assembly),
        };

        string Write(List<INamedTypeSymbol> written)
        {
            StringBuilder source = new StringBuilder();
            _ = source.AppendLine("// <auto-generated/>");
            _ = source.AppendLine("#nullable enable");
            _ = source.AppendLine("#pragma warning disable CA2255 // a library registers its accessors as it loads");
            _ = source.AppendLine();
            _ = source.AppendLine("namespace Diligent.Generated;");
            _ = source.AppendLine();
            _ = source.AppendLine("/// <summary>This project's field accessors, registered as it loads.</summary>");
            _ = source.AppendLine("internal static class MemberAccessors");
            _ = source.AppendLine("{");
            _ = source.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
            _ = source.AppendLine("    internal static void Register()");
            _ = source.AppendLine("    {");
            foreach (INamedTypeSymbol type in written)
            {
                string owner = type.ToDisplayString(Qualified);
                string kind = type.IsValueType ? "StructField" : "ClassField";
                _ = source.AppendLine($"        {Reflection}.FieldAccessors.Register(typeof({owner}), [");
                foreach (IFieldSymbol field in PublicFields(type))
                {
                    if (!Nameable(field.Type))
                    {
                        continue;
                    }

                    string fieldType = field.Type.ToDisplayString(Qualified);
                    string name = field.Name;
                    string set = field.IsReadOnly
                        ? "null"
                        : $"static (ref {owner} owner, {fieldType} value) => owner.@{name} = value";
                    _ = source.AppendLine(
                        $"            new {Reflection}.{kind}<{owner}, {fieldType}>(\"{name}\", "
                        + $"static (ref {owner} owner) => owner.@{name}, {set}, "
                        + $"{AttributesOf(field)}),");
                }

                _ = source.AppendLine("        ]);");
            }

            _ = source.AppendLine("    }");
            _ = source.AppendLine("}");
            return source.ToString();
        }

        string AttributesOf(IFieldSymbol field)
        {
            List<string> named = [];
            foreach (AttributeData attribute in field.GetAttributes())
            {
                if ((attribute.AttributeClass is INamedTypeSymbol type) && !type.IsGenericType
                    && Nameable(type))
                {
                    named.Add($"typeof({type.ToDisplayString(Qualified)})");
                }
            }

            return (named.Count == 0)
                ? "global::System.Type.EmptyTypes"
                : $"[{string.Join(", ", named)}]";
        }
    }

    private static void CollectTypes(INamespaceOrTypeSymbol container, List<INamedTypeSymbol> outTypes)
    {
        foreach (ISymbol member in container.GetMembers())
        {
            if (member is INamespaceSymbol space)
            {
                CollectTypes(space, outTypes);
            }
            else if (member is INamedTypeSymbol type && type.Locations.Any(l => l.IsInSource))
            {
                outTypes.Add(type);
                CollectTypes(type, outTypes);
            }
        }
    }

    private static bool IsComponentManager(INamedTypeSymbol type) =>
        (type.Name == "ComponentManager") && (type.Arity == 1)
            && (type.ContainingNamespace?.ToDisplayString() == "Diligent.Scenes");

    /// The public instance fields a name resolves to, a class's inherited ones after its own, as
    /// a reflected lookup of public fields found them.
    private static IEnumerable<IFieldSymbol> PublicFields(INamedTypeSymbol type)
    {
        HashSet<string> seen = [];
        for (INamedTypeSymbol? at = type;
            (at != null) && (at.SpecialType != SpecialType.System_Object)
                && (at.SpecialType != SpecialType.System_ValueType);
            at = at.BaseType)
        {
            foreach (IFieldSymbol field in at.GetMembers().OfType<IFieldSymbol>())
            {
                if ((field.DeclaredAccessibility == Accessibility.Public) && !field.IsStatic
                    && !field.IsConst && !field.IsFixedSizeBuffer && !field.IsImplicitlyDeclared
                    && (field.Type.TypeKind != TypeKind.Pointer) && seen.Add(field.Name))
                {
                    yield return field;
                }
            }
        }
    }

    /// A class or struct that can carry accessors: not static, not generic (nor inside a generic
    /// type), not a ref struct, not an enum.
    private static bool IsCandidate(INamedTypeSymbol type)
    {
        if (((type.TypeKind != TypeKind.Class) && (type.TypeKind != TypeKind.Struct))
            || type.IsStatic || type.IsRefLikeType || type.IsFileLocal || type.IsImplicitlyDeclared)
        {
            return false;
        }

        for (INamedTypeSymbol? at = type; at != null; at = at.ContainingType)
        {
            if (at.IsGenericType)
            {
                return false;
            }
        }

        return true;
    }

    /// A struct a path may walk into: no primitive, enum, Guid or generic struct.
    private static bool IsPlainStruct(ITypeSymbol type) =>
        (type.TypeKind == TypeKind.Struct) && (type.SpecialType == SpecialType.None)
            && type is INamedTypeSymbol named && !named.IsGenericType
            && (named.ToDisplayString() != "System.Guid");
}
