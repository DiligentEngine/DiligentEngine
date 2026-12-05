using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Diligent.Core.Generators;

/// Emits the Serialize body a [Serialized] type's fields describe, which is what Beef's comptime
/// attribute did.
///
/// What it emits is settled by the Beef's emission and by the tests that read the result: the
/// fields in declaration order, base chain first, each under its own camelCase key, the version
/// envelope when the type declares a version, and the legacy-reader paths for a field that was
/// appended, retired or renamed at a version.
///
/// WHAT THE GENERATOR CANNOT DO that comptime could: add a member to a type that is not
/// `partial`, and add an interface to a type it does not declare a part of. Both are reported
/// rather than worked around.
[Generator(LanguageNames.CSharp)]
public sealed class SerializeGenerator : IIncrementalGenerator
{
    private const string SerializedAttribute = "Diligent.Core.Serialization.SerializedAttribute";
    private const string NotSerializedAttribute =
        "Diligent.Core.Serialization.NotSerializedAttribute";
    private const string AppendedAttribute = "Diligent.Core.Serialization.AppendedAttribute";
    private const string RetiredAttribute = "Diligent.Core.Serialization.RetiredAttribute";
    private const string RenamedAttribute = "Diligent.Core.Serialization.RenamedAttribute";
    private const string SerializableInterface = "Diligent.Core.Serialization.ISerializable";
    private const string SerializerInterface = "Diligent.Core.Serialization.ISerializer";

    private const string Serializing = "global::Diligent.Core.Serialization.Serializing";
    private const string Payload = "global::Diligent.Core.Serialization.VersionedPayload";
    private const string Mode = "global::Diligent.Core.Serialization.SerializeMode";

