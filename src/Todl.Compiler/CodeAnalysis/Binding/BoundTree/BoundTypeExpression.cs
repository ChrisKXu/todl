using Todl.Compiler.CodeAnalysis.Symbols;
using Todl.Compiler.CodeAnalysis.Syntax;
using Todl.Compiler.CodeAnalysis.Text;
using Todl.Compiler.Diagnostics;

namespace Todl.Compiler.CodeAnalysis.Binding.BoundTree;

[BoundNode]
internal sealed class BoundTypeExpression : BoundExpression
{
    public override BoundNode Accept(BoundTreeVisitor visitor) => visitor.VisitBoundTypeExpression(this);
}

public partial class Binder
{
    private BoundTypeExpression BindTypeExpression(TypeExpression typeExpression)
    {
        var typeCacheView = GetClrTypeCacheView(typeExpression.SyntaxTree);
        var baseType = typeCacheView.ResolveType(typeExpression.BaseTypeExpression);
        TypeSymbol type = null;

        if (baseType is null)
        {
            ReportDiagnostic(
                new Diagnostic()
                {
                    Message = $"Type {typeExpression.GetText()} is invalid",
                    Level = DiagnosticLevel.Error,
                    TextLocation = typeExpression.GetTextLocation(),
                    ErrorCode = ErrorCode.TypeNotFound
                });
        }
        else if (typeExpression.IsNullableType && ClrTypeCache.ResolveNullable(baseType) is null)
        {
            ReportInvalidNullableBase(baseType, typeExpression.GetTextLocation());
        }
        else
        {
            type = typeCacheView.ResolveType(typeExpression);
        }

        return BoundNodeFactory.CreateBoundTypeExpression(
            syntaxNode: typeExpression,
            resultType: type);
    }

    private void ReportInvalidNullableBase(TypeSymbol baseType, TextLocation textLocation)
    {
        var reason = baseType.SpecialType == SpecialType.ClrVoid
            ? "'void' cannot be made nullable."
            : baseType.IsNullableValueType
                ? $"'{baseType}' is already a nullable type."
                : $"'{baseType}' is a reference type; only value types can be made nullable.";

        ReportDiagnostic(new Diagnostic()
        {
            Message = reason,
            Level = DiagnosticLevel.Error,
            TextLocation = textLocation,
            ErrorCode = ErrorCode.InvalidNullableType
        });
    }
}
