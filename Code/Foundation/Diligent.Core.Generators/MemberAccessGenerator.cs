using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Diligent.Core.Generators;

/// Emits field accessors, a get and a set per public instance field, for the types a project's
/// code reads or writes by NAME: a property track's path, a replicated field, a setting, an
/// inspector's row. Each field's attributes are made by the generated code, with their values, and
/// so are the type's own (TypeAttributeTable): what a consumer would otherwise read with
/// GetCustomAttribute. Beside them, the inspector's members (a non-public [InspectorField] field,
/// an [InspectorProperty] getter with its setter), and each type in TypeTable with how to make one
/// and whether it holds references, with the other types its fields hold (a Ref&lt;T&gt;, a List,
/// a Guid). Registered with FieldAccessors, TypeAttributeTable and TypeTable from a module
/// initializer.
///
/// THE OTHER HALF OF OPEN QUESTION 6's ACCESSORS. Those consumers resolved a name with
/// Type.GetField and read and wrote through FieldInfo, found types with Assembly.GetTypes and made
/// them with Activator; under NativeAOT the trimmer strips what no code names, so a property track
/// found no 'Position' on Transform and switched itself off. Generated code names every field it
/// reaches and every constructor it calls, so the trimmer keeps them.
///
/// WHICH TYPES, without asking anyone to mark them: every component, found as the T of each
/// ComponentManager&lt;T&gt; the project derives a manager from or names in code; every [Reflect]
/// type the project declares, the opt in for anything else (Transform); every type the project
/// declares that carries, or has a field or method carrying, an attribute marked [NeedsAccessors]
/// ([Serialized], [DisplayName], [Hidden], [Setting], [IdReference] and the inspector's others);
/// every struct or class one of those holds in a field it shows, or as a list's, an array's or an
/// inline buffer's element, so a path can walk into it; and every class the project declares that
/// derives from one of those, which a list of the base may hold. A type two projects both reach is
/// registered by whichever loads first, the same either way.
[Generator(LanguageNames.CSharp)]
public sealed class MemberAccessGenerator : IIncrementalGenerator
{
    private const string AccessorsTypeName = "Diligent.Core.Reflection.FieldAccessors";
    private const string ReflectAttributeName = "Diligent.Core.Reflection.ReflectAttribute";
    private const string NeedsAccessorsAttributeName =
        "Diligent.Core.Reflection.NeedsAccessorsAttribute";
    private const string InspectorFieldAttributeName = "Diligent.Core.InspectorFieldAttribute";
    private const string InspectorPropertyAttributeName =
        "Diligent.Core.InspectorPropertyAttribute";
    private const string UnsafeAccessor = "global::System.Runtime.CompilerServices.UnsafeAccessor";
    private const string UnsafeAccessorField =
        "global::System.Runtime.CompilerServices.UnsafeAccessorKind.Field";

    private const string Reflection = "global::Diligent.Core.Reflection";

    private static readonly SymbolDisplayFormat Qualified =
        SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
            SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers
            | SymbolDisplayMiscellaneousOptions.UseSpecialTypes
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    // As typeof takes a type: without nullable reference annotations, which it refuses.
    private static readonly SymbolDisplayFormat Unannotated =
        SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
            SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers
            | SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    /// A type that needs accessors (a [Reflect] type, a marked one, one a field holds or one
    /// deriving from those) that generated code cannot name, being private or protected: its grid
    /// would be empty and its lookups miss, which reflection never said either. A warning, which
    /// the build refuses, so the type is made internal where it is declared.
    private static readonly DiagnosticDescriptor Unnameable = new DiagnosticDescriptor(
        "DLG0013",
        "A type read by its accessors cannot be named",
        "'{0}' is read by name at run time (an inspector, a setting, a lookup), but generated code "
            + "cannot name it (a private or protected type): make it internal, or it has no "
            + "accessors",
        "Diligent.Reflection",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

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
        HashSet<INamedTypeSymbol> unnameable =
            new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (INamedTypeSymbol type in declared)
        {
            for (INamedTypeSymbol? at = type.BaseType; at != null; at = at.BaseType)
            {
                if (IsComponentManager(at) && at.TypeArguments[0] is INamedTypeSymbol component)
                {
                    _ = Add(component);
                }
            }

            if (type.GetAttributes().Any(a =>
                a.AttributeClass?.ToDisplayString() == ReflectAttributeName))
            {
                _ = Add(type);
            }

            if (MarkedForAccessors(type))
            {
                _ = Add(type);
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
                        _ = Add(component);
                    }
                }
            }