    private static readonly DiagnosticDescriptor MustBePartial = new DiagnosticDescriptor(
        "DLG0001",
        "A serialized type must be partial",
        "'{0}' carries [Serialized] but is not declared partial, so there is no part for the "
            + "generated Serialize body to go in",
        "Diligent.Serialization",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor UnreachableField = new DiagnosticDescriptor(
        "DLG0002",
        "A base's private field cannot be serialized",
        "'{0}' is private to '{1}', so the generated body in '{2}' cannot name it and would "
            + "silently leave it out of the stored shape. Make it protected or internal, or mark "
            + "it [NotSerialized].",
        "Diligent.Serialization",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor PropertyIsNotStored = new DiagnosticDescriptor(
        "DLG0003",
        "An auto-property on a serialized type is not stored",
        "'{0}' is an auto-property on '{1}', and a generated body walks FIELDS, so its value is "
            + "not stored. Make it a field, or mark it [NotSerialized] to say it was meant to be "
            + "left out.",
        "Diligent.Serialization",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<SerializedType?> types = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                SerializedAttribute,
                static (node, _) => node is TypeDeclarationSyntax,
                static (ctx, _) => Describe(ctx));

        context.RegisterSourceOutput(types, static (spc, model) => Emit(spc, model));
    }

    /// FNV-1a over the type's qualified name, which must stay the same function as
    /// `TypeId.Of`: the two are checked against each other by a test, because a disagreement
    /// would not break a build, it would orphan every asset already written.
    private static ulong TypeIdOf(string qualifiedName)
    {
        ulong hash = 0xCBF29CE484222325UL;
        foreach (char c in qualifiedName)
        {
            hash ^= (byte)c;
            unchecked
            {
                hash *= 0x100000001B3UL;
            }
        }

        return hash;
    }

    /// The key a field is stored under: its name with the first letter lowercased.
    ///
    /// The stored form is camelCase because that is what the ENGINE'S FORMAT is, and a
    /// hand-written Serialize body has always written it that way. Only the first letter, so an
    /// inner capital survives: "BaseColor" stores as "baseColor".
    private static string WireKey(string name)
    {
        if (name.Length == 0)
        {
            return name;
        }

        return char.ToLowerInvariant(name[0]) + name.Substring(1);
    }

    private static SerializedType? Describe(GeneratorAttributeSyntaxContext context)
    {
        if (context.TargetSymbol is not INamedTypeSymbol type)
        {
            return null;
        }

        AttributeData attribute = context.Attributes[0];
        uint dataVersion = ArgumentAt<uint>(attribute, 0, 0u);
        bool afterRead = ArgumentAt<bool>(attribute, 1, false);
        uint minReadVersion = ArgumentAt<uint>(attribute, 2, 0u);

        bool partial = context.TargetNode is TypeDeclarationSyntax declaration
            && declaration.Modifiers.Any(m => m.ValueText == "partial");

        INamedTypeSymbol? serializable = context.SemanticModel.Compilation
            .GetTypeByMetadataName(SerializableInterface);

        ImmutableArray<SerializedField>.Builder fields =
            ImmutableArray.CreateBuilder<SerializedField>();
        ImmutableArray<PropertyReport>.Builder properties =
            ImmutableArray.CreateBuilder<PropertyReport>();
        List<string> stored = [];
        ImmutableArray<UnreachableFieldReport>.Builder unreachable =
            ImmutableArray.CreateBuilder<UnreachableFieldReport>();

        // Base first, then this type. An inherited field is part of what this object IS, so
        // leaving it out writes an object that cannot be reconstructed: the base state simply
        // vanishes, and a binary read is positional, so it vanishes SILENTLY.
        //
        // The whole chain is walked here rather than delegating to the base's own Serialize, so
        // the object gets ONE version envelope and one key order.
        List<INamedTypeSymbol> chain = [];
        for (INamedTypeSymbol? walk = type; walk is not null; walk = walk.BaseType)
        {
            if (walk.SpecialType == SpecialType.System_Object)
            {
                break;
            }

            chain.Add(walk);
        }

        bool hidesBase = false;
        for (int i = 1; i < chain.Count; i++)
        {
            if (HasAttribute(chain[i], SerializedAttribute))
            {
                hidesBase = true;
                break;
            }
        }

        for (int i = chain.Count - 1; i >= 0; i--)
        {
            INamedTypeSymbol declaring = chain[i];
            bool isSelf = i == 0;
            foreach (ISymbol member in declaring.GetMembers())
            {
                if (member is not IFieldSymbol field
                    || field.IsStatic
                    || field.IsConst
                    || field.IsImplicitlyDeclared)
                {
                    continue;
                }

                // Deliberately left out: state that is not part of what the object IS, or bulk
                // that travels beside the envelope rather than inside it.
                if (HasAttribute(field, NotSerializedAttribute))
                {
                    continue;
                }

                // A base's private field is nameable by nothing below it. The Beef's walk had no
                // access rule and would have emitted a name that does not compile; saying so is
                // better than either that or a silent hole in the stored shape.
                if (!isSelf && field.DeclaredAccessibility == Accessibility.Private)
                {
                    unreachable.Add(new UnreachableFieldReport(
                        field.Name, declaring.Name, type.Name, field.Locations.FirstOrDefault()));
                    continue;
                }

                stored.Add(field.Name);
                fields.Add(new SerializedField(
                    field.Name,
                    WireKey(field.Name),
                    MoveOf(field.Type, serializable, context.SemanticModel.Compilation),
                    LegacyOf(field)));
            }
        }

        // A C# habit the Beef never had to warn about: data declared as an auto-property. The
        // generator walks fields, so such a property is silently not stored, which is exactly the
        // class of quiet format bug the rest of this design goes out of its way to prevent.
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            foreach (ISymbol member in chain[i].GetMembers())
            {
                if (member is not IPropertySymbol property
                    || property.IsStatic
                    || property.IsImplicitlyDeclared
                    || HasAttribute(property, NotSerializedAttribute))
                {
                    continue;
                }

                // An auto-property has a backing field the compiler declared; a computed one has
                // none, and a computed property is ordinary on a serialized type.
                bool isAuto = chain[i].GetMembers()
                    .OfType<IFieldSymbol>()
                    .Any(f => f.IsImplicitlyDeclared
                        && SymbolEqualityComparer.Default.Equals(
                            f.AssociatedSymbol, property));
                if (isAuto)
                {
                    properties.Add(new PropertyReport(
                        property.Name,
                        chain[i].Name,
                        property.Locations.FirstOrDefault()));
                }
            }
        }

        return new SerializedType(
            type.ContainingNamespace.IsGlobalNamespace
                ? null
                : type.ContainingNamespace.ToDisplayString(),
            EnclosingDeclarations(type),
            DeclarationOf(type),
            type.Name,
            type.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
            TypeIdOf(QualifiedName(type)),
            dataVersion,
            afterRead,
            minReadVersion,
            hidesBase,
            partial,
            type.Locations.FirstOrDefault(),
            fields.ToImmutable(),
            unreachable.ToImmutable(),
            properties.ToImmutable());
    }

