using System;
using System.Linq;
using FluentAssertions;
using Todl.Compiler.CodeAnalysis.Binding;
using Todl.Compiler.CodeAnalysis.Binding.BoundTree;
using Todl.Compiler.CodeAnalysis.Symbols;
using Todl.Compiler.Diagnostics;
using Xunit;

namespace Todl.Compiler.Tests.CodeAnalysis;

public sealed class ConstantFoldingTests
{
    [Theory]
    [InlineData("const a = +10;", 10)]
    [InlineData("const a = +10U;", 10U)]
    [InlineData("const a = +10L;", 10L)]
    [InlineData("const a = +10UL;", 10UL)]
    [InlineData("const a = +1.0F;", 1.0F)]
    [InlineData("const a = +1.0;", 1.0)]
    [InlineData("const a = -10;", -10)]
    [InlineData("const a = -10U;", -10U)]
    [InlineData("const a = -10L;", -10L)]
    [InlineData("const a = -1.0F;", -1.0F)]
    [InlineData("const a = -1.0;", -1.0)]
    [InlineData("const a = !true;", false)]
    [InlineData("const a = !false;", true)]
    [InlineData("const a = ~10;", ~10)]
    [InlineData("const a = ~10U;", ~10U)]
    [InlineData("const a = ~10L;", ~10L)]
    [InlineData("const a = ~10UL;", ~10UL)]
    public void ConstantFoldingUnaryOperatorTest(string inputText, object expectedValue)
    {
        var constantFoldingBoundNodeVisitor = new ConstantFoldingBoundTreeRewriter(new DiagnosticBag.Builder());
        var boundVariableDeclarationStatement = TestUtils
            .BindStatement<BoundVariableDeclarationStatement>(inputText)
            .Accept(constantFoldingBoundNodeVisitor)
            .As<BoundVariableDeclarationStatement>();

        boundVariableDeclarationStatement.Variable.Constant.Should().Be(true);
        var value = boundVariableDeclarationStatement
            .InitializerExpression
            .As<BoundConstant>()
            .Value;

        value.Should().Be(expectedValue);
    }

    // Invariant: a folded BoundConstant's ResultType must agree with the ConstantValue it carries,
    // regardless of which operator produced it (e.g. -uint widens to long).
    [Theory]
    [InlineData("const a = +10;")]
    [InlineData("const a = +10U;")]
    [InlineData("const a = -10;")]
    [InlineData("const a = -10U;")]
    [InlineData("const a = -10L;")]
    [InlineData("const a = -1.0F;")]
    [InlineData("const a = -1.0;")]
    [InlineData("const a = !true;")]
    [InlineData("const a = ~10;")]
    [InlineData("const a = ~10U;")]
    [InlineData("const a = ~10L;")]
    [InlineData("const a = ~10UL;")]
    [InlineData("const a = 10 + 10;")]
    [InlineData("const a = true && false;")]
    [InlineData("const a = \"a\" + \"b\";")]
    public void FoldedConstantResultTypeMatchesItsValue(string inputText)
    {
        var boundConstant = TestUtils
            .BindStatement<BoundVariableDeclarationStatement>(inputText)
            .Accept(new ConstantFoldingBoundTreeRewriter(new DiagnosticBag.Builder()))
            .As<BoundVariableDeclarationStatement>()
            .InitializerExpression
            .As<BoundConstant>();

        boundConstant.ResultType.SpecialType.Should().Be(boundConstant.Value.ResultType);
    }

    [Theory]
    [InlineData("const a = 10 + 10;", 20)]
    [InlineData("const a = 10; const b = a + 10;", 20)]
    [InlineData("const a = 10; const b = a * 2;", 20)]
    [InlineData("const a = true;", true)]
    [InlineData("const a = true; const b = a && false", false)]
    [InlineData("const a = -20;", -20)]
    public void BasicConstantFoldingTests(string inputText, object expectedValue)
    {
        var constantFoldingBoundNodeVisitor = new ConstantFoldingBoundTreeRewriter(new DiagnosticBag.Builder());
        var blockStatement = TestUtils
            .BindStatement<BoundBlockStatement>("{ " + inputText + " }")
            .Accept(constantFoldingBoundNodeVisitor)
            .As<BoundBlockStatement>();

        var variableDeclarationStatements = blockStatement.Statements.Select(statement => statement.As<BoundVariableDeclarationStatement>());
        variableDeclarationStatements.Count().Should().Be(blockStatement.Statements.Count());
        variableDeclarationStatements.All(s => s.Variable.Constant).Should().BeTrue();
        variableDeclarationStatements
            .Last()
            .InitializerExpression
            .As<BoundConstant>()
            .Value
            .Should()
            .Be(expectedValue);
    }

