using System;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Todl.Compiler.CodeAnalysis.Symbols;
using Todl.Compiler.CodeAnalysis.Syntax;
using Todl.Compiler.Diagnostics;

namespace Todl.Compiler.CodeAnalysis.Binding.BoundTree;

[BoundNode]
internal sealed class BoundObjectCreationExpression : BoundExpression
{
    public ConstructorInfo ConstructorInfo { get; internal init; }
    public ImmutableArray<BoundExpression> BoundArguments { get; internal init; }

    public override BoundNode Accept(BoundTreeVisitor visitor) => visitor.VisitBoundObjectCreationExpression(this);
}

// This is not emittable, just to place a node in the bound tree to indicate this is an error
[BoundNode]
internal sealed class BoundInvalidObjectCreationExpression : BoundExpression
{
    public ImmutableArray<BoundExpression> BoundArguments { get; internal init; }

    public override BoundNode Accept(BoundTreeVisitor visitor) => visitor.VisitBoundInvalidObjectCreationExpression(this);
}

public partial class Binder
{
    private BoundExpression BindNewExpression(NewExpression newExpression)
    {
        var boundTypeExpression = BindTypeExpression(newExpression.TypeExpression);
        var targetType = boundTypeExpression.ResultType;

        // Type unresolved or invalid (already reported); still bind args, then bail out.
        if (targetType is null)
        {
            var invalidBoundArguments = newExpression.Arguments.Items
                .Select(a => BindExpression(a.Expression))
                .ToImmutableArray();

            return BoundNodeFactory.CreateBoundInvalidObjectCreationExpression(
                syntaxNode: newExpression,
                boundArguments: invalidBoundArguments);
        }

        // Treating no arguments as the same way of positional arguments
        if (newExpression.Arguments.Items.IsEmpty || !newExpression.Arguments.Items[0].IsNamedArgument)
        {
            return BindNewExpressionWithPositionalArgumentsInternal(
                targetType: targetType,
                newExpression: newExpression);
        }

        return BindNewExpressionWithNamedArgumentsInternal(
            targetType: targetType,
            newExpression: newExpression);
    }

    private BoundExpression BindNewExpressionWithPositionalArgumentsInternal(
        TypeSymbol targetType,
        NewExpression newExpression)
    {
        Debug.Assert(targetType.IsNative);

        var clrType = (targetType as ClrTypeSymbol).ClrType;
        var boundArguments = newExpression.Arguments.Items.Select(a => BindExpression(a.Expression)).ToImmutableArray();

        if (boundArguments.Any(a => a.ResultType is null))
        {
            return BoundNodeFactory.CreateBoundInvalidObjectCreationExpression(
                syntaxNode: newExpression,
                boundArguments: boundArguments);
        }

        var argumentTypes = boundArguments.Select(b => (b.ResultType as ClrTypeSymbol).ClrType).ToArray();

        var constructorInfo = clrType.GetConstructor(argumentTypes);

        if (constructorInfo is null)
        {
            ReportNoMatchingConstructorCandidate(newExpression);

            return BoundNodeFactory.CreateBoundInvalidObjectCreationExpression(
                syntaxNode: newExpression,
                boundArguments: boundArguments);
        }

        return new BoundObjectCreationExpression()
        {
            SyntaxNode = newExpression,
            ConstructorInfo = constructorInfo,
            BoundArguments = boundArguments,
            ResultType = ClrTypeCache.Resolve(constructorInfo.DeclaringType),
        };
    }

    private BoundExpression BindNewExpressionWithNamedArgumentsInternal(
        TypeSymbol targetType,
        NewExpression newExpression)
    {
        Debug.Assert(targetType.IsNative);

        var clrType = (targetType as ClrTypeSymbol).ClrType;
        var arguments = newExpression.Arguments;
        var candidates = clrType.GetConstructors()
            .Where(c => c.IsPublic && c.GetParameters().Length == arguments.Items.Length);
        var argumentsDictionary = arguments.Items.ToDictionary(
            keySelector: a => a.Identifier.Value.Text.ToString(),
            elementSelector: a => BindExpression(a.Expression));

        if (argumentsDictionary.Values.Any(a => a.ResultType is null))
        {
            return BoundNodeFactory.CreateBoundInvalidObjectCreationExpression(
                syntaxNode: newExpression,
                boundArguments: argumentsDictionary.Values.ToImmutableArray());
        }

        var nameAndTypes = argumentsDictionary.Select(a => new Tuple<string, Type>(a.Key, ((ClrTypeSymbol)a.Value.ResultType).ClrType)).ToHashSet();

        var constructorInfo = candidates.FirstOrDefault(c =>
        {
            var parameters = c.GetParameters().Select(p => new Tuple<string, Type>(p.Name, p.ParameterType));
            return nameAndTypes.SetEquals(parameters);
        });

        if (constructorInfo is null)
        {
            ReportNoMatchingConstructorCandidate(newExpression);

            return BoundNodeFactory.CreateBoundInvalidObjectCreationExpression(
                syntaxNode: newExpression,
                boundArguments: argumentsDictionary.Values.ToImmutableArray());
        }

        var boundArguments = constructorInfo.GetParameters().OrderBy(p => p.Position).Select(p => argumentsDictionary[p.Name]).ToList();

        return new BoundObjectCreationExpression()
        {
            SyntaxNode = newExpression,
            ConstructorInfo = constructorInfo,
            BoundArguments = boundArguments.ToImmutableArray(),
            ResultType = ClrTypeCache.Resolve(constructorInfo.DeclaringType),
        };
    }

    private void ReportNoMatchingConstructorCandidate(
        NewExpression newExpression)
    {
        ReportDiagnostic(
            new Diagnostic()
            {
                Message = $"No matching constructor {newExpression.TypeExpression.GetText()} found.",
                Level = DiagnosticLevel.Error,
                TextLocation = newExpression.TypeExpression.GetTextLocation(),
                ErrorCode = ErrorCode.NoMatchingCandidate
            });
    }
}
