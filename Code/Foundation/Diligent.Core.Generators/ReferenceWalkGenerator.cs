using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Diligent.Core.Generators;

/// Emits a reference walk for every type a project declares that holds references: each
/// resource reference (Ref&lt;T&gt;), entity reference (EntityRef) and id reference (a struct
/// marked [IdReference], such as SceneRef) it holds, in its own fields,
/// in the structs those hold and in the elements of its lists, visited by reference so a visitor
/// can change an id in place (a prefab instance remapping its references to its own entities),
/// and registered with ReferenceWalk from a module initializer.
///
/// THIS IS THE ACCESSOR STAGE open question 6 left: the walks that answered "which resources does
/// this scene hold" and "remap this instance's references" read a component's fields by
/// reflection, and the player is NativeAOT, where the trimmer strips that metadata. They found no
/// fields and said nothing. Generated code names every field it reads, so the trimmer keeps it; a
/// field the generated code cannot name (private, protected, readonly) is reached through
/// UnsafeAccessor, which is as AOT-safe as a field access.
///
/// What is walked is what the reflected walks walked: instance fields, not properties; a struct
/// field's own fields; a List&lt;T&gt; field's elements (a [Hidden] list is runtime state and is
/// passed by); a class's base first. A field holding an object is runtime state and is not
/// followed, except as a list element whose declared type holds references, which is walked by
/// what it is at run time (a subclass's own references included). Arrays and
/// generic structs other than the references themselves are not walked, as they were not.
///
/// Every type in the project, whatever its attributes, because anything can be a component or a
/// settings block. Across projects, each marks the types it walks with [ReferenceWalked], so a
/// project walks into another assembly's struct exactly when that assembly walks it.
[Generator(LanguageNames.CSharp)]
public sealed class ReferenceWalkGenerator : IIncrementalGenerator
{
    private const string WalkTypeName = "Diligent.Core.Reflection.ReferenceWalk";
    private const string WalkedAttributeName = "Diligent.Core.Reflection.ReferenceWalkedAttribute";
    private const string HiddenAttributeName = "Diligent.Core.HiddenAttribute";
    private const string IdReferenceAttributeName = "Diligent.Resource.IdReferenceAttribute";

    private const string Walk = "global::Diligent.Core.Reflection.ReferenceWalk";
    private const string Visitor = "global::Diligent.Core.Reflection.IReferenceVisitor";
    private const string Accessor = "global::System.Runtime.CompilerServices.UnsafeAccessor";
    private const string AccessorKind =
        "global::System.Runtime.CompilerServices.UnsafeAccessorKind.Field";

    /// A type that holds references and that generated code cannot name: nothing walks it, so a
    /// prefab instance of it keeps its template's references and a scene does not hold what it
    /// names. A warning, so the build says so where reflection said nothing.
    private static readonly DiagnosticDescriptor Unreachable = new DiagnosticDescriptor(
        "DLG0009",
        "A type holding references cannot be walked",
        "'{0}' holds resource or entity references, but generated code cannot name it or a type "
            + "its walk needs (a private or protected type): make it internal, or nothing walks "
            + "its references",
        "Diligent.Reflection",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context) =>
        context.RegisterSourceOutput(context.CompilationProvider,
            static (spc, compilation) => Emit(spc, compilation));

    private static void Emit(SourceProductionContext context, Compilation compilation)
    {
        // A project that does not reach Core has nothing to register with.
        if (compilation.GetTypeByMetadataName(WalkTypeName) == null)
        {
            return;
        }

        Planner planner = new Planner(compilation);
        List<INamedTypeSymbol> types = [];
        CollectTypes(compilation.Assembly.GlobalNamespace, types);

        List<Plan> plans = [];
        foreach (INamedTypeSymbol type in types.OrderBy(t => t.ToDisplayString(),
            System.StringComparer.Ordinal))
        {
            Plan? plan = planner.PlanOf(type);
            if (plan == null)
            {
                continue;
            }

            if (!plan.Reachable)
            {
                context.ReportDiagnostic(Diagnostic.Create(Unreachable,
                    type.Locations.FirstOrDefault(), type.ToDisplayString()));
                continue;
            }

            plans.Add(plan);
        }

        if (plans.Count == 0)
        {
            return;
        }

        context.AddSource("ReferenceWalkers.g.cs", Write(plans));
    }

    /// Every class and struct the project declares, nested ones included.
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

    // ---- Writing -----------------------------------------------------------------------------