    [Theory]
    [InlineData("const a = 1 / 0;")]
    public void ConstantDivisionByZeroShouldReportDiagnosticAndNotThrow(string inputText)
    {
        var diagnosticBuilder = new DiagnosticBag.Builder();
        var constantFoldingBoundNodeVisitor = new ConstantFoldingBoundTreeRewriter(diagnosticBuilder);

        var act = () => TestUtils
            .BindStatement<BoundVariableDeclarationStatement>(inputText)
            .Accept(constantFoldingBoundNodeVisitor);

        act.Should().NotThrow();

        var diagnostics = diagnosticBuilder.Build().ToList();
        diagnostics.Count.Should().Be(1);
        diagnostics[0].ErrorCode.Should().Be(ErrorCode.DivisionByZero);
        diagnostics[0].Level.Should().Be(DiagnosticLevel.Error);
    }

    [Theory]
    [InlineData("let a = 10 + 10;")]
    [InlineData("const a = 10; let b = a + 10;")]
    [InlineData("const a = 10; let b = a * 2;")]
    [InlineData("const a = 10; let b = a + 10; const c = a + b;")]
    public void BasicConstantFoldingNegativeTests(string inputText)
    {
        var constantFoldingBoundNodeVisitor = new ConstantFoldingBoundTreeRewriter(new DiagnosticBag.Builder());
        var blockStatement = TestUtils
            .BindStatement<BoundBlockStatement>("{ " + inputText + " }")
            .Accept(constantFoldingBoundNodeVisitor)
            .As<BoundBlockStatement>();

        var boundVariableDeclarationStatement = blockStatement.Statements.Last().As<BoundVariableDeclarationStatement>();
        boundVariableDeclarationStatement.Variable.Constant.Should().Be(false);
    }

    [Theory]
    [InlineData("const a = true + 1;")]
    [InlineData("const a = true - false;")]
    public void BinaryExpressionsWithUnresolvedOperatorsAreNotFolded(string inputText)
    {
        var constantFoldingBoundNodeVisitor = new ConstantFoldingBoundTreeRewriter(new DiagnosticBag.Builder());
        var boundVariableDeclarationStatement = TestUtils
            .BindStatement<BoundVariableDeclarationStatement>(inputText, new DiagnosticBag.Builder())
            .Accept(constantFoldingBoundNodeVisitor)
            .As<BoundVariableDeclarationStatement>();

        var binaryExpression = boundVariableDeclarationStatement.InitializerExpression.Should().BeOfType<BoundBinaryExpression>().Subject;
        binaryExpression.Operator.Should().BeNull();
        binaryExpression.Left.Should().BeOfType<BoundConstant>();
        binaryExpression.Right.Should().BeOfType<BoundConstant>();
    }

    [Fact]
    public void UnaryExpressionsWithUnresolvedOperatorsAreNotFolded()
    {
        var constantFoldingBoundNodeVisitor = new ConstantFoldingBoundTreeRewriter(new DiagnosticBag.Builder());
        var boundVariableDeclarationStatement = TestUtils
            .BindStatement<BoundVariableDeclarationStatement>("const a = -true;", new DiagnosticBag.Builder())
            .Accept(constantFoldingBoundNodeVisitor)
            .As<BoundVariableDeclarationStatement>();

        var unaryExpression = boundVariableDeclarationStatement.InitializerExpression.Should().BeOfType<BoundUnaryExpression>().Subject;
        unaryExpression.Operator.Should().BeNull();
        unaryExpression.Operand.Should().BeOfType<BoundConstant>();
    }

    [Fact]
    public void ConstantImplicitNullableConversionFoldsToNullableConstant()
    {
        var constantFoldingBoundNodeVisitor = new ConstantFoldingBoundTreeRewriter(new DiagnosticBag.Builder());
        var boundVariableDeclarationStatement = TestUtils
            .BindStatement<BoundVariableDeclarationStatement>("const int? a = 1;")
            .Accept(constantFoldingBoundNodeVisitor)
            .As<BoundVariableDeclarationStatement>();

        boundVariableDeclarationStatement.Variable.Constant.Should().BeTrue();
        var constant = boundVariableDeclarationStatement.InitializerExpression.Should().BeOfType<BoundConstant>().Subject;
        constant.ResultType.IsNullableValueType.Should().BeTrue();
        constant.Value.Should().BeOfType<ConstantNullableValue>().Which.Underlying.Int32Value.Should().Be(1);
    }

