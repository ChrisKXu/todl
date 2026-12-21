using System;
using Todl.Compiler.CodeAnalysis.Symbols;
using Todl.Compiler.CodeAnalysis.Syntax;

namespace Todl.Compiler.CodeAnalysis.Binding.BoundTree;

internal abstract class BoundExpression : BoundNode
{
    public virtual TypeSymbol ResultType { get; internal init; }
    public virtual bool LValue => false;
    public virtual bool Constant => false;
    public virtual bool ReadOnly => true;
}

public partial class Binder
{
    internal BoundExpression BindExpression(Expression expression)
        => expression.UnwrapParentheses() switch
        {
            LiteralExpression literalExpression => BindLiteralExpression(literalExpression),
            BinaryExpression binaryExpression => BindBinaryExpression(binaryExpression),
            UnaryExpression unaryExpression => BindUnaryExpression(unaryExpression),
            AssignmentExpression assignmentExpression => BindAssignmentExpression(assignmentExpression),
            SimpleNameExpression simpleNameExpression => BindSimpleNameExpression(simpleNameExpression),
            NamespaceQualifiedNameExpression NamespaceQualifiedNameExpression => BindNamespaceQualifiedNameExpression(NamespaceQualifiedNameExpression),
            MemberAccessExpression memberAccessExpression => BindMemberAccessExpression(memberAccessExpression),
            InvocationExpression invocationExpression => BindInvocationExpression(invocationExpression),
            NewExpression newExpression => BindNewExpression(newExpression),
            ElementAccessExpression elementAccessExpression => BindElementAccessExpression(elementAccessExpression),
            NewArrayExpression newArrayExpression => BindArrayCreationExpression(newArrayExpression),
            ArrayLiteralExpression arrayLiteralExpression => BindArrayLiteralExpression(arrayLiteralExpression),
            _ => throw new NotSupportedException() // keep compiler happy, this shouldn't happen as guarded by test cases
        };

    private BoundExpression BindExpressionWithTargetType(Expression expression, TypeSymbol targetType)
    {
        if (expression.UnwrapParentheses() is LiteralExpression { IsNullLiteral: true } nullLiteral)
        {
            return BindNullConstant(nullLiteral, targetType);
        }

        var bound = BindExpression(expression);

        return TryApplyConversion(
            bound,
            Conversions.ClassifyImplicit(bound.ResultType, targetType),
            targetType);
    }
}
