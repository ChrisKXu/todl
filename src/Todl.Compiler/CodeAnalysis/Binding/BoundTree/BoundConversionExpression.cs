using Todl.Compiler.CodeAnalysis.Symbols;
using Todl.Compiler.CodeAnalysis.Syntax;

namespace Todl.Compiler.CodeAnalysis.Binding.BoundTree;

// Wrapping into System.Nullable<T> and null -> T? are the conversions currently produced by the Binder.
[BoundNode]
internal sealed class BoundConversionExpression : BoundExpression
{
    public BoundExpression Operand { get; internal init; }
    public ConversionKind ConversionKind { get; internal init; }

    public override bool Constant
        => ConversionKind is ConversionKind.NullLiteral || Operand.Constant;

    public override BoundNode Accept(BoundTreeVisitor visitor) => visitor.VisitBoundConversionExpression(this);
}

public partial class Binder
{
    // Binds an expression against a known target type, applying identity/T -> T? wrapping/null -> T?.
    private BoundExpression BindExpressionWithTargetType(Expression expression, TypeSymbol targetType)
    {
        if (AsNullLiteral(expression) is { } nullLiteral)
        {
            return ConvertNullLiteral(CreateUntypedNullConstant(nullLiteral), targetType);
        }

        var bound = BindExpression(expression);

        return TryConvertImplicit(bound, targetType) ?? bound;
    }

    // Identity returns the expression itself; returns null when there is no applicable implicit conversion.
    // Numeric widening is deliberately not applied.
    private static BoundExpression TryConvertImplicit(BoundExpression expression, TypeSymbol targetType)
        => ApplyConversion(expression, Conversions.ClassifyImplicit(expression.ResultType, targetType), targetType);

    private static BoundExpression ApplyConversion(BoundExpression expression, Conversion conversion, TypeSymbol targetType)
    {
        return conversion.Kind switch
        {
            ConversionKind.Identity => expression,
            ConversionKind.ImplicitNullable or ConversionKind.NullLiteral
                => BoundNodeFactory.CreateBoundConversionExpression(
                    syntaxNode: expression.SyntaxNode,
                    operand: expression,
                    conversionKind: conversion.Kind,
                    resultType: targetType),
            _ => null
        };
    }
}
