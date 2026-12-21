using System;
using System.Text;
using Todl.Compiler.CodeAnalysis.Symbols;
using Todl.Compiler.CodeAnalysis.Syntax;
using Todl.Compiler.Diagnostics;

namespace Todl.Compiler.CodeAnalysis.Binding.BoundTree;

[BoundNode]
internal sealed class BoundConstant : BoundExpression
{
    public ConstantValue Value { get; internal init; }

    public override bool Constant => true;

    public override BoundNode Accept(BoundTreeVisitor visitor) => visitor.VisitBoundConstant(this);
}

public partial class Binder
{
    private BoundExpression BindLiteralExpression(LiteralExpression literalExpression)
        => literalExpression.LiteralToken.Kind switch
        {
            SyntaxKind.NumberToken => BindNumericConstant(literalExpression),
            SyntaxKind.StringToken => BindStringConstant(literalExpression),
            SyntaxKind.TrueKeywordToken or SyntaxKind.FalseKeywordToken
                => BindBooleanConstant(literalExpression),
            SyntaxKind.NullKeywordToken => BindNullConstant(literalExpression),
            _ => ReportUnsupportedLiteral(literalExpression)
        };

    // The null literal has no type of its own (ResultType is null); it is only valid once converted to a target nullable value type.
    private static bool IsUntypedNull(BoundExpression expression)
        => expression is BoundConstant { Value: ConstantNullValue, ResultType: null };

    private static BoundConstant CreateUntypedNullConstant(LiteralExpression nullLiteralExpression)
        => BoundNodeFactory.CreateBoundConstant(
            syntaxNode: nullLiteralExpression,
            value: ConstantValueFactory.Null,
            resultType: null);

    // Binds a null literal where no target type is available.
    private BoundConstant BindNullConstant(LiteralExpression nullLiteralExpression)
        => BindNullConstant(nullLiteralExpression, targetType: null);

    // Folds null directly to an empty T? constant when the target is a nullable value type; otherwise reports and stays untyped.
    private BoundConstant BindNullConstant(LiteralExpression nullLiteralExpression, TypeSymbol targetType)
    {
        if (Conversions.ClassifyNullLiteral(targetType).Exists)
        {
            return BoundNodeFactory.CreateBoundConstant(
                syntaxNode: nullLiteralExpression,
                value: ConstantValueFactory.CreateEmptyNullable(targetType.UnderlyingNullableType.SpecialType),
                resultType: targetType);
        }

        ReportDiagnostic(new Diagnostic()
        {
            Message = targetType is null
                ? "The null literal has no type here; it is only valid where a nullable value type (T?) is expected."
                : $"Cannot convert null to type {targetType}; null is only valid for nullable value types (T?).",
            Level = DiagnosticLevel.Error,
            TextLocation = nullLiteralExpression.GetTextLocation(),
            ErrorCode = targetType is null ? ErrorCode.UntypedNullLiteral : ErrorCode.TypeMismatch
        });

        return CreateUntypedNullConstant(nullLiteralExpression);
    }

    private static LiteralExpression AsNullLiteral(Expression expression)
        => UnwrapParentheses(expression) is LiteralExpression { LiteralToken.Kind: SyntaxKind.NullKeywordToken } nullLiteral
            ? nullLiteral
            : null;

    // Binds an expression whose target type is only known later; a null literal is left untyped and not reported.
    private BoundExpression BindExpressionDeferringNullLiteral(Expression expression)
        => AsNullLiteral(expression) is { } nullLiteral
            ? CreateUntypedNullConstant(nullLiteral)
            : BindExpression(expression);

    private static Expression UnwrapParentheses(Expression expression)
    {
        while (expression is ParethesizedExpression parethesizedExpression)
        {
            expression = parethesizedExpression.InnerExpression;
        }

        return expression;
    }

    private BoundExpression ConvertNullLiteral(BoundExpression nullLiteral, TypeSymbol targetType)
    {
        var converted = ApplyConversion(nullLiteral, Conversions.ClassifyNullLiteral(targetType), targetType);
        if (converted is not null)
        {
            return converted;
        }

        ReportDiagnostic(new Diagnostic()
        {
            Message = targetType is null
                ? "The null literal has no type here; it is only valid where a nullable value type (T?) is expected."
                : $"Cannot convert null to type {targetType}; null is only valid for nullable value types (T?).",
            Level = DiagnosticLevel.Error,
            TextLocation = nullLiteral.SyntaxNode.GetTextLocation(),
            ErrorCode = targetType is null ? ErrorCode.UntypedNullLiteral : ErrorCode.TypeMismatch
        });

        return nullLiteral;
    }