    private static string QualifiedName(INamedTypeSymbol type)
    {
        // The Beef's GetFullName: the namespace, then the nesting, then the name, with dots. This
        // is what the stored type id is hashed from, so its spelling IS the format.
        StringBuilder text = new StringBuilder();
        if (!type.ContainingNamespace.IsGlobalNamespace)
        {
            _ = text.Append(type.ContainingNamespace.ToDisplayString()).Append('.');
        }

        List<string> nesting = [];
        for (INamedTypeSymbol? walk = type; walk is not null; walk = walk.ContainingType)
        {
            nesting.Add(walk.Name);
        }

        nesting.Reverse();
        _ = text.Append(string.Join(".", nesting));
        return text.ToString();
    }

    private static ImmutableArray<string> EnclosingDeclarations(INamedTypeSymbol type)
    {
        ImmutableArray<string>.Builder outer = ImmutableArray.CreateBuilder<string>();
        for (INamedTypeSymbol? walk = type.ContainingType; walk is not null;
            walk = walk.ContainingType)
        {
            outer.Add(DeclarationOf(walk));
        }

        outer.Reverse();
        return outer.ToImmutable();
    }

    private static string DeclarationOf(INamedTypeSymbol type)
    {
        string kind = type.TypeKind == TypeKind.Struct ? "struct" : "class";
        return $"partial {kind} {type.Name}";
    }

    /// Whether a field's type will have ISerializable when the compilation is whole.
    ///
    /// Asking the type alone is NOT enough, and this is the one place a generator differs from
    /// comptime in a way that bites: a type in this same compilation gets its interface from this
    /// generator, and a generator cannot see what another pass adds, so a sibling type carrying
    /// [Serialized] does not implement the interface yet. The attribute is what says it will.
    private static bool WillBeSerializable(ITypeSymbol type, INamedTypeSymbol? serializable) =>
        (serializable is not null && Implements(type, serializable))
            || HasAttribute(type, SerializedAttribute);

    private static FieldMove MoveOf(
        ITypeSymbol fieldType, INamedTypeSymbol? serializable, Compilation compilation)
    {
        // A field that IS serializable goes through the interface overloads, which take a value
        // type by reference so that reading does not read into a box.
        if (WillBeSerializable(fieldType, serializable))
        {
            return fieldType.IsValueType ? FieldMove.SerializableValue : FieldMove.SerializableObject;
        }

        // A type that knows how to describe ITSELF does, without implementing the interface. That
        // is the escape hatch for anything the dispatcher cannot know about: a resource reference
        // stores only its identity, and Core cannot be told what a resource is.
        if (HasSelfSerialize(fieldType))
        {
            return FieldMove.SelfSerialize;
        }

        // A list is count prefixed and walks its elements through the dispatcher. Which of the
        // list overloads applies is the ELEMENT's question, where Beef left it to one name and
        // its own overload resolution.
        if (fieldType is INamedTypeSymbol named
            && named.ConstructedFrom?.ToDisplayString() == "System.Collections.Generic.List<T>"
            && named.TypeArguments.Length == 1)
        {
            ITypeSymbol element = named.TypeArguments[0];
            if (element.SpecialType == SpecialType.System_String)
            {
                return FieldMove.StringList;
            }

            if (!element.IsValueType && WillBeSerializable(element, serializable))
            {
                return FieldMove.ObjectList;
            }

            return FieldMove.ValueList;
        }

        if (fieldType.SpecialType == SpecialType.System_String)
        {
            return FieldMove.Text;
        }

        return fieldType.IsValueType ? FieldMove.Value : FieldMove.Object;
    }