            // And every type given as typeof to a parameter marked [NeedsAccessors]: the method
            // reads the type it is handed by its accessors, as an inspector over a type does, so
            // the type is named where it is passed, whichever assembly declares it.
            foreach (TypeOfExpressionSyntax typeOf in tree.GetRoot().DescendantNodes()
                .OfType<TypeOfExpressionSyntax>())
            {
                if (typeOf.Parent is not ArgumentSyntax argument)
                {
                    continue;
                }

                model ??= compilation.GetSemanticModel(tree);
                if ((model.GetOperation(argument) is IArgumentOperation { Parameter: { } parameter })
                    && parameter.GetAttributes().Any(a =>
                        a.AttributeClass?.ToDisplayString() == NeedsAccessorsAttributeName)
                    && (model.GetTypeInfo(typeOf.Type).Type is INamedTypeSymbol passed))
                {
                    _ = Add(passed);
                }
            }
        }

        // And what they hold, so a path walks into it and an inspector shows it: every struct
        // or class a public or [InspectorField] field holds, and the element of a list, an array
        // or an inline buffer one holds; and every class this project declares that derives from
        // a chosen one, which a list of the base may hold.
        bool grew = true;
        while (grew)
        {
            while (pending.Count != 0)
            {
                INamedTypeSymbol holder = pending.Dequeue();
                foreach (IFieldSymbol field in PublicFields(holder).Concat(InspectorFields(holder)))
                {
                    foreach (INamedTypeSymbol held in Held(field.Type))
                    {
                        _ = Add(held);
                    }
                }
            }

            grew = false;
            foreach (INamedTypeSymbol type in declared)
            {
                // GROWN ONLY BY WHAT JOINS: a class Add refuses stays out, and counting it would
                // loop for ever.
                if ((type.TypeKind == TypeKind.Class) && !chosen.Contains(type)
                    && DerivesFromChosen(type) && Add(type))
                {
                    grew = true;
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

        // A field's type comes with its nullable mark (Material?), which a typeof or a new
        // refuses: the type is kept without it.
        bool Add(INamedTypeSymbol type)
        {
            INamedTypeSymbol plain =
                (INamedTypeSymbol)type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
            if (!IsCandidate(plain))
            {
                return false;
            }

            if (!Nameable(plain))
            {
                // Said once, and only of a type declared here, where it can be fixed.
                if (SymbolEqualityComparer.Default.Equals(plain.ContainingAssembly,
                    compilation.Assembly) && unnameable.Add(plain))
                {
                    context.ReportDiagnostic(Diagnostic.Create(Unnameable,
                        plain.Locations.FirstOrDefault(), plain.ToDisplayString()));
                }

                return false;
            }

            if (chosen.Add(plain))
            {
                pending.Enqueue(plain);
                return true;
            }

            return false;
        }

        bool DerivesFromChosen(INamedTypeSymbol type)
        {
            for (INamedTypeSymbol? at = type.BaseType; at != null; at = at.BaseType)
            {
                if (chosen.Contains(at) || MarkedForAccessors(at) || at.GetAttributes().Any(a =>
                    a.AttributeClass?.ToDisplayString() == ReflectAttributeName))
                {
                    return true;
                }
            }

            return false;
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
            List<string> unsafeAccessors = [];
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
                        + $"{AttributesOf(field.GetAttributes())}),");
                }

                _ = source.AppendLine("        ]);");

                List<IFieldSymbol> inspected = InspectorFields(type)
                    .Where(field => Nameable(field.Type)
                        && (field.DeclaredAccessibility != Accessibility.Public))
                    .ToList();
                List<(IMethodSymbol Getter, string Name, IMethodSymbol? Setter, AttributeData Mark)>
                    properties = InspectorProperties(type);
                if ((inspected.Count != 0) || (properties.Count != 0))
                {
                    _ = source.AppendLine(
                        $"        {Reflection}.FieldAccessors.RegisterInspected(typeof({owner}), [");
                    foreach (IFieldSymbol field in inspected)
                    {
                        string fieldType = field.Type.ToDisplayString(Qualified);
                        string access = AccessorFor(field, type, unsafeAccessors);
                        string set = field.IsReadOnly
                            ? "null"
                            : $"static (ref {owner} owner, {fieldType} value) => {access} = value";
                        _ = source.AppendLine(
                            $"            new {Reflection}.{kind}<{owner}, {fieldType}>(\"{field.Name}\", "
                            + $"static (ref {owner} owner) => {access}, {set}, "
                            + $"{AttributesOf(field.GetAttributes())}),");
                    }

                    _ = source.AppendLine("        ], [");
                    foreach ((IMethodSymbol getter, string name, IMethodSymbol? setter, _) in properties)
                    {
                        string valueType = getter.ReturnType.ToDisplayString(Qualified);
                        string set = (setter == null)
                            ? "null"
                            : $"static (ref {owner} owner, {valueType} value) => "
                                + $"owner.@{setter.Name}(value)";
                        _ = source.AppendLine(
                            $"            new {Reflection}.{kind}<{owner}, {valueType}>({SymbolDisplay.FormatLiteral(name, true)}, "
                            + $"static (ref {owner} owner) => owner.@{getter.Name}(), {set}, "
                            + $"{AttributesOf(getter.GetAttributes())}),");
                    }

                    _ = source.AppendLine("        ]);");
                }

                string make = Makeable(type) ? $"static () => new {owner}()" : "null";
                _ = source.AppendLine($"        {Reflection}.TypeTable.Register(typeof({owner}), {make}, "
                    + $"{ContainsReferences(owner)});");

                string own = AttributesOf(type.GetAttributes());
                if (own != NoAttributes)
                {
                    _ = source.AppendLine(
                        $"        {Reflection}.TypeAttributeTable.Register(typeof({owner}), {own});");
                }
            }

            // The other types those fields hold (a Ref<T>, a List<T>, an inline buffer, a Guid),
            // which have no accessors of their own but which an editor makes to fill a field and
            // asks whether they hold references.
            HashSet<INamedTypeSymbol> describedTypes =
                new HashSet<INamedTypeSymbol>(written, SymbolEqualityComparer.Default);
            HashSet<string> held = [];
            foreach (INamedTypeSymbol type in written)
            {
                foreach (IFieldSymbol field in PublicFields(type).Concat(InspectorFields(type)))
                {
                    CollectHeld(field.Type, describedTypes, held);
                }
            }

            foreach (string other in held.OrderBy(g => g, System.StringComparer.Ordinal))
            {
                _ = source.AppendLine(
                    $"        {Reflection}.TypeTable.Register(typeof({other}), static () => new {other}(), "
                    + $"{ContainsReferences(other)});");
            }

            _ = source.AppendLine("    }");
            foreach (string accessor in unsafeAccessors)
            {
                _ = source.AppendLine();
                _ = source.Append(accessor);
            }

            _ = source.AppendLine("}");
            return source.ToString();
        }

        // An [InspectorField] field the generated class cannot name, reached through an
        // UnsafeAccessor declared on the type that declares it, which is as AOT-safe as a field
        // access; a field it can name directly.
        string AccessorFor(IFieldSymbol field, INamedTypeSymbol owner, List<string> outAccessors)
        {
            if ((field.DeclaredAccessibility is Accessibility.Internal
                    or Accessibility.ProtectedOrInternal)
                && compilation.IsSymbolAccessibleWithin(field, compilation.Assembly))
            {
                return $"owner.@{field.Name}";
            }

            string name = $"Field{outAccessors.Count}";
            INamedTypeSymbol declaring = field.ContainingType;
            string parameter = declaring.IsValueType
                ? $"ref {declaring.ToDisplayString(Qualified)} owner"
                : $"{declaring.ToDisplayString(Qualified)} owner";
            outAccessors.Add(
                $"    [{UnsafeAccessor}({UnsafeAccessorField}, Name = \"{field.Name}\")]\n"
                + $"    private static extern ref {field.Type.ToDisplayString(Qualified)} {name}({parameter});\n");

            // A struct's own box is passed by reference, so a write lands in it.
            return owner.IsValueType ? $"{name}(ref owner)" : $"{name}(owner)";
        }

        // A type a field holds that generated code can name and make and that has no accessors
        // here: a struct (no primitive, enum or Nullable), or a closed List; the generic types
        // among its arguments and an array's element too.
        void CollectHeld(ITypeSymbol type, HashSet<INamedTypeSymbol> described,
            HashSet<string> outHeld)
        {
            if (type is IArrayTypeSymbol array)
            {
                CollectHeld(array.ElementType, described, outHeld);
                return;
            }

            if ((type is not INamedTypeSymbol named) || !Nameable(named)
                || described.Contains(named))
            {
                return;
            }

            foreach (ITypeSymbol argument in named.TypeArguments)
            {
                CollectHeld(argument, described, outHeld);
            }

            bool list = named.IsGenericType
                && (named.ConstructedFrom.ToDisplayString() == "System.Collections.Generic.List<T>");
            bool value = (named.TypeKind == TypeKind.Struct) && !named.IsRefLikeType
                && (named.SpecialType == SpecialType.None)
                && (named.ConstructedFrom.SpecialType != SpecialType.System_Nullable_T)
                && !named.GetMembers().Any(m => (m is IPropertySymbol { IsRequired: true })
                    || (m is IFieldSymbol { IsRequired: true }));
            if (value || list)
            {
                _ = outHeld.Add(named.ToDisplayString(Unannotated));
            }
        }

        static string ContainsReferences(string type) =>
            $"global::System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<{type}>()";

        // A type `new T()` can make: a struct, or a class that is not abstract and has a public
        // constructor taking nothing, with no required members.
        bool Makeable(INamedTypeSymbol type)
        {
            if (type.IsAbstract || type.IsStatic)
            {
                return false;
            }

            if (type.GetMembers().Any(m => (m is IPropertySymbol { IsRequired: true })
                || (m is IFieldSymbol { IsRequired: true })))
            {
                return false;
            }

            if (type.IsValueType)
            {
                return true;
            }

            return type.InstanceConstructors.Any(c => (c.Parameters.Length == 0)
                && (c.DeclaredAccessibility == Accessibility.Public) && !Flagged(c)
                && compilation.IsSymbolAccessibleWithin(c, compilation.Assembly));
        }

        string AttributesOf(IEnumerable<AttributeData> attributes)
        {
            List<string> made = [];
            foreach (AttributeData attribute in attributes)
            {
                string? construction = Construct(attribute);
                if (construction != null)
                {
                    made.Add(construction);
                }
            }

            return (made.Count == 0) ? NoAttributes : $"[{string.Join(", ", made)}]";
        }

        // The attribute as an expression that makes it: its constructor with its arguments, then
        // its named arguments. Null for one generated code cannot make (a generic or inaccessible
        // attribute, one whose class or constructor is obsolete or experimental, an argument
        // that did not bind), which the consumers then do not see, as they did not see its type.
        string? Construct(AttributeData attribute)
        {
            if ((attribute.AttributeClass is not INamedTypeSymbol type) || type.IsGenericType
                || !Nameable(type) || Flagged(type)
                || (attribute.AttributeConstructor is not IMethodSymbol constructor)
                || !compilation.IsSymbolAccessibleWithin(constructor, compilation.Assembly)
                || Flagged(constructor))
            {
                return null;
            }

            List<string> arguments = [];
            for (int i = 0; i < attribute.ConstructorArguments.Length; i++)
            {
                string? value = Literal(attribute.ConstructorArguments[i],
                    constructor.Parameters[i].Type);
                if (value == null)
                {
                    return null;
                }

                arguments.Add(value);
            }

            List<string> named = [];
            foreach (KeyValuePair<string, TypedConstant> argument in attribute.NamedArguments)
            {
                ISymbol? member = type.GetMembers(argument.Key).FirstOrDefault();
                ITypeSymbol? memberType = member switch
                {
                    IPropertySymbol property => property.Type,
                    IFieldSymbol field => field.Type,
                    _ => null,
                };
                string? value = (memberType == null) ? null : Literal(argument.Value, memberType);
                if (value == null)
                {
                    return null;
                }

                named.Add($"{argument.Key} = {value}");
            }

            string made = $"new {type.ToDisplayString(Qualified)}({string.Join(", ", arguments)})";
            return (named.Count == 0) ? made : $"{made} {{ {string.Join(", ", named)} }}";
        }

        // Each value cast to its own type, since the compiler writes a float as a double's
        // literal (0.5); a null takes its parameter's, so an overloaded constructor is not
        // ambiguous; an array is written element by element.
        string? Literal(TypedConstant constant, ITypeSymbol parameter)
        {
            if (constant.Kind == TypedConstantKind.Error)
            {
                return null;
            }

            if (constant.IsNull)
            {
                return $"({parameter.ToDisplayString(Qualified)})null";
            }

            if ((constant.Kind == TypedConstantKind.Array)
                && (constant.Type is IArrayTypeSymbol array))
            {
                List<string> elements = [];
                foreach (TypedConstant element in constant.Values)
                {
                    string? value = Literal(element, array.ElementType);
                    if (value == null)
                    {
                        return null;
                    }

                    elements.Add(value);
                }

                return $"new {array.ElementType.ToDisplayString(Qualified)}[] {{ "
                    + $"{string.Join(", ", elements)} }}";
            }

            ITypeSymbol own = constant.Type ?? parameter;
            return $"({own.ToDisplayString(Qualified)})({constant.ToCSharpString()})";
        }
    }

    private const string NoAttributes = "global::System.Array.Empty<global::System.Attribute>()";

    /// A type that carries an attribute marked [NeedsAccessors], or has a field (of any access) or
    /// a method that carries one.
    private static bool MarkedForAccessors(INamedTypeSymbol type) =>
        type.GetAttributes().Any(NeedsAccessors)
            || type.AllInterfaces.Any(i => i.GetAttributes().Any(a =>
                a.AttributeClass?.ToDisplayString() == NeedsAccessorsAttributeName))
            || type.GetMembers().Any(member => ((member is IFieldSymbol { IsStatic: false })
                || (member is IMethodSymbol { IsStatic: false, MethodKind: MethodKind.Ordinary }))
                && member.GetAttributes().Any(NeedsAccessors));

    /// The types a field of this type lets a walk reach: a struct or class itself (no special,
    /// System, delegate or interface type), or the element of an array, a List, or a generic
    /// struct holding its elements inline (an IInlineBuffer, Buffer8&lt;T&gt;).
    private static IEnumerable<INamedTypeSymbol> Held(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
        {
            foreach (INamedTypeSymbol element in Held(array.ElementType))
            {
                yield return element;
            }

            yield break;
        }

        if (type is not INamedTypeSymbol named)
        {
            yield break;
        }

        if (named.IsGenericType)
        {
            string generic = named.ConstructedFrom.ToDisplayString();
            if ((generic == "System.Collections.Generic.List<T>")
                || (named.IsValueType && named.AllInterfaces.Any(i =>
                    i.ConstructedFrom.ToDisplayString() == "Diligent.Core.IInlineBuffer<T>")))
            {
                foreach (INamedTypeSymbol element in Held(named.TypeArguments[0]))
                {
                    yield return element;
                }
            }

            yield break;
        }

        if (((named.TypeKind == TypeKind.Struct) && IsPlainStruct(named))
            || ((named.TypeKind == TypeKind.Class) && (named.SpecialType == SpecialType.None)
                && !(named.ContainingNamespace?.ToDisplayString() ?? string.Empty)
                    .StartsWith("System", System.StringComparison.Ordinal)))
        {
            yield return named;
        }
    }

    /// A type's instance fields marked [InspectorField], its own and inherited, of any access.
    private static IEnumerable<IFieldSymbol> InspectorFields(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? at = type;
            (at != null) && (at.SpecialType != SpecialType.System_Object)
                && (at.SpecialType != SpecialType.System_ValueType);
            at = at.BaseType)
        {
            foreach (IFieldSymbol field in at.GetMembers().OfType<IFieldSymbol>())
            {
                if (!field.IsStatic && !field.IsConst && !field.IsImplicitlyDeclared
                    && field.GetAttributes().Any(a =>
                        a.AttributeClass?.ToDisplayString() == InspectorFieldAttributeName))
                {
                    yield return field;
                }
            }
        }
    }

    /// A type's [InspectorProperty] getters (an instance method taking nothing and returning a
    /// value), each with the attribute's name and the setter it names (an instance method of the
    /// type taking the getter's type), when one is named and found.
    private static List<(IMethodSymbol Getter, string Name, IMethodSymbol? Setter, AttributeData Mark)>
        InspectorProperties(INamedTypeSymbol type)
    {
        List<(IMethodSymbol, string, IMethodSymbol?, AttributeData)> found = [];
        foreach (IMethodSymbol method in type.GetMembers().OfType<IMethodSymbol>())
        {
            AttributeData? mark = method.GetAttributes().FirstOrDefault(a =>
                a.AttributeClass?.ToDisplayString() == InspectorPropertyAttributeName);
            if ((mark == null) || method.IsStatic || (method.Parameters.Length != 0)
                || method.ReturnsVoid || method.IsGenericMethod
                || (method.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal))
                || (mark.ConstructorArguments.Length == 0)
                || (mark.ConstructorArguments[0].Value is not string name))
            {
                continue;
            }

            string setterName = ((mark.ConstructorArguments.Length > 1)
                && (mark.ConstructorArguments[1].Value is string named)) ? named : string.Empty;
            IMethodSymbol? setter = (setterName.Length == 0)
                ? null
                : type.GetMembers(setterName).OfType<IMethodSymbol>().FirstOrDefault(m =>
                    !m.IsStatic && (m.Parameters.Length == 1)
                    && SymbolEqualityComparer.Default.Equals(m.Parameters[0].Type, method.ReturnType)
                    && (m.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal));
            found.Add((method, name, setter, mark));
        }

        return found;
    }

    private static bool NeedsAccessors(AttributeData attribute) =>
        attribute.AttributeClass?.GetAttributes().Any(a =>
            a.AttributeClass?.ToDisplayString() == NeedsAccessorsAttributeName) == true;

    /// Obsolete or experimental: making it would warn, and warnings fail the build.
    private static bool Flagged(ISymbol symbol) =>
        symbol.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() is
            "System.ObsoleteAttribute" or "System.Diagnostics.CodeAnalysis.ExperimentalAttribute");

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
