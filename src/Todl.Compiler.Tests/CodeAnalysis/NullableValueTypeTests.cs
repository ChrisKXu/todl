using System.Linq;
using FluentAssertions;
using Todl.Compiler.CodeAnalysis.Binding;
using Todl.Compiler.CodeAnalysis.Binding.BoundTree;
using Todl.Compiler.CodeAnalysis.Symbols;
using Todl.Compiler.CodeAnalysis.Syntax;
using Todl.Compiler.Diagnostics;
using Xunit;

namespace Todl.Compiler.Tests.CodeAnalysis;

public sealed class NullableValueTypeTests
{
    private const string HelperImport = "import { NullableTestHelper, NullableTestHolder } from Todl::Compiler::Tests;\n";

    [Theory]
    [InlineData("let int? x = null;", "int?")]
    [InlineData("const DateTime? d = null;", "DateTime?")]
    [InlineData("const System::DateTime? d = null;", "System::DateTime?")]
    [InlineData("let int?[] x = null;", "int?[]")]
    [InlineData("let System::Int32?[][] x = null;", "System::Int32?[][]")]
    [InlineData("let long? x = 1L;", "long?")]
    public void ParsingNullableTypeExpressionsInDeclarations(string inputText, string expectedType)
    {
        var statement = TestUtils.ParseStatement<VariableDeclarationStatement>(inputText);

        statement.TypeExpression.GetText().Should().Be(expectedType);
        statement.TypeExpression.IsNullableType.Should().BeTrue();
        statement.IdentifierToken.Text.ToString().Should().NotBeEmpty();
    }

    [Fact]
    public void QuestionMarkPrecedesTheArrayRankSpecifiers()
    {
        var statement = TestUtils.ParseStatement<VariableDeclarationStatement>("let int?[][] x = null;");

        statement.TypeExpression.BaseTypeExpression.GetText().Should().Be("int");
        statement.TypeExpression.QuestionToken.Should().NotBeNull();
        statement.TypeExpression.ArrayRankSpecifiers.Should().HaveCount(2);
        statement.TypeExpression.IsArrayType.Should().BeTrue();
    }

    [Fact]
    public void NullableTypesParseInFunctionSignaturesAndNewArrayExpressions()
    {
        var function = TestUtils.ParseMember<FunctionDeclarationMember>("int? F(long? a, int?[] b) { return null; }");

        function.ReturnType.IsNullableType.Should().BeTrue();
        function.Parameters.Items.Select(p => p.ParameterType.GetText()).Should().Equal("long?", "int?[]");

        var newArray = TestUtils.ParseExpression<NewArrayExpression>("new int?[3]");
        newArray.ElementTypeExpression.IsNullableType.Should().BeTrue();
        newArray.GetText().Should().Be("new int?[3]");
    }

    [Theory]
    [InlineData("let int?? x = null;")]
    [InlineData("let int??? x = null;")]
    public void NestedNullableTypeIsReportedByTheParser(string inputText)
    {
        var diagnosticBuilder = new DiagnosticBag.Builder();
        TestUtils.ParseStatement<VariableDeclarationStatement>(inputText, diagnosticBuilder);

        diagnosticBuilder.Build().Should().OnlyContain(d => d.ErrorCode == ErrorCode.InvalidNullableType);
    }

    [Fact]
    public void QuestionMarkAfterAnArrayTypeIsAParseError()
    {
        var diagnostics = CompileDiagnostics("void Main() { let int[]? x = null; }");

        diagnostics.Should().Contain(d => d.ErrorCode == ErrorCode.InvalidNullableType && d.Level == DiagnosticLevel.Error);
    }

    [Fact]
    public void NewCreatesANullableValueTypeThroughItsConstructor()
    {
        var statement = TestUtils.BindStatement<BoundVariableDeclarationStatement>("const x = new int?(5);");

        statement.Variable.Type.IsNullableValueType.Should().BeTrue();
        statement.InitializerExpression.Should().BeOfType<BoundObjectCreationExpression>();
    }

    [Theory]
    [InlineData("new int?()", ErrorCode.NoMatchingCandidate)]
    [InlineData("new int?(1L)", ErrorCode.NoMatchingCandidate)]
    [InlineData("new string?(\"a\")", ErrorCode.InvalidNullableType)]
    [InlineData("new void?()", ErrorCode.InvalidNullableType)]
    public void InvalidObjectCreationOfNullableTypesIsReported(string expression, ErrorCode expectedErrorCode)
    {
        CompileDiagnostics("void Main() { const x = " + expression + "; }")
            .Should().Contain(d => d.ErrorCode == expectedErrorCode && d.Level == DiagnosticLevel.Error);
    }

    [Theory]
    [InlineData("void? Main() { }", ErrorCode.InvalidNullableType)]
    [InlineData("void Main() { const int?? a = 1; }", ErrorCode.InvalidNullableType)]
    [InlineData("void Main(string? a) { }", ErrorCode.InvalidNullableType)]
    public void CompilationReportsNullableErrorsInsteadOfThrowing(string inputText, ErrorCode expectedErrorCode)
    {
        CompileDiagnostics(inputText).Should().Contain(d => d.ErrorCode == expectedErrorCode && d.Level == DiagnosticLevel.Error);
    }