    private static bool Implements(ITypeSymbol type, INamedTypeSymbol @interface) =>
        type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, @interface));

    /// Whether a type carries its own Serialize, taking just the serializer.
    private static bool HasSelfSerialize(ITypeSymbol type)
    {
        foreach (ISymbol member in type.GetMembers("Serialize"))
        {
            if (member is IMethodSymbol method
                && !method.IsStatic
                && method.Parameters.Length == 1
                && method.Parameters[0].Type.ToDisplayString() == SerializerInterface)
            {
                return true;
            }
        }

        return false;
    }

    private static LegacyRule LegacyOf(IFieldSymbol field)
    {
        AttributeData? retired = AttributeOf(field, RetiredAttribute);
        if (retired is not null)
        {
            return new LegacyRule(
                LegacyKind.Retired, ArgumentAt<uint>(retired, 0, 0u), StringArgumentAt(retired, 1));
        }

        AttributeData? renamed = AttributeOf(field, RenamedAttribute);
        if (renamed is not null)
        {
            return new LegacyRule(
                LegacyKind.Renamed,
                ArgumentAt<uint>(renamed, 0, 0u),
                StringArgumentAt(renamed, 1));
        }

        AttributeData? appended = AttributeOf(field, AppendedAttribute);
        if (appended is not null)
        {
            uint since = ArgumentAt<uint>(appended, 0, 0u);
            return new LegacyRule(
                since > 0 ? LegacyKind.AppendedAtVersion : LegacyKind.Appended, since, null);
        }

        return new LegacyRule(LegacyKind.None, 0, null);
    }

    private static bool HasAttribute(ISymbol symbol, string metadataName) =>
        AttributeOf(symbol, metadataName) is not null;

    private static AttributeData? AttributeOf(ISymbol symbol, string metadataName)
    {
        foreach (AttributeData attribute in symbol.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() == metadataName)
            {
                return attribute;
            }
        }

        return null;
    }

    private static string? StringArgumentAt(AttributeData attribute, int index)
    {
        if (index < attribute.ConstructorArguments.Length)
        {
            return attribute.ConstructorArguments[index].Value as string;
        }

        return null;
    }

    private static T ArgumentAt<T>(AttributeData attribute, int index, T fallback)
    {
        if (index < attribute.ConstructorArguments.Length
            && attribute.ConstructorArguments[index].Value is T value)
        {
            return value;
        }

        return fallback;
    }

    private static void Emit(SourceProductionContext context, SerializedType? model)
    {
        if (model is null)
        {
            return;
        }

        foreach (UnreachableFieldReport report in model.Unreachable)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                UnreachableField,
                report.Location,
                report.Field,
                report.DeclaringType,
                report.SerializedType));
        }

        foreach (PropertyReport property in model.Properties)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                PropertyIsNotStored,
                property.Location,
                property.Property,
                property.DeclaringType));
        }

        if (!model.IsPartial)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                MustBePartial, model.Location, model.DisplayName));
            return;
        }

        StringBuilder text = new StringBuilder();
        _ = text.AppendLine("// <auto-generated/>");
        _ = text.AppendLine("#nullable enable");
        _ = text.AppendLine();

        int indent = 0;
        if (model.Namespace is not null)
        {
            _ = text.Append("namespace ").AppendLine(model.Namespace);
            _ = text.AppendLine("{");
            indent++;
        }

        foreach (string enclosing in model.Enclosing)
        {
            Line(text, indent, enclosing);
            Line(text, indent, "{");
            indent++;
        }

        Line(text, indent, $"{model.Declaration} : global::{SerializableInterface}");
        Line(text, indent, "{");
        indent++;

        string hides = model.HidesBase ? "new " : string.Empty;
        Line(
            text,
            indent,
            $"public {hides}const ulong StableTypeId = 0x{model.TypeId:X16}UL;");
        Line(text, indent, $"public {hides}const uint DataVersion = {model.DataVersion};");
        _ = text.AppendLine();

        // An EXPLICIT interface implementation, as the Beef emitted. Two reasons, and the
        // second is the one that forces it: a type whose base also carries [Serialized] would
        // otherwise declare a public Serialize that hides the base's, and a derived body is not
        // a replacement for the base's but the whole chain's. Through the interface, the most
        // derived implementation is the one that runs, which is what a stored object wants. The
        // cost is that a direct call cannot reach it, which is why a serializable FIELD moves
        // through the free function rather than by naming the method.
        Line(
            text,
            indent,
            $"void global::{SerializableInterface}.Serialize(global::{SerializerInterface} ar)");
        Line(text, indent, "{");
        indent++;

        if (model.DataVersion > 0)
        {
            Line(
                text,
                indent,
                $"{Payload}.Begin(ar, StableTypeId, DataVersion, {model.MinReadVersion});");
            Line(text, indent, "if (!ar.IsPayloadOk)");
            Line(text, indent, "{");
            Line(text, indent + 1, $"{Payload}.End(ar);");
            Line(text, indent + 1, "return;");
            Line(text, indent, "}");
            _ = text.AppendLine();
        }

        Line(text, indent, "ar.BeginObject();");

        foreach (SerializedField field in model.Fields)
        {
            EmitField(text, indent, field);
        }

        Line(text, indent, "ar.EndObject();");

        // The version read, taken while the payload's scope is still open.
        if (model.AfterRead)
        {
            Line(
                text,
                indent,
                model.DataVersion > 0 ? "uint readVersion = ar.Version;" : "uint readVersion = 0;");
        }

        if (model.DataVersion > 0)
        {
            Line(text, indent, $"{Payload}.End(ar);");
        }

        if (model.AfterRead)
        {
            Line(text, indent, $"if (ar.Mode == {Mode}.Read)");
            Line(text, indent, "{");
            Line(text, indent + 1, "AfterRead(readVersion);");
            Line(text, indent, "}");
        }

        indent--;
        Line(text, indent, "}");
        indent--;
        Line(text, indent, "}");

        foreach (string _ in model.Enclosing)
        {
            indent--;
            Line(text, indent, "}");
        }

        if (model.Namespace is not null)
        {
            _ = text.AppendLine("}");
        }

        context.AddSource($"{model.FileHint}.Serialize.g.cs", text.ToString());
    }

    private static void EmitField(StringBuilder text, int indent, SerializedField field)
    {
        string move = field.Move switch
        {
            FieldMove.SerializableValue => $"{Serializing}.Serialize(ar, ref {field.Name});",
            FieldMove.SerializableObject => $"{Serializing}.Serialize(ar, {field.Name});",
            FieldMove.SelfSerialize => $"{field.Name}.Serialize(ar);",
            FieldMove.ValueList => $"{Serializing}.SerializeList(ar, {field.Name});",
            FieldMove.StringList => $"{Serializing}.SerializeList(ar, {field.Name});",
            FieldMove.ObjectList => $"{Serializing}.SerializeObjectList(ar, {field.Name});",
            FieldMove.Text => $"{Serializing}.Serialize(ar, ref {field.Name});",
            FieldMove.Value => $"{Serializing}.SerializeValue(ar, ref {field.Name});",
            _ => $"{Serializing}.Serialize(ar, {field.Name});",
        };

        switch (field.Legacy.Kind)
        {
            // Retired: read from data stored before the version that dropped it, never written.
            case LegacyKind.Retired:
            {
                string storedKey = field.Legacy.Key ?? field.Key;
                Line(
                    text,
                    indent,
                    $"if (ar.Mode == {Mode}.Read && ar.Version < {field.Legacy.Version} "
                        + $"&& ar.HasKey(\"{storedKey}\"))");
                Line(text, indent, "{");
                Line(text, indent + 1, $"ar.Key(\"{storedKey}\");");
                Line(text, indent + 1, move);
                Line(text, indent, "}");
                return;
            }

            // Renamed: data stored before the version that renamed it carries it under its former
            // key. Only a keyed payload has that key; a positional one reads in place.
            case LegacyKind.Renamed:
            {
                string former = field.Legacy.Key ?? field.Key;
                Line(
                    text,
                    indent,
                    $"ar.Key(ar.Mode == {Mode}.Read && ar.Version < {field.Legacy.Version} "
                        + $"&& ar.HasKey(\"{former}\") ? \"{former}\" : \"{field.Key}\");");
                Line(text, indent, move);
                return;
            }

            // Appended at a version: read only from data stored at it or later, which a
            // positional payload can be told as well as a keyed one.
            case LegacyKind.AppendedAtVersion:
            {
                Line(
                    text,
                    indent,
                    $"if (ar.Mode != {Mode}.Read || ar.Version >= {field.Legacy.Version})");
                Line(text, indent, "{");
                Line(text, indent + 1, $"ar.Key(\"{field.Key}\");");
                Line(text, indent + 1, move);
                Line(text, indent, "}");
                return;
            }

            // Appended: a keyed payload from before the field has no key for it, and the field
            // keeps its default rather than failing the whole read.
            case LegacyKind.Appended:
            {
                Line(
                    text,
                    indent,
                    $"if (ar.Mode != {Mode}.Read || ar.HasKey(\"{field.Key}\"))");
                Line(text, indent, "{");
                Line(text, indent + 1, $"ar.Key(\"{field.Key}\");");
                Line(text, indent + 1, move);
                Line(text, indent, "}");
                return;
            }

            default:
            {
                Line(text, indent, $"ar.Key(\"{field.Key}\");");
                Line(text, indent, move);
                return;
            }
        }
    }

    private static void Line(StringBuilder text, int indent, string line) =>
        text.Append(' ', indent * 4).AppendLine(line);

    private enum FieldMove
    {
        Value,
        Object,
        Text,
        SelfSerialize,
        SerializableValue,
        SerializableObject,
        ValueList,
        StringList,
        ObjectList,
    }

    private enum LegacyKind
    {
        None,
        Appended,
        AppendedAtVersion,
        Retired,
        Renamed,
    }

    private sealed record LegacyRule(LegacyKind Kind, uint Version, string? Key);

    private sealed record SerializedField(
        string Name, string Key, FieldMove Move, LegacyRule Legacy);

    private sealed record PropertyReport(
        string Property, string DeclaringType, Location? Location);

    private sealed record UnreachableFieldReport(
        string Field, string DeclaringType, string SerializedType, Location? Location);

    private sealed record SerializedType(
        string? Namespace,
        ImmutableArray<string> Enclosing,
        string Declaration,
        string Name,
        string DisplayName,
        ulong TypeId,
        uint DataVersion,
        bool AfterRead,
        uint MinReadVersion,
        bool HidesBase,
        bool IsPartial,
        Location? Location,
        ImmutableArray<SerializedField> Fields,
        ImmutableArray<UnreachableFieldReport> Unreachable,
        ImmutableArray<PropertyReport> Properties)
    {
        /// A file name a nested type cannot collide on. The display name already carries the
        /// namespace, so it is the whole of it with the dots flattened.
        public string FileHint => DisplayName.Replace('.', '_');
    }
}
