using HotChocolate.Language;
using HotChocolate.Resolvers;

namespace GraphQlGateway.GraphQL;

public static class FieldSelectionHelper
{
    /// <summary>
    /// Extracts top-level scalar field names selected in the current GraphQL selection set
    /// so downstream gRPC calls can project only requested fields when appropriate.
    /// </summary>
    public static IReadOnlyList<string> ExtractSelectedScalarFields(
        IResolverContext context,
        params string[] requiredIdentityFields)
    {
        var selected = new HashSet<string>(requiredIdentityFields, StringComparer.OrdinalIgnoreCase);

        if (context.Selection.SyntaxNode.SelectionSet is { Selections.Count: > 0 } selectionSet)
        {
            CollectFieldNames(selectionSet, context.Operation.Document, selected);
        }

        return selected.ToList();
    }

    private static void CollectFieldNames(
        SelectionSetNode selectionSet,
        DocumentNode document,
        HashSet<string> target)
    {
        foreach (var node in selectionSet.Selections)
        {
            switch (node)
            {
                case FieldNode fieldNode when fieldNode.SelectionSet is null:
                    target.Add(fieldNode.Name.Value);
                    break;
                case InlineFragmentNode inlineFragment:
                    CollectFieldNames(inlineFragment.SelectionSet, document, target);
                    break;
                case FragmentSpreadNode spread:
                    var fragment = document.Definitions
                        .OfType<FragmentDefinitionNode>()
                        .FirstOrDefault(f => f.Name.Value == spread.Name.Value);
                    if (fragment is not null)
                    {
                        CollectFieldNames(fragment.SelectionSet, document, target);
                    }
                    break;
            }
        }
    }
}
