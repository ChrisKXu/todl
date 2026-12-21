using Todl.Compiler.CodeAnalysis.Symbols;
using Todl.Compiler.CodeAnalysis.Syntax;

namespace Todl.Compiler.CodeAnalysis.Binding.BoundTree;

// Wrapping into System.Nullable<T> is the conversion currently produced by the Binder; null -> T? folds straight to a constant.
[BoundNode]
internal sealed class BoundConversionExpression : BoundExpression
{
    public BoundExpression Operand { get; internal init; }
    public ConversionKind ConversionKind { get; internal init; }

    public override bool Constant
        => Operand.Constant;

    public override BoundNode Accept(BoundTreeVisitor visitor) => visitor.VisitBoundConversionExpression(this);
}

public partial class Binder
{
    private static BoundExpression TryApplyConversion(
        BoundExpression expression,
        Conversion conversion,
        TypeSymbol targetType)
    {
        return conversion.Kind switch
        {
            ConversionKind.Identity => expression,
            ConversionKind.ImplicitNullable
                => BoundNodeFactory.CreateBoundConversionExpression(
                    syntaxNode: expression.SyntaxNode,
                    operand: expression,
                    conversionKind: conversion.Kind,
                    resultType: targetType),
            _ => expression
        };
    }
}