    private static System.Collections.Generic.IEnumerable<Diagnostic> CompileDiagnostics(string inputText)
    {
        var compilation = new Todl.Compiler.CodeGeneration.Compilation(
            "test",
            new System.Version(1, 0),
            [Todl.Compiler.CodeAnalysis.Text.SourceText.FromString(inputText)],
            TestDefaults.DefaultClrTypeCache);

        return compilation.GetDiagnostics().ToArray();
    }

    [Fact]
    public void NonNullableTypesAreNotNullableValueTypes()
    {
        var statement = TestUtils.BindStatement<BoundVariableDeclarationStatement>("const int a = 1;");

        statement.Variable.Type.IsNullableValueType.Should().BeFalse();
        statement.Variable.Type.UnderlyingNullableType.Should().BeNull();
    }

    [Fact]
    public void NullableArraysBindWithNullableElementType()
    {
        var statement = TestUtils.BindStatement<BoundVariableDeclarationStatement>("let int?[] xs = new int?[3];");

        statement.Variable.Type.IsArray.Should().BeTrue();
        statement.Variable.Type.Name.Should().StartWith("System.Nullable`1[[System.Int32").And.EndWith("[]");
    }

    [Fact]
    public void NullableParametersAndReturnTypesResolveToNullableSymbols()
    {
        var function = TestUtils.BindMember<BoundFunctionMember>("int? F(long? a, bool?[] b) { return a; }", new DiagnosticBag.Builder());

        function.FunctionSymbol.Parameters[0].Type.IsNullableValueType.Should().BeTrue();
        function.FunctionSymbol.Parameters[1].Type.IsArray.Should().BeTrue();
    }

    [Theory]
    [InlineData("int F(int? a) { return a; }", ErrorCode.TypeMismatch)]
    [InlineData("void? F() { }", ErrorCode.InvalidNullableType)]
    [InlineData("string? F() { return \"\"; }", ErrorCode.InvalidNullableType)]
    [InlineData("void F(string? s) { }", ErrorCode.InvalidNullableType)]
    [InlineData("void F(void? s) { }", ErrorCode.InvalidNullableType)]
    public void InvalidNullableFunctionsAreReported(string inputText, ErrorCode expectedErrorCode)
    {
        var diagnosticBuilder = new DiagnosticBag.Builder();
        TestUtils.BindModule(inputText + " void Main() { }", diagnosticBuilder);

        diagnosticBuilder.Build().Should().Contain(d => d.ErrorCode == expectedErrorCode && d.Level == DiagnosticLevel.Error);
    }

    [Theory]
    [InlineData("new void?[1]")]
    [InlineData("new string?[1]")]
    public void NullableElementTypesOfNewArraysAreValidated(string expression)
    {
        var diagnosticBuilder = new DiagnosticBag.Builder();
        TestUtils.BindExpression<BoundExpression>(expression, diagnosticBuilder);

        diagnosticBuilder.Build().Should().Contain(d => d.Level == DiagnosticLevel.Error);
    }

    [Fact]
    public void NullableParameterTypeIsTheSameSymbolAsTheClrNullableFromMetadata()
    {
        var diagnosticBuilder = new DiagnosticBag.Builder();
        var function = TestUtils.BindMember<BoundFunctionMember>("int? F(int? a) { return a; }", diagnosticBuilder);
        var helperType = TestDefaults.DefaultClrTypeCache.Resolve("Todl.Compiler.Tests.NullableTestHelper");
        var clrNullable = TestDefaults.DefaultClrTypeCache.Resolve(helperType.ClrType.GetMethod("Echo").ReturnType);
        var type = function.FunctionSymbol.Parameters[0].Type;

        diagnosticBuilder.Build().Should().BeEmpty();
        type.Should().BeSameAs(clrNullable);
        type.IsNullableValueType.Should().BeTrue();
        type.UnderlyingNullableType.SpecialType.Should().Be(SpecialType.ClrInt32);
        type.IsReferenceType.Should().BeFalse();
        type.Name.Should().Be("System.Int32?");
    }

    [Fact]
    public void NullableParameterMembersAreExposedAsClrMembers()
    {
        var diagnosticBuilder = new DiagnosticBag.Builder();
        TestUtils.BindModule(
            "void F(int? a) { const bool h = a.HasValue; const int v = a.Value; const int d = a.GetValueOrDefault(); const int e = a.GetValueOrDefault(5); } void Main() { }",
            diagnosticBuilder);

        diagnosticBuilder.Build().Should().BeEmpty();
    }

    [Theory]
    [InlineData("if c { }")]
    [InlineData("unless c { }")]
    [InlineData("if d { } else if c { }")]
    [InlineData("unless d { } else unless c { }")]
    [InlineData("while c { }")]
    [InlineData("until c { }")]
    public void NullableBooleanOperandsAreNeverAValidCondition(string statements)
    {
        var diagnosticBuilder = new DiagnosticBag.Builder();
        TestUtils.BindModule("void F(bool? c, bool d) { " + statements + " } void Main() { }", diagnosticBuilder);

        var diagnostic = diagnosticBuilder.Build().Should().ContainSingle().Subject;
        diagnostic.ErrorCode.Should().Be(ErrorCode.TypeMismatch);
        diagnostic.Message.Should().Contain("bool");
    }
}