    private static string Write(List<Plan> plans)
    {
        StringBuilder source = new StringBuilder();
        _ = source.AppendLine("// <auto-generated/>");
        _ = source.AppendLine("#nullable enable");
        _ = source.AppendLine("#pragma warning disable CA2255 // a library registers its walkers as it loads");
        _ = source.AppendLine();

        foreach (Plan plan in plans)
        {
            _ = source.AppendLine(
                $"[assembly: global::Diligent.Core.Reflection.ReferenceWalked(typeof({plan.TypeName}))]");
        }

        _ = source.AppendLine();
        _ = source.AppendLine("namespace Diligent.Generated;");
        _ = source.AppendLine();
        _ = source.AppendLine("/// <summary>This project's reference walks, registered as it loads.</summary>");
        _ = source.AppendLine("internal static class ReferenceWalkers");
        _ = source.AppendLine("{");
        _ = source.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        _ = source.AppendLine("    internal static void Register()");
        _ = source.AppendLine("    {");
        for (int i = 0; i < plans.Count; i++)
        {
            string form = plans[i].IsValueType ? "RegisterStruct" : "RegisterClass";
            _ = source.AppendLine($"        {Walk}.{form}<{plans[i].TypeName}>(Walk{i});");
        }

        _ = source.AppendLine("    }");

        for (int i = 0; i < plans.Count; i++)
        {
            WriteWalk(source, plans[i], i);
        }

        _ = source.AppendLine("}");
        return source.ToString();
    }

