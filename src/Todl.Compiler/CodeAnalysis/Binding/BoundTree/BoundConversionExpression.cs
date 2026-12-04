using Todl.Compiler.CodeAnalysis.Symbols;
using Todl.Compiler.CodeAnalysis.Syntax;

namespace Todl.Compiler.CodeAnalysis.Binding.BoundTree;

// Wrapping into System.Nullable<T> is the conversion currently produced by the Binder.
[BoundNode]
internal sealed class BoundConversionExpression : BoundExpression
{
    public BoundExpression Operand { get; internal init; }
    public ConversionKind ConversionKind { get; internal init; }

    public override bool Constant => Operand.Constant;

    public override BoundNode Accept(BoundTreeVisitor visitor) => visitor.VisitBoundConversionExpression(this);
}

public partial class Binder
{
    // Binds an expression against a known target type, applying identity or T -> T? wrapping.
    private BoundExpression BindExpressionWithTargetType(Expression expression, TypeSymbol targetType)
    {
        var bound = BindExpression(expression);

        return TryConvertImplicit(bound, targetType) ?? bound;
    }

    // Identity returns the expression itself; returns null when there is no applicable implicit conversion.
    // Numeric widening is deliberately not applied.
    private static BoundExpression TryConvertImplicit(BoundExpression expression, TypeSymbol targetType)
    {
        var conversion = Conversions.ClassifyImplicit(expression.ResultType, targetType);

        return conversion.Kind switch
        {
            ConversionKind.Identity => expression,
            ConversionKind.ImplicitNullable
                => BoundNodeFactory.CreateBoundConversionExpression(
                    syntaxNode: expression.SyntaxNode,
                    operand: expression,
                    conversionKind: conversion.Kind,
                    resultType: targetType),
            _ => null
        };
    }
}