    // We might want to optimize this later but this does the job for now
    private ConstantValue CreateConstantIntegerValue(string input, int @base)
    {
        try
        {
            return ConstantValueFactory.Create(Convert.ToInt32(input, @base));
        }
        catch (OverflowException) { }

        try
        {
            return ConstantValueFactory.Create(Convert.ToUInt32(input, @base));
        }
        catch (OverflowException) { }

        try
        {
            return ConstantValueFactory.Create(Convert.ToInt64(input, @base));
        }
        catch (OverflowException)
        {
            return ConstantValueFactory.Create(Convert.ToUInt64(input, @base));
        }
    }

    private BoundConstant BindNumericConstant(LiteralExpression literalExpression)
    {
        var text = literalExpression.LiteralToken.Text.AsSpan();

        var @base = 10;
        var startIndex = 0;

        if (text.StartsWith("0x") || text.StartsWith("0X"))
        {
            @base = 16;
            startIndex = 2;
        }
        else if (text.StartsWith("0b") || text.StartsWith("0B"))
        {
            @base = 2;
            startIndex = 2;
        }

        var value = text[^1] switch
        {
            'f' or 'F' => @base switch
            {
                10 => ConstantValueFactory.Create(float.Parse(text[0..^1])),
                _ => CreateConstantIntegerValue(text[startIndex..].ToString(), @base)
            },
            'd' or 'D' => @base switch
            {
                10 => ConstantValueFactory.Create(double.Parse(text[0..^1])),
                _ => CreateConstantIntegerValue(text[startIndex..].ToString(), @base),
            },
            'u' or 'U' => ConstantValueFactory.Create(Convert.ToUInt32(text[startIndex..^1].ToString(), @base)),
            'l' or 'L' => text[^2] switch
            {
                'u' or 'U' => ConstantValueFactory.Create(Convert.ToUInt64(text[startIndex..^2].ToString(), @base)),
                _ => ConstantValueFactory.Create(Convert.ToInt64(text[startIndex..^1].ToString(), @base))
            },
            _ when text.Contains('.') => ConstantValueFactory.Create(double.Parse(text)),
            _ => CreateConstantIntegerValue(text[startIndex..].ToString(), @base)
        };

        return BoundNodeFactory.CreateBoundConstant(
            syntaxNode: literalExpression,
            value: value,
            resultType: GetClrTypeCacheView(literalExpression.SyntaxTree).ResolveSpecialType(value.ResultType));
    }

    private BoundConstant BindStringConstant(LiteralExpression literalExpression)
    {
        var text = literalExpression.LiteralToken.Text.AsSpan();
        var escape = text[0] != '@';
        var builder = new StringBuilder();

        for (var i = escape ? 1 : 2; i < text.Length - 1; ++i)
        {
            var c = text[i];
            if (escape && c == '\\')
            {
                switch (text[++i])
                {
                    case 't':
                        builder.Append('\t');
                        break;
                    case 'r':
                        builder.Append('\r');
                        break;
                    case 'n':
                        builder.Append('\n');
                        break;
                    case '\\':
                        builder.Append('\\');
                        break;
                    case '"':
                        builder.Append('"');
                        break;
                    default:
                        return ReportUnsupportedLiteral(literalExpression);
                }
            }
            else
            {
                builder.Append(c);
            }
        }

        var stringValue = ConstantValueFactory.Create(builder.ToString());
        return BoundNodeFactory.CreateBoundConstant(
            syntaxNode: literalExpression,
            value: stringValue,
            resultType: GetClrTypeCacheView(literalExpression.SyntaxTree)
                .ResolveSpecialType(stringValue.ResultType));
    }

    private BoundConstant BindBooleanConstant(LiteralExpression literalExpression)
    {
        var value = ConstantValueFactory.Create(literalExpression.LiteralToken.Kind == SyntaxKind.TrueKeywordToken);
        return BoundNodeFactory.CreateBoundConstant(
            syntaxNode: literalExpression,
            value: value,
            resultType: GetClrTypeCacheView(literalExpression.SyntaxTree)
                .ResolveSpecialType(value.ResultType));
    }

    private BoundConstant ReportUnsupportedLiteral(LiteralExpression literalExpression)
    {
        ReportDiagnostic(
            new Diagnostic()
            {
                Message = $"Literal value {literalExpression.GetText()} is not supported",
                Level = DiagnosticLevel.Error,
                TextLocation = literalExpression.GetTextLocation(),
                ErrorCode = ErrorCode.UnsupportedLiteral
            });

        return BoundNodeFactory.CreateBoundConstant(
            syntaxNode: literalExpression,
            value: ConstantValueFactory.Null,
            resultType: GetClrTypeCacheView(literalExpression.SyntaxTree)
                .ResolveSpecialType(ConstantValueFactory.Null.ResultType));
    }
}
