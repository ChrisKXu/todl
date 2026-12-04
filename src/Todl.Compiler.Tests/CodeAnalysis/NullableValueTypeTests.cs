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
    [InlineData("void Main() { const int? a = 1; const int b = a + 1; }", ErrorCode.UnsupportedOperator)]
    [InlineData("void Main() { const bool? a = true; if a { } }", ErrorCode.TypeMismatch)]
    [InlineData("void Main() { const int? a = 1; const int b = a; }", ErrorCode.TypeMismatch)]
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
    public void NullableTypeIsTheSameSymbolAsTheClrNullableFromMetadata()
    {
        var statement = TestUtils.BindStatement<BoundVariableDeclarationStatement>("const int? a = 1;");
        var helperType = TestDefaults.DefaultClrTypeCache.Resolve("Todl.Compiler.Tests.NullableTestHelper");
        var clrNullable = TestDefaults.DefaultClrTypeCache.Resolve(helperType.ClrType.GetMethod("Echo").ReturnType);

        statement.Variable.Type.Should().BeSameAs(clrNullable);
        statement.Variable.Type.IsNullableValueType.Should().BeTrue();
        statement.Variable.Type.UnderlyingNullableType.SpecialType.Should().Be(SpecialType.ClrInt32);
        statement.Variable.Type.IsReferenceType.Should().BeFalse();
        statement.Variable.Type.Name.Should().Be("System.Int32?");
    }

    [Fact]
    public void NonNullableTypesAreNotNullableValueTypes()
    {
        var statement = TestUtils.BindStatement<BoundVariableDeclarationStatement>("const int a = 1;");

        statement.Variable.Type.IsNullableValueType.Should().BeFalse();
        statement.Variable.Type.UnderlyingNullableType.Should().BeNull();
    }

    [Fact]
    public void NullableValueIsKeptWithoutConversionWhenTypesAreIdentical()
    {
        var block = TestUtils.BindStatement<BoundBlockStatement>("{ const int? a = 1; const int? b = a; }");

        block.Statements[1].As<BoundVariableDeclarationStatement>().InitializerExpression
            .Should().BeOfType<BoundVariableExpression>();
    }

    [Fact]
    public void NullableArraysBindWithNullableElementType()
    {
        var statement = TestUtils.BindStatement<BoundVariableDeclarationStatement>("let int?[] xs = new int?[3];");

        statement.Variable.Type.IsArray.Should().BeTrue();
        statement.Variable.Type.Name.Should().StartWith("System.Nullable`1[[System.Int32").And.EndWith("[]");
    }

    [Theory]
    [InlineData("{ let int? x = 1; let int? y = 2; x = y; }")]
    public void AssignmentsToNullableTargetsBind(string inputText)
    {
        var diagnosticBuilder = new DiagnosticBag.Builder();
        TestUtils.BindStatement<BoundBlockStatement>(inputText, diagnosticBuilder);

        diagnosticBuilder.Build().Should().BeEmpty();
    }

    [Theory]
    [InlineData("int? F() { return 1; }", ConversionKind.ImplicitNullable)]
    public void ReturnValuesAreConvertedToTheNullableReturnType(string inputText, ConversionKind expectedKind)
    {
        var function = TestUtils.BindMember<BoundFunctionMember>(inputText);

        function.ReturnType.IsNullableValueType.Should().BeTrue();
        function.Body.Statements.OfType<BoundReturnStatement>().Single().BoundReturnValueExpression
            .As<BoundConversionExpression>().ConversionKind.Should().Be(expectedKind);
    }

    [Fact]
    public void NullableParametersAndReturnTypesResolveToNullableSymbols()
    {
        var function = TestUtils.BindMember<BoundFunctionMember>("int? F(long? a, bool?[] b) { return a; }", new DiagnosticBag.Builder());

        function.FunctionSymbol.Parameters[0].Type.IsNullableValueType.Should().BeTrue();
        function.FunctionSymbol.Parameters[1].Type.IsArray.Should().BeTrue();
    }

    [Fact]
    public void NullableMembersAreExposedAsClrMembers()
    {
        var diagnosticBuilder = new DiagnosticBag.Builder();
        var block = TestUtils.BindStatement<BoundBlockStatement>(
            "{ const int? a = 1; const bool h = a.HasValue; const int v = a.Value; const int d = a.GetValueOrDefault(); const int e = a.GetValueOrDefault(5); }",
            diagnosticBuilder);

        diagnosticBuilder.Build().Should().BeEmpty();
        block.Statements.Should().HaveCount(5);
    }

    [Theory]
    [InlineData("const int? a = 1; const int b = 2; a + b;")]
    [InlineData("const int? a = 1; const int b = 2; b + a;")]
    [InlineData("const int? a = 1; a + a;")]
    [InlineData("const int? a = 1; const int b = 2; a - b;")]
    [InlineData("const int? a = 1; a * a;")]
    [InlineData("const int? a = 1; a / a;")]
    [InlineData("const int? a = 1; const int b = 2; a < b;")]
    [InlineData("const int? a = 1; a <= a;")]
    [InlineData("const int? a = 1; a > a;")]
    [InlineData("const int? a = 1; a >= a;")]
    [InlineData("const int? a = 1; a == a;")]
    [InlineData("const int? a = 1; const int b = 2; a != b;")]
    [InlineData("const int? a = 1; -a;")]
    [InlineData("const int? a = 1; +a;")]
    [InlineData("const int? a = 1; ~a;")]
    [InlineData("const bool? b = true; !b;")]
    [InlineData("const bool? b = true; b && true;")]
    [InlineData("const bool? b = true; true || b;")]
    [InlineData("const bool? b = true; b && b;")]
    [InlineData("let int? a = 1; a += 1;")]
    [InlineData("let int? a = 1; a -= a;")]
    [InlineData("let int? a = 1; let int b = 2; b *= a;")]
    [InlineData("let int? a = 1; a /= 2;")]
    [InlineData("const int? a = 1; \"s\" + a;")]
    public void OperatorsAreNeverLiftedToNullableTypes(string statements)
    {
        var diagnosticBuilder = new DiagnosticBag.Builder();
        TestUtils.BindStatement<BoundBlockStatement>("{ " + statements + " }", diagnosticBuilder);

        var diagnostic = diagnosticBuilder.Build().Should().ContainSingle().Subject;
        diagnostic.ErrorCode.Should().Be(ErrorCode.UnsupportedOperator);
        diagnostic.Level.Should().Be(DiagnosticLevel.Error);
    }

    [Theory]
    [InlineData("const bool? b = true; if b { }")]
    [InlineData("const bool? b = true; unless b { }")]
    [InlineData("const bool? b = true; if true { } else if b { }")]
    [InlineData("const bool? b = true; unless true { } else unless b { }")]
    [InlineData("const bool? b = true; while b { }")]
    [InlineData("const bool? b = true; until b { }")]
    public void NullableBooleanIsNeverAValidCondition(string statements)
    {
        var diagnosticBuilder = new DiagnosticBag.Builder();
        TestUtils.BindStatement<BoundBlockStatement>("{ " + statements + " }", diagnosticBuilder);

        var diagnostic = diagnosticBuilder.Build().Should().ContainSingle().Subject;
        diagnostic.ErrorCode.Should().Be(ErrorCode.TypeMismatch);
        diagnostic.Message.Should().Contain("bool");
    }

    [Theory]
    [InlineData("const long? x = 0;", ErrorCode.TypeMismatch)]
    [InlineData("const int? x = 1L;", ErrorCode.TypeMismatch)]
    [InlineData("const int? x = true;", ErrorCode.TypeMismatch)]
    [InlineData("const long? x = 1.5;", ErrorCode.TypeMismatch)]
    public void InvalidNullableUsesAreReported(string statements, ErrorCode expectedErrorCode)
    {
        var diagnosticBuilder = new DiagnosticBag.Builder();
        TestUtils.BindStatement<BoundBlockStatement>("{ " + statements + " }", diagnosticBuilder);

        var diagnostics = diagnosticBuilder.Build();
        diagnostics.Should().NotBeEmpty();
        diagnostics.Should().OnlyContain(d => d.Level == DiagnosticLevel.Error);
        diagnostics.Should().Contain(d => d.ErrorCode == expectedErrorCode);
    }

    [Theory]
    [InlineData("let int? x = 1; let int y = 2; x = y; y = x;", ErrorCode.TypeMismatch)]
    [InlineData("let long? x = 1L; x = 1;", ErrorCode.TypeMismatch)]
    [InlineData("let int?[] xs = new int?[1]; xs[0] = 1L;", ErrorCode.TypeMismatch)]
    public void InvalidAssignmentsToNullableTargetsAreReported(string statements, ErrorCode expectedErrorCode)
    {
        var diagnosticBuilder = new DiagnosticBag.Builder();
        TestUtils.BindStatement<BoundBlockStatement>("{ " + statements + " }", diagnosticBuilder);

        diagnosticBuilder.Build().Should().Contain(d => d.ErrorCode == expectedErrorCode && d.Level == DiagnosticLevel.Error);
    }

    [Theory]
    [InlineData("long? F() { return 1; }", ErrorCode.TypeMismatch)]
    [InlineData("int? F() { return 1L; }", ErrorCode.TypeMismatch)]
    [InlineData("int F(int? a) { return a; }", ErrorCode.TypeMismatch)]
    [InlineData("int? F(int a) { return a + a; } int G(int? a) { return a.Value; } int? H(int? a, int b) { return a + b; }", ErrorCode.UnsupportedOperator)]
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
    [InlineData("a + b;")]
    [InlineData("b + a;")]
    [InlineData("a + a;")]
    [InlineData("a - b;")]
    [InlineData("a * a;")]
    [InlineData("a / a;")]
    [InlineData("a < b;")]
    [InlineData("a <= a;")]
    [InlineData("a > a;")]
    [InlineData("a >= a;")]
    [InlineData("a == a;")]
    [InlineData("a != b;")]
    [InlineData("-a;")]
    [InlineData("+a;")]
    [InlineData("~a;")]
    [InlineData("!c;")]
    [InlineData("c && true;")]
    [InlineData("true || c;")]
    [InlineData("c && c;")]
    [InlineData("a += 1;")]
    [InlineData("a -= a;")]
    [InlineData("b *= a;")]
    [InlineData("a /= 2;")]
    [InlineData("\"s\" + a;")]
    public void OperatorsAreNeverLiftedToNullableOperands(string statements)
    {
        var diagnosticBuilder = new DiagnosticBag.Builder();
        TestUtils.BindModule("void F(int? a, int b, bool? c) { " + statements + " } void Main() { }", diagnosticBuilder);

        var diagnostic = diagnosticBuilder.Build().Should().ContainSingle().Subject;
        diagnostic.ErrorCode.Should().Be(ErrorCode.UnsupportedOperator);
        diagnostic.Level.Should().Be(DiagnosticLevel.Error);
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
