using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Diligent.Core.Generators;

/// Silences what the compiler and the analyzers say of a [BehaviorProperty] field because they
/// cannot see the engine write it: that it is never assigned, never used, or could be readonly,
/// which is the one thing it must not be.
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BehaviorPropertySuppressor : DiagnosticSuppressor
{
    private const string AttributeName = "Diligent.Behavior.BehaviorPropertyAttribute";

    private static readonly ImmutableArray<SuppressionDescriptor> Suppressed =
        new[] { "CS0649", "CS0169", "CS0414", "IDE0044", "IDE0051", "IDE0052" }
            .Select(id => new SuppressionDescriptor("DLGS" + id, id,
                "The engine writes a behaviour property's field with the author's value."))
            .ToImmutableArray();

    public override ImmutableArray<SuppressionDescriptor> SupportedSuppressions => Suppressed;

    public override void ReportSuppressions(SuppressionAnalysisContext context)
    {
        foreach (Diagnostic diagnostic in context.ReportedDiagnostics)
        {
            SyntaxTree? tree = diagnostic.Location.SourceTree;
            if (tree == null)
            {
                continue;
            }

            SyntaxNode? node = tree.GetRoot(context.CancellationToken)
                .FindNode(diagnostic.Location.SourceSpan);
            SemanticModel model = context.GetSemanticModel(tree);
            ISymbol? field = null;
            for (; (node != null) && (field == null); node = node.Parent)
            {
                field = model.GetDeclaredSymbol(node, context.CancellationToken);
            }

            if ((field is IFieldSymbol) && field.GetAttributes().Any(a =>
                a.AttributeClass?.ToDisplayString() == AttributeName))
            {
                context.ReportSuppression(Suppression.Create(
                    Suppressed.First(s => s.SuppressedDiagnosticId == diagnostic.Id), diagnostic));
            }
        }
    }
}
