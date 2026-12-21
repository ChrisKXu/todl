namespace Todl.Compiler.CodeAnalysis.Syntax;

public abstract class Expression : SyntaxNode
{
    public Expression UnwrapParentheses()
    {
        var expression = this;

        while (expression is ParethesizedExpression parethesizedExpression)
        {
            expression = parethesizedExpression.InnerExpression;
        }

        return expression;
    }
}

public sealed partial class Parser
{
    internal Expression ParseExpression()
        => ParseBinaryExpression();
}