    [Fact]
    public void NullLiteralConversionFoldsToEmptyNullableConstant()
    {
        var constantFoldingBoundNodeVisitor = new ConstantFoldingBoundTreeRewriter(new DiagnosticBag.Builder());
        var boundVariableDeclarationStatement = TestUtils
            .BindStatement<BoundVariableDeclarationStatement>("const int? a = null;")
            .Accept(constantFoldingBoundNodeVisitor)
            .As<BoundVariableDeclarationStatement>();

        boundVariableDeclarationStatement.Variable.Constant.Should().BeTrue();
        var constant = boundVariableDeclarationStatement.InitializerExpression.Should().BeOfType<BoundConstant>().Subject;
        constant.ResultType.IsNullableValueType.Should().BeTrue();
        var nullable = constant.Value.Should().BeOfType<ConstantNullableValue>().Subject;
        nullable.HasValue.Should().BeFalse();
        nullable.ResultType.Should().Be(SpecialType.ClrInt32);
    }

    [Fact]
    public void NonConstantImplicitNullableConversionIsNotFolded()
    {
        var constantFoldingBoundNodeVisitor = new ConstantFoldingBoundTreeRewriter(new DiagnosticBag.Builder());
        var blockStatement = TestUtils
            .BindStatement<BoundBlockStatement>("{ let x = 1; const int? a = x; }")
            .Accept(constantFoldingBoundNodeVisitor)
            .As<BoundBlockStatement>();

        var boundVariableDeclarationStatement = blockStatement.Statements.Last().As<BoundVariableDeclarationStatement>();
        boundVariableDeclarationStatement.Variable.Constant.Should().BeFalse();
        boundVariableDeclarationStatement.InitializerExpression.Should().BeOfType<BoundConversionExpression>();
    }

    [Fact]
    public void PartiallyFoldedConstantTests()
    {
        var inputText = "let a = 10 + 10;";
        var constantFoldingBoundNodeVisitor = new ConstantFoldingBoundTreeRewriter(new DiagnosticBag.Builder());
        var boundVariableDeclarationStatement = TestUtils
            .BindStatement<BoundVariableDeclarationStatement>(inputText)
            .Accept(constantFoldingBoundNodeVisitor)
            .As<BoundVariableDeclarationStatement>();

        boundVariableDeclarationStatement.Variable.Constant.Should().Be(false);
        boundVariableDeclarationStatement.InitializerExpression.Constant.Should().Be(true);
        boundVariableDeclarationStatement.InitializerExpression.As<BoundConstant>().Value.Should().Be(20);
    }

    [Fact]
    public void ClrLiteralFieldAccessShouldFoldToConstantPreservingItsOwnType()
    {
        var constantFoldingBoundNodeVisitor = new ConstantFoldingBoundTreeRewriter(new DiagnosticBag.Builder());
        var boundConstant = TestUtils
            .BindExpression<BoundClrFieldAccessExpression>("System::Int32.MaxValue")
            .Accept(constantFoldingBoundNodeVisitor)
            .As<BoundConstant>();

        boundConstant.Value.Int32Value.Should().Be(int.MaxValue);
        boundConstant.ResultType.SpecialType.Should().Be(SpecialType.ClrInt32);
    }

    [Fact]
    public void ClrLiteralEnumFieldAccessShouldFoldToConstantPreservingTheEnumType()
    {
        var expectedValue = (int)Environment.SpecialFolder.ApplicationData;

        var constantFoldingBoundNodeVisitor = new ConstantFoldingBoundTreeRewriter(new DiagnosticBag.Builder());
        var boundConstant = TestUtils
            .BindExpression<BoundClrFieldAccessExpression>("System::Environment.SpecialFolder.ApplicationData")
            .Accept(constantFoldingBoundNodeVisitor)
            .As<BoundConstant>();

        boundConstant.Value.Int32Value.Should().Be(expectedValue);
        boundConstant.ResultType.Should().BeOfType<ClrTypeSymbol>();
        ((ClrTypeSymbol)boundConstant.ResultType).ClrType.FullName.Should().Be("System.Environment+SpecialFolder");
        boundConstant.ResultType.SpecialType.Should().NotBe(SpecialType.ClrInt32);
    }

    [Fact]
    public void ClrLiteralFieldAccessShouldFoldThroughExistingConstantFoldingLogic()
    {
        var constantFoldingBoundNodeVisitor = new ConstantFoldingBoundTreeRewriter(new DiagnosticBag.Builder());
        var boundVariableDeclarationStatement = TestUtils
            .BindStatement<BoundVariableDeclarationStatement>("const a = System::Int32.MaxValue;")
            .Accept(constantFoldingBoundNodeVisitor)
            .As<BoundVariableDeclarationStatement>();

        boundVariableDeclarationStatement.Variable.Constant.Should().Be(true);
        boundVariableDeclarationStatement
            .InitializerExpression
            .As<BoundConstant>()
            .Value
            .Int32Value
            .Should()
            .Be(int.MaxValue);
    }
}
