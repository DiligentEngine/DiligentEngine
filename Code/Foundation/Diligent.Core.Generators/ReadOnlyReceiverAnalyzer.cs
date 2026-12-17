using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Diligent.Core.Generators;

/// Refuses a struct's writing method called through a reference that is for reading.
///
/// What a component manager's Get returns and its ForEach hands over are structs to read. The
/// compiler refuses a field assigned through one, and says nothing of a method that writes: it
/// calls the method on a temporary copy, so `agents.Get(entity).Stop()` compiles, runs, and stops
/// nothing. What tells the two kinds of method apart is `readonly` on the method, which the
/// compiler holds to its word, so a method without it is taken to write.
///
/// Read here are what a method or a property returns by `ref readonly`, a local declared from
/// one, and an `in` parameter, with any field of them. A property read through one is left alone:
/// its getter run on a copy answers the same.
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ReadOnlyReceiverAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor WritesCopy = new DiagnosticDescriptor(
        "DLG1002",
        "A method that may write is called on a read-only reference",
        "'{0}' may write to its '{1}', but '{2}' gives it to read, so the call changes a "
            + "temporary copy. Reach it to write (a component manager's Edit or ForEachEdit), or "
            + "mark '{0}' readonly if it only reads.",
        "Diligent.Correctness",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(WritesCopy);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(Check, OperationKind.Invocation);
    }

    private static void Check(OperationAnalysisContext context)
    {
        IInvocationOperation call = (IInvocationOperation)context.Operation;
        IMethodSymbol method = call.TargetMethod;

        // What a struct inherits from object and does not override is declared on a class, and
        // writes nothing.
        if ((call.Instance is null) || method.IsReadOnly
            || (method.ContainingType is not { TypeKind: TypeKind.Struct } owner))
        {
            return;
        }

        ISymbol? source = ReadOnlySource(call.Instance, context);
        if (source is not null)
        {
            context.ReportDiagnostic(Diagnostic.Create(WritesCopy, call.Syntax.GetLocation(),
                method.Name, owner.Name, source.Name));
        }
    }

    /// What gave the read-only reference this is, or is a field of, or null when it is not one.
    private static ISymbol? ReadOnlySource(IOperation receiver,
        OperationAnalysisContext context)
    {
        IOperation? walk = receiver;
        while (walk is IFieldReferenceOperation { Field.ContainingType.IsValueType: true } field)
        {
            walk = field.Instance;
        }

        return walk switch
        {
            IParameterReferenceOperation
            {
                Parameter: { RefKind: RefKind.In or RefKind.RefReadOnlyParameter } parameter,
            } => parameter,
            ILocalReferenceOperation { Local.RefKind: RefKind.RefReadOnly } local =>
                SourceOf(local, context),
            _ => Returned(walk),
        };
    }

    /// The method or property that returned this by `ref readonly`.
    private static ISymbol? Returned(IOperation? value) => value switch
    {
        IInvocationOperation { TargetMethod: { ReturnsByRefReadonly: true } method } => method,
        IPropertyReferenceOperation { Property: { ReturnsByRefReadonly: true } property } =>
            property,
        _ => null,
    };

    /// What a `ref readonly` local was declared from.
    private static ISymbol? SourceOf(ILocalReferenceOperation local,
        OperationAnalysisContext context)
    {
        SyntaxNode? declared = local.Local.DeclaringSyntaxReferences.FirstOrDefault()
            ?.GetSyntax(context.CancellationToken);
        if ((declared is null)
            || (local.SemanticModel?.GetOperation(declared, context.CancellationToken)
                is not IVariableDeclaratorOperation declarator))
        {
            return null;
        }

        return Returned(declarator.GetVariableInitializer()?.Value);
    }
}