    private static void WriteWalk(StringBuilder source, Plan plan, int index)
    {
        _ = source.AppendLine();
        _ = source.AppendLine(
            $"    private static void Walk{index}(ref {plan.TypeName} value, {Visitor} visitor)");
        _ = source.AppendLine("    {");

        if (plan.BaseName != null)
        {
            _ = source.AppendLine($"        {plan.BaseName} @base = value;");
            _ = source.AppendLine($"        {Walk}.Walk(ref @base, visitor);");
        }

        for (int j = 0; j < plan.Steps.Count; j++)
        {
            Step step = plan.Steps[j];
            string field = step.Direct
                ? $"value.@{step.Field}"
                : $"Field{Number(index)}_{Number(j)}({(plan.IsValueType ? "ref " : string.Empty)}value)";
            switch (step.Kind)
            {
                case StepKind.Resource:
                    _ = source.AppendLine($"        visitor.Resource(ref {field}.Id);");
                    break;

                case StepKind.Entity:
                    _ = source.AppendLine($"        visitor.Entity(ref {field}.Id);");
                    break;

                case StepKind.IdReference:
                    _ = source.AppendLine($"        visitor.IdReference(ref {field}.Id);");
                    break;

                case StepKind.Struct:
                    _ = source.AppendLine($"        {Walk}.Walk(ref {field}, visitor);");
                    break;

                case StepKind.ResourceList:
                case StepKind.EntityList:
                case StepKind.IdReferenceList:
                    string call = step.Kind switch
                    {
                        StepKind.ResourceList => "Resource",
                        StepKind.EntityList => "Entity",
                        _ => "IdReference",
                    };
                    _ = source.AppendLine("        {");
                    _ = source.AppendLine($"            var list = {field};");
                    _ = source.AppendLine("            if (list is not null)");
                    _ = source.AppendLine("            {");
                    _ = source.AppendLine("                for (int i = 0; i < list.Count; i++)");
                    _ = source.AppendLine("                {");
                    _ = source.AppendLine("                    var element = list[i];");
                    _ = source.AppendLine($"                    visitor.{call}(ref element.Id);");
                    _ = source.AppendLine("                    list[i] = element;");
                    _ = source.AppendLine("                }");
                    _ = source.AppendLine("            }");
                    _ = source.AppendLine("        }");
                    break;

                case StepKind.StructList:
                    _ = source.AppendLine($"        {Walk}.WalkList({field}, visitor);");
                    break;

                default:
                    _ = source.AppendLine($"        {Walk}.WalkObjects({field}, visitor);");
                    break;
            }
        }

        _ = source.AppendLine("    }");

        for (int j = 0; j < plan.Steps.Count; j++)
        {
            Step step = plan.Steps[j];
            if (step.Direct)
            {
                continue;
            }

            _ = source.AppendLine();
            _ = source.AppendLine(
                $"    [{Accessor}({AccessorKind}, Name = \"{step.Field}\")]");
            _ = source.AppendLine(
                $"    private static extern ref {step.FieldTypeName} Field{Number(index)}_{Number(j)}("
                + $"{(plan.IsValueType ? "ref " : string.Empty)}{plan.TypeName} self);");
        }
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    // ---- Planning ----------------------------------------------------------------------------

    private enum StepKind
    {
        Resource,
        Entity,
        IdReference,
        Struct,
        ResourceList,
        EntityList,
        IdReferenceList,
        StructList,
        ObjectList,
    }

    /// One field the walk reads: how, and whether generated code can name it directly or needs
    /// an accessor (a private, protected or readonly field).
    private sealed record Step(StepKind Kind, string Field, bool Direct, string FieldTypeName);

    private sealed record Plan(string TypeName, bool IsValueType, string? BaseName,
        List<Step> Steps, bool Reachable);

    /// Works out which types hold references, remembering each answer: a source type by its
    /// fields, another assembly's by whether that assembly walks it.
    private sealed class Planner
    {
        private static readonly SymbolDisplayFormat Qualified =
            SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
                SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers
                | SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

        private readonly Compilation m_compilation;
        private readonly Dictionary<ITypeSymbol, bool> m_walks =
            new Dictionary<ITypeSymbol, bool>(SymbolEqualityComparer.Default);
        private readonly Dictionary<IAssemblySymbol, HashSet<ITypeSymbol>> m_walkedByAssembly =
            new Dictionary<IAssemblySymbol, HashSet<ITypeSymbol>>(SymbolEqualityComparer.Default);

        public Planner(Compilation compilation) => m_compilation = compilation;

        /// The walk for a source type, or null when it holds no references or cannot have a
        /// walker at all (a static class, a generic definition, a ref struct).
        public Plan? PlanOf(INamedTypeSymbol type)
        {
            if (!IsCandidate(type) || !Walks(type))
            {
                return null;
            }

            bool reachable = Nameable(type);
            List<Step> steps = [];
            foreach (IFieldSymbol field in InstanceFields(type))
            {
                Step? step = StepOf(field, out bool fieldReachable);
                if (step != null)
                {
                    steps.Add(step);
                    reachable &= fieldReachable;
                }
            }

            string? baseName = null;
            if ((type.TypeKind == TypeKind.Class) && (type.BaseType is INamedTypeSymbol baseType)
                && Walks(baseType))
            {
                baseName = baseType.ToDisplayString(Qualified);
                reachable &= Nameable(baseType);
            }

            return new Plan(type.ToDisplayString(Qualified), type.IsValueType, baseName, steps,
                reachable);
        }

        /// Whether a walk of this type visits anything.
        private bool Walks(ITypeSymbol type)
        {
            if (m_walks.TryGetValue(type, out bool known))
            {
                return known;
            }

            if (type is not INamedTypeSymbol named || !IsCandidate(named))
            {
                return false;
            }

            if (!SymbolEqualityComparer.Default.Equals(named.ContainingAssembly,
                m_compilation.Assembly))
            {
                bool walked = WalkedBy(named.ContainingAssembly).Contains(named);
                m_walks[type] = walked;
                return walked;
            }

            // Assumed not while its own fields are asked, so a type reaching itself ends.
            m_walks[type] = false;
            bool any = InstanceFields(named).Any(field => StepOf(field, out _) != null)
                || ((named.TypeKind == TypeKind.Class) && (named.BaseType != null)
                    && Walks(named.BaseType));
            m_walks[type] = any;
            return any;
        }

        private Step? StepOf(IFieldSymbol field, out bool reachable)
        {
            reachable = true;
            ITypeSymbol type = field.Type;
            StepKind kind;
            if (IsResource(type))
            {
                kind = StepKind.Resource;
            }
            else if (IsEntity(type))
            {
                kind = StepKind.Entity;
            }
            else if (IsIdReference(type))
            {
                kind = StepKind.IdReference;
            }
            else if (IsList(type, out ITypeSymbol? element))
            {
                if (IsHidden(field))
                {
                    return null;
                }

                if (IsResource(element!))
                {
                    kind = StepKind.ResourceList;
                }
                else if (IsEntity(element!))
                {
                    kind = StepKind.EntityList;
                }
                else if (IsIdReference(element!))
                {
                    kind = StepKind.IdReferenceList;
                }
                else if (IsPlainStruct(element!) && Walks(element!))
                {
                    kind = StepKind.StructList;
                }
                else if (IsObject(element!) && Walks(element!))
                {
                    kind = StepKind.ObjectList;
                }
                else
                {
                    return null;
                }
            }
            else if (IsPlainStruct(type) && Walks(type))
            {
                kind = StepKind.Struct;
            }
            else
            {
                return null;
            }

            // A list is only read, so a readonly one is fine as it is; anything passed by
            // reference has to be writable.
            bool byReference = kind is StepKind.Resource or StepKind.Entity
                or StepKind.IdReference or StepKind.Struct;
            bool direct = Accessible(field) && !(byReference && field.IsReadOnly);
            if (!direct)
            {
                reachable = Nameable(type);
            }

            return new Step(kind, field.Name, direct, type.ToDisplayString(Qualified));
        }

        /// The fields a walk reads: the type's own instance fields, with storage.
        private static IEnumerable<IFieldSymbol> InstanceFields(INamedTypeSymbol type) =>
            type.GetMembers().OfType<IFieldSymbol>().Where(field => !field.IsStatic
                && !field.IsConst && !field.IsFixedSizeBuffer && !field.IsImplicitlyDeclared
                && (field.Type.TypeKind != TypeKind.Pointer));

        /// A class or struct that can carry a walker: not static, not generic (nor inside a
        /// generic type), not a ref struct, nameable from a file.
        private static bool IsCandidate(INamedTypeSymbol type)
        {
            if (((type.TypeKind != TypeKind.Class) && (type.TypeKind != TypeKind.Struct))
                || type.IsStatic || type.IsRefLikeType || type.IsFileLocal
                || type.IsImplicitlyDeclared)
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

        private HashSet<ITypeSymbol> WalkedBy(IAssemblySymbol assembly)
        {
            if (m_walkedByAssembly.TryGetValue(assembly, out HashSet<ITypeSymbol>? known))
            {
                return known;
            }

            HashSet<ITypeSymbol> walked = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
            foreach (AttributeData attribute in assembly.GetAttributes())
            {
                if ((attribute.AttributeClass?.ToDisplayString() == WalkedAttributeName)
                    && (attribute.ConstructorArguments.Length == 1)
                    && (attribute.ConstructorArguments[0].Value is ITypeSymbol named))
                {
                    _ = walked.Add(named);
                }
            }

            m_walkedByAssembly[assembly] = walked;
            return walked;
        }

        private bool Accessible(ISymbol symbol) =>
            m_compilation.IsSymbolAccessibleWithin(symbol, m_compilation.Assembly);

        /// Whether generated code in this assembly can write the type's name.
        private bool Nameable(ITypeSymbol type) => type switch
        {
            INamedTypeSymbol named => Accessible(named)
                && named.TypeArguments.All(Nameable),
            IArrayTypeSymbol array => Nameable(array.ElementType),
            _ => Accessible(type),
        };

        private static bool IsHidden(IFieldSymbol field) =>
            field.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == HiddenAttributeName);

        private static bool IsResource(ITypeSymbol type) =>
            type is INamedTypeSymbol named && (named.Name == "Ref") && (named.Arity == 1)
                && (named.ContainingNamespace?.ToDisplayString() == "Diligent.Resource");

        private static bool IsEntity(ITypeSymbol type) =>
            type is INamedTypeSymbol named && (named.Name == "EntityRef") && (named.Arity == 0)
                && (named.ContainingNamespace?.ToDisplayString() == "Diligent.Scenes");

        /// A struct marked [IdReference]: an asset named by its Id alone (a SceneRef).
        private static bool IsIdReference(ITypeSymbol type) =>
            (type.TypeKind == TypeKind.Struct)
                && type.GetAttributes().Any(a =>
                    a.AttributeClass?.ToDisplayString() == IdReferenceAttributeName);

        private static bool IsList(ITypeSymbol type, out ITypeSymbol? element)
        {
            element = null;
            if (type is INamedTypeSymbol named && (named.Arity == 1)
                && (named.OriginalDefinition.ToDisplayString()
                    == "System.Collections.Generic.List<T>"))
            {
                element = named.TypeArguments[0];
                return true;
            }

            return false;
        }

        /// A struct whose own fields may hold references: no primitive, enum, Guid, nullable or
        /// other generic struct.
        private static bool IsPlainStruct(ITypeSymbol type) =>
            (type.TypeKind == TypeKind.Struct) && (type.SpecialType == SpecialType.None)
                && type is INamedTypeSymbol named && !named.IsGenericType
                && (named.ToDisplayString() != "System.Guid");

        /// A list element walked by what it is at run time: a class (not a string) or an
        /// interface.
        private static bool IsObject(ITypeSymbol type) =>
            (type.TypeKind == TypeKind.Class) && (type.SpecialType != SpecialType.System_String);
    }
}
