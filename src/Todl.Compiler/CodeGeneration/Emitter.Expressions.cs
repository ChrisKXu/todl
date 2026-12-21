using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Todl.Compiler.CodeAnalysis.Binding;
using Todl.Compiler.CodeAnalysis.Binding.BoundTree;
using Todl.Compiler.CodeAnalysis.Symbols;
using Todl.Compiler.CodeAnalysis.Syntax;
using MethodInfo = System.Reflection.MethodInfo;

namespace Todl.Compiler.CodeGeneration;

internal partial class Emitter
{
    internal partial class InstructionEmitter
    {
        private static readonly MethodInfo StringConcat2Method
            = typeof(string).GetMethod(nameof(string.Concat), new[] { typeof(string), typeof(string) });

        public void EmitExpression(BoundExpression boundExpression)
        {
            switch (boundExpression)
            {
                case BoundConstant boundConstant:
                    EmitConstant(boundConstant);
                    return;
                case BoundAssignmentExpression boundAssignmentExpression:
                    EmitAssignmentExpression(boundAssignmentExpression);
                    return;
                case BoundClrInvocationExpression boundClrInvocationExpression:
                    EmitClrInvocationExpression(boundClrInvocationExpression);
                    return;
                case BoundTodlInvocationExpression boundTodlInvocationExpression:
                    EmitTodlInvocationExpression(boundTodlInvocationExpression);
                    return;
                case BoundObjectCreationExpression boundObjectCreationExpression:
                    EmitObjectCreationExpression(boundObjectCreationExpression);
                    return;
                case BoundUnaryExpression boundUnaryExpression:
                    EmitUnaryExpression(boundUnaryExpression, true);
                    return;
                case BoundBinaryExpression boundBinaryExpression:
                    EmitBinaryExpression(boundBinaryExpression);
                    return;
                case BoundVariableExpression boundVariableExpression:
                    EmitVariableExpression(boundVariableExpression);
                    return;
                case BoundMemberAccessExpression boundMemberAccessExpression:
                    EmitMemberAccessExpression(boundMemberAccessExpression);
                    return;
                case BoundArrayCreationExpression boundArrayCreationExpression:
                    EmitArrayCreationExpression(boundArrayCreationExpression);
                    return;
                case BoundArrayLiteralExpression boundArrayLiteralExpression:
                    EmitArrayLiteralExpression(boundArrayLiteralExpression);
                    return;
                case BoundConversionExpression boundConversionExpression:
                    EmitConversionExpression(boundConversionExpression);
                    return;
                case BoundElementAccessExpression boundElementAccessExpression:
                    EmitElementReceiver(boundElementAccessExpression);
                    EmitExpression(boundElementAccessExpression.BoundIndexExpression);
                    EmitElementLoad(boundElementAccessExpression);
                    return;
                default:
                    throw new NotSupportedException($"Expression type {boundExpression.GetType().Name} is not supported.");
            }
        }

        private void EmitConversionExpression(BoundConversionExpression boundConversionExpression)
        {
            switch (boundConversionExpression.ConversionKind)
            {
                case ConversionKind.Identity:
                    EmitExpression(boundConversionExpression.Operand);
                    return;
                case ConversionKind.ImplicitNullable:
                    EmitExpression(boundConversionExpression.Operand);
                    EmitNullableWrap((ClrTypeSymbol)boundConversionExpression.ResultType);
                    return;
                default:
                    throw new NotSupportedException($"Conversion kind {boundConversionExpression.ConversionKind} is not supported.");
            }
        }

        private void EmitConstant(BoundConstant boundConstant)
        {
            if (boundConstant.Value is ConstantNullableValue constantNullableValue)
            {
                if (constantNullableValue.HasValue)
                {
                    EmitConstantValue(constantNullableValue.Underlying);
                    EmitNullableWrap((ClrTypeSymbol)boundConstant.ResultType);
                }
                else
                {
                    EmitEmptyNullable(ResolveTypeReference((ClrTypeSymbol)boundConstant.ResultType));
                }

                return;
            }

            EmitConstantValue(boundConstant.Value);
        }

        private void EmitEmptyNullable(TypeReference nullableType)
        {
            var temp = NewTemp(nullableType);
            EmitLocalAddress(temp);
            ILProcessor.Emit(OpCodes.Initobj, nullableType);
            EmitLocalLoad(temp);
        }

        private void EmitNullableWrap(ClrTypeSymbol nullableType)
            => ILProcessor.Emit(OpCodes.Newobj, ImportMethodReference(nullableType.ClrType.GetConstructors().Single()));

        private void EmitConstantValue(ConstantValue value)
        {
            switch (value)
            {
                case ConstantNullValue:
                    ILProcessor.Emit(OpCodes.Ldnull);
                    return;
                case ConstantStringValue constantStringValue:
                    ILProcessor.Emit(OpCodes.Ldstr, constantStringValue.StringValue);
                    return;
                case ConstantBooleanValue constantBooleanValue:
                    EmitIntValue(constantBooleanValue.Int32Value);
                    return;
                case ConstantFloatValue constantFloatValue:
                    EmitFloatValue(constantFloatValue.FloatValue);
                    return;
                case ConstantDoubleValue constantDoubleValue:
                    EmitDoubleValue(constantDoubleValue.DoubleValue);
                    return;
                case ConstantInt32Value:
                case ConstantUInt32Value:
                    EmitIntValue(value.Int32Value);
                    return;
                case ConstantInt64Value:
                case ConstantUInt64Value:
                    EmitInt64Value(value.Int64Value);
                    return;
            }
        }

        private void EmitIntValue(int intValue)
        {
            var opCode = intValue switch
            {
                -1 => OpCodes.Ldc_I4_M1,
                0 => OpCodes.Ldc_I4_0,
                1 => OpCodes.Ldc_I4_1,
                2 => OpCodes.Ldc_I4_2,
                3 => OpCodes.Ldc_I4_3,
                4 => OpCodes.Ldc_I4_4,
                5 => OpCodes.Ldc_I4_5,
                6 => OpCodes.Ldc_I4_6,
                7 => OpCodes.Ldc_I4_7,
                8 => OpCodes.Ldc_I4_8,
                _ => OpCodes.Nop
            };

            if (opCode != OpCodes.Nop)
            {
                ILProcessor.Emit(opCode);
                return;
            }

            if (unchecked((sbyte)intValue) == intValue)
            {
                ILProcessor.Emit(OpCodes.Ldc_I4_S, unchecked((sbyte)intValue));
            }
            else
            {
                ILProcessor.Emit(OpCodes.Ldc_I4, intValue);
            }
        }

        private void EmitInt64Value(long longValue)
        {
            if (longValue >= int.MinValue && longValue <= int.MaxValue)
            {
                EmitIntValue(unchecked((int)longValue));
                ILProcessor.Emit(OpCodes.Conv_I8);
            }
            else if (longValue > int.MaxValue && longValue <= uint.MaxValue)
            {
                EmitIntValue(unchecked((int)longValue));
                ILProcessor.Emit(OpCodes.Conv_U8);
            }
            else
            {
                ILProcessor.Emit(OpCodes.Ldc_I8, longValue);
            }
        }

        private void EmitFloatValue(float floatValue)
        {
            ILProcessor.Emit(OpCodes.Ldc_R4, floatValue);
        }

        private void EmitDoubleValue(double doubleValue)
        {
            ILProcessor.Emit(OpCodes.Ldc_R8, doubleValue);
        }

        private void EmitClrInvocationExpression(BoundClrInvocationExpression boundClrInvocationExpression)
        {
            // The "this" reference must be on the stack ahead of the arguments for an
            // instance call - pushing arguments first leaves an invalid evaluation stack.
            if (!boundClrInvocationExpression.IsStatic)
            {
                EmitInstanceCallReceiver(boundClrInvocationExpression.BoundBaseExpression);
            }

            foreach (var argument in boundClrInvocationExpression.BoundArguments)
            {
                EmitExpression(argument);
            }

            var methodReference = ResolveMethodReference(boundClrInvocationExpression);
            ILProcessor.Emit(OpCodes.Call, methodReference);
        }

        // A value-type receiver (local or parameter) needs its managed pointer on the stack,
        // not its value, so the callee can be invoked with `call` against the struct in place.
        private void EmitInstanceCallReceiver(BoundExpression baseExpression)
        {
            switch ((baseExpression as BoundVariableExpression)?.Variable)
            {
                case (LocalVariableSymbol or ExceptionVariableSymbol) and var variableSymbol:
                    EmitLocalAddress(variableSymbol);
                    return;
                case ParameterSymbol parameterSymbol:
                    EmitParameterAddress(parameterSymbol);
                    return;
                default:
                    if (baseExpression.ResultType.IsReferenceType)
                    {
                        EmitExpression(baseExpression);
                        return;
                    }

                    // Not a local/parameter, so spill it to a temp local to make it addressable.
                    var temp = NewTemp(ResolveTypeReference(baseExpression.ResultType as ClrTypeSymbol));
                    EmitExpression(baseExpression);
                    EmitLocalStore(temp);
                    EmitLocalAddress(temp);
                    return;
            }
        }

        private void EmitObjectCreationExpression(BoundObjectCreationExpression boundObjectCreationExpression)
        {
            foreach (var argument in boundObjectCreationExpression.BoundArguments)
            {
                EmitExpression(argument);
            }

            var methodReference = ResolveMethodReference(boundObjectCreationExpression);
            ILProcessor.Emit(OpCodes.Newobj, methodReference);
        }

        private void EmitBinaryExpression(BoundBinaryExpression boundBinaryExpression)
        {
            EmitExpression(boundBinaryExpression.Left);
            EmitExpression(boundBinaryExpression.Right);
            EmitBinaryOperator(boundBinaryExpression.Operator);
        }

        private void EmitBinaryOperator(BoundBinaryOperator binaryOperator)
        {
            switch (binaryOperator.BoundBinaryOperatorKind)
            {
                case BoundBinaryOperatorKind.Equality:
                    ILProcessor.Emit(OpCodes.Ceq);
                    return;
                case BoundBinaryOperatorKind.Inequality:
                    // left != right ==> (left == right) == 0
                    ILProcessor.Emit(OpCodes.Ceq);
                    ILProcessor.Emit(OpCodes.Ldc_I4_0);
                    ILProcessor.Emit(OpCodes.Ceq);
                    return;
                case BoundBinaryOperatorKind.Comparison:
                    // BoundBinaryOperatorKind.Comparison covers all four relational operators;
                    // the actual operator survives on Operator.SyntaxKind. `<=`/`>=` have no
                    // dedicated CIL opcode, so they're the negation of the strict opposite.
                    switch (binaryOperator.SyntaxKind)
                    {
                        case SyntaxKind.LessThanToken:
                            ILProcessor.Emit(OpCodes.Clt);
                            return;
                        case SyntaxKind.GreaterThanToken:
                            ILProcessor.Emit(OpCodes.Cgt);
                            return;
                        case SyntaxKind.LessThanOrEqualsToken:
                            // left <= right ==> (left > right) == 0
                            ILProcessor.Emit(OpCodes.Cgt);
                            ILProcessor.Emit(OpCodes.Ldc_I4_0);
                            ILProcessor.Emit(OpCodes.Ceq);
                            return;
                        case SyntaxKind.GreaterThanOrEqualsToken:
                            // left >= right ==> (left < right) == 0
                            ILProcessor.Emit(OpCodes.Clt);
                            ILProcessor.Emit(OpCodes.Ldc_I4_0);
                            ILProcessor.Emit(OpCodes.Ceq);
                            return;
                        default:
                            throw new NotSupportedException($"{binaryOperator.SyntaxKind} is not a supported comparison operator");
                    }
                case BoundBinaryOperatorKind.LogicalAnd:
                    ILProcessor.Emit(OpCodes.And);
                    return;
                case BoundBinaryOperatorKind.LogicalOr:
                    ILProcessor.Emit(OpCodes.Or);
                    return;
                case BoundBinaryOperatorKind.NumericAddition:
                    ILProcessor.Emit(OpCodes.Add);
                    return;
                case BoundBinaryOperatorKind.NumericSubstraction:
                    ILProcessor.Emit(OpCodes.Sub);
                    return;
                case BoundBinaryOperatorKind.NumericMultiplication:
                    ILProcessor.Emit(OpCodes.Mul);
                    return;
                case BoundBinaryOperatorKind.NumericDivision:
                    // Only Int32 (signed) division is currently a supported binary operator, so
                    // Div (not Div_Un) matches every binder-resolved operand type today.
                    ILProcessor.Emit(OpCodes.Div);
                    return;
                case BoundBinaryOperatorKind.StringConcatenation:
                    ILProcessor.Emit(OpCodes.Call, AssemblyDefinition.MainModule.ImportReference(StringConcat2Method));
                    return;
                default:
                    throw new NotSupportedException($"{binaryOperator.BoundBinaryOperatorKind} is not a supported binary operator kind");
            }
        }

        private void EmitVariableExpression(BoundVariableExpression boundVariableExpression)
        {
            switch (boundVariableExpression.Variable)
            {
                case ParameterSymbol parameter:
                    var parameterDefinition = ILProcessor.Body.Method.Parameters.FirstOrDefault(p => p.Name.Equals(parameter.Name));
                    ILProcessor.Emit(OpCodes.Ldarg, parameterDefinition);
                    break;
                case LocalVariableSymbol or ExceptionVariableSymbol:
                    EmitLocalLoad(boundVariableExpression.Variable);
                    break;
                default:
                    throw new NotSupportedException($"{boundVariableExpression.Variable} is not supported");
            }
        }

        private void EmitLocalLoad(VariableSymbol localVariableSymbol)
        {
            var variableDefinition = Variables[localVariableSymbol];

            switch (variableDefinition.Index)
            {
                case 0:
                    ILProcessor.Emit(OpCodes.Ldloc_0);
                    return;
                case 1:
                    ILProcessor.Emit(OpCodes.Ldloc_1);
                    return;
                case 2:
                    ILProcessor.Emit(OpCodes.Ldloc_2);
                    return;
                case 3:
                    ILProcessor.Emit(OpCodes.Ldloc_3);
                    return;
                case < 0xFF:
                    ILProcessor.Emit(OpCodes.Ldloc_S, variableDefinition);
                    return;
                default:
                    ILProcessor.Emit(OpCodes.Ldloc, variableDefinition);
                    return;
            }
        }

        private void EmitLocalAddress(VariableSymbol localVariableSymbol)
        {
            if (localVariableSymbol.Type.IsReferenceType)
            {
                EmitLocalLoad(localVariableSymbol);
                return;
            }

            var variableDefinition = Variables[localVariableSymbol];
            if (variableDefinition.Index < 0xFF)
            {
                ILProcessor.Emit(OpCodes.Ldloca_S, variableDefinition);
            }
            else
            {
                ILProcessor.Emit(OpCodes.Ldloca, variableDefinition);
            }
        }

        private void EmitParameterAddress(ParameterSymbol parameterSymbol)
        {
            if (parameterSymbol.Type.IsReferenceType)
            {
                ILProcessor.Emit(OpCodes.Ldarg, Parameters[parameterSymbol]);
                return;
            }

            var parameterDefinition = Parameters[parameterSymbol];
            if (parameterDefinition.Index < 0xFF)
            {
                ILProcessor.Emit(OpCodes.Ldarga_S, parameterDefinition);
            }
            else
            {
                ILProcessor.Emit(OpCodes.Ldarga, parameterDefinition);
            }
        }

        private void EmitTodlInvocationExpression(BoundTodlInvocationExpression boundTodlInvocationExpression)
        {
            // BoundArguments is a name-keyed dictionary; its enumeration order is not guaranteed
            // to match declaration order, but positional argument pushes onto the stack must -
            // walk the function's declared parameter order instead of the dictionary's.
            foreach (var parameterName in boundTodlInvocationExpression.FunctionSymbol.OrderedParameterNames)
            {
                EmitExpression(boundTodlInvocationExpression.BoundArguments[parameterName]);
            }

            var methodReference = ResolveMethodReference(boundTodlInvocationExpression);
            ILProcessor.Emit(OpCodes.Call, methodReference);
        }

        private void EmitUnaryExpression(BoundUnaryExpression boundUnaryExpression, bool emitSideEffect)
        {
            var boundUnaryOperatorKind = boundUnaryExpression.Operator.BoundUnaryOperatorKind;
            EmitUnaryExpressionCore(boundUnaryExpression.Operand, boundUnaryOperatorKind);
        }

        private void EmitUnaryExpressionCore(BoundExpression operand, BoundUnaryOperatorKind boundUnaryOperatorKind)
        {
            EmitExpression(operand);

            switch (boundUnaryOperatorKind.GetOperationKind())
            {
                case BoundUnaryOperatorKind.UnaryMinus:
                    if (boundUnaryOperatorKind.GetOperandKind() == BoundUnaryOperatorKind.UInt)
                    {
                        ILProcessor.Emit(OpCodes.Conv_U8);
                    }
                    ILProcessor.Emit(OpCodes.Neg);
                    return;
                case BoundUnaryOperatorKind.BitwiseComplement:
                    ILProcessor.Emit(OpCodes.Not);
                    return;
                case BoundUnaryOperatorKind.LogicalNegation:
                    // !a is emitted as (a == 0)
                    ILProcessor.Emit(OpCodes.Ldc_I4_0);
                    ILProcessor.Emit(OpCodes.Ceq);
                    return;
                default:
                    break;
            }
        }

        private void EmitMemberAccessExpression(BoundMemberAccessExpression boundMemberAccessExpression)
        {
            if (!boundMemberAccessExpression.IsStatic)
            {
                EmitMemberReceiver(boundMemberAccessExpression);
            }

            EmitMemberLoad(boundMemberAccessExpression);
        }

        private void EmitMemberLoad(BoundMemberAccessExpression boundMemberAccessExpression)
        {
            switch (boundMemberAccessExpression)
            {
                case BoundClrFieldAccessExpression boundClrFieldAccessExpression:
                    EmitClrFieldLoad(boundClrFieldAccessExpression);
                    return;
                case BoundClrPropertyAccessExpression boundClrPropertyAccessExpression:
                    EmitClrPropertyLoad(boundClrPropertyAccessExpression);
                    return;
                default:
                    throw new NotSupportedException($"Member access type {boundMemberAccessExpression.GetType().Name} is not supported.");
            }
        }

        private void EmitMemberStore(BoundMemberAccessExpression boundMemberAccessExpression)
        {
            switch (boundMemberAccessExpression)
            {
                case BoundClrFieldAccessExpression boundClrFieldAccessExpression:
                    EmitClrFieldStore(boundClrFieldAccessExpression);
                    return;
                case BoundClrPropertyAccessExpression boundClrPropertyAccessExpression:
                    EmitClrPropertyStore(boundClrPropertyAccessExpression);
                    return;
                default:
                    throw new NotSupportedException($"Member access type {boundMemberAccessExpression.GetType().Name} is not supported.");
            }
        }

        private void EmitClrFieldLoad(BoundClrFieldAccessExpression boundClrFieldAccessExpression)
        {
            var fieldReference = AssemblyDefinition.MainModule.ImportReference(boundClrFieldAccessExpression.FieldInfo);
            fieldReference.FieldType = ResolveTypeReference(boundClrFieldAccessExpression.ResultType as ClrTypeSymbol);
            var opCode = boundClrFieldAccessExpression.IsStatic ? OpCodes.Ldsfld : OpCodes.Ldfld;
            ILProcessor.Emit(opCode, fieldReference);
        }

        private void EmitClrFieldStore(BoundClrFieldAccessExpression boundClrFieldAccessExpression)
        {
            var fieldReference = AssemblyDefinition.MainModule.ImportReference(boundClrFieldAccessExpression.FieldInfo);
            fieldReference.FieldType = ResolveTypeReference(boundClrFieldAccessExpression.ResultType as ClrTypeSymbol);
            var opCode = boundClrFieldAccessExpression.IsStatic ? OpCodes.Stsfld : OpCodes.Stfld;
            ILProcessor.Emit(opCode, fieldReference);
        }

        private void EmitMemberReceiver(BoundMemberAccessExpression boundMemberAccessExpression)
        {
            if (boundMemberAccessExpression is BoundClrPropertyAccessExpression)
            {
                EmitInstanceCallReceiver(boundMemberAccessExpression.BoundBaseExpression);
            }
            else
            {
                EmitExpression(boundMemberAccessExpression.BoundBaseExpression);
            }
        }

        private void EmitElementReceiver(BoundElementAccessExpression boundElementAccessExpression)
        {
            if (boundElementAccessExpression is BoundIndexerAccessExpression)
            {
                EmitInstanceCallReceiver(boundElementAccessExpression.BoundBaseExpression);
            }
            else
            {
                EmitExpression(boundElementAccessExpression.BoundBaseExpression);
            }
        }

        // Struct receivers are passed by address, so use `call`; accessors declared on a
        // reference type or interface need `constrained.` + `callvirt`.
        private void EmitAccessorCall(MethodInfo accessor, BoundExpression receiver, MethodReference methodReference)
        {
            if (accessor.IsStatic || receiver.ResultType.IsReferenceType)
            {
                ILProcessor.Emit(accessor.IsStatic ? OpCodes.Call : OpCodes.Callvirt, methodReference);
            }
            else if (accessor.DeclaringType.IsValueType)
            {
                ILProcessor.Emit(OpCodes.Call, methodReference);
            }
            else
            {
                ILProcessor.Emit(OpCodes.Constrained, ResolveTypeReference(receiver.ResultType as ClrTypeSymbol));
                ILProcessor.Emit(OpCodes.Callvirt, methodReference);
            }
        }

        private void EmitClrPropertyLoad(BoundClrPropertyAccessExpression boundClrPropertyAccessExpression)
        {
            var methodReference = ImportMethodReference(boundClrPropertyAccessExpression.GetMethod);
            EmitAccessorCall(boundClrPropertyAccessExpression.GetMethod, boundClrPropertyAccessExpression.BoundBaseExpression, methodReference);
        }

        private void EmitClrPropertyStore(BoundClrPropertyAccessExpression boundClrPropertyAccessExpression)
        {
            var methodReference = ImportMethodReference(boundClrPropertyAccessExpression.SetMethod);
            EmitAccessorCall(boundClrPropertyAccessExpression.SetMethod, boundClrPropertyAccessExpression.BoundBaseExpression, methodReference);
        }

        private void EmitStore(BoundExpression left, Action assignmentAction)
        {
            if (left is BoundMemberAccessExpression boundMemberAccessExpression
                && !boundMemberAccessExpression.IsStatic)
            {
                EmitMemberReceiver(boundMemberAccessExpression);
            }
            else if (left is BoundElementAccessExpression boundElementAccessExpression)
            {
                EmitElementReceiver(boundElementAccessExpression);
                EmitExpression(boundElementAccessExpression.BoundIndexExpression);
            }

            assignmentAction();

            switch (left)
            {
                case BoundVariableExpression boundVariableExpression:
                    switch (boundVariableExpression.Variable)
                    {
                        case LocalVariableSymbol or ExceptionVariableSymbol:
                            EmitLocalStore(Variables[boundVariableExpression.Variable]);
                            break;
                        case ParameterSymbol parameterSymbol:
                            EmitArgStore(Parameters[parameterSymbol]);
                            break;
                        default:
                            throw new NotSupportedException($"{boundVariableExpression.Variable} is not supported");
                    }
                    break;
                case BoundClrFieldAccessExpression boundClrFieldAccessExpression:
                    EmitClrFieldStore(boundClrFieldAccessExpression);
                    break;
                case BoundClrPropertyAccessExpression boundClrPropertyAccessExpression:
                    EmitClrPropertyStore(boundClrPropertyAccessExpression);
                    break;
                case BoundElementAccessExpression boundElementAccessExpression:
                    EmitElementStore(boundElementAccessExpression);
                    break;
            }
        }

        // Logic from https://github.com/dotnet/roslyn/blob/80b5e0207776a6dc911def62a6f7bcc3d3f7b33b/src/Compilers/Core/Portable/CodeGen/ILBuilderEmit.cs
        private void EmitLocalStore(VariableDefinition variableDefinition)
        {
            switch (variableDefinition.Index)
            {
                case 0:
                    ILProcessor.Emit(OpCodes.Stloc_0);
                    return;
                case 1:
                    ILProcessor.Emit(OpCodes.Stloc_1);
                    return;
                case 2:
                    ILProcessor.Emit(OpCodes.Stloc_2);
                    return;
                case 3:
                    ILProcessor.Emit(OpCodes.Stloc_3);
                    return;
                case < 0xFF:
                    ILProcessor.Emit(OpCodes.Stloc_S, variableDefinition);
                    return;
                default:
                    ILProcessor.Emit(OpCodes.Stloc, variableDefinition);
                    return;
            }
        }

        private void EmitArgStore(ParameterDefinition parameterDefinition)
        {
            if (parameterDefinition.Index < 0xFF)
            {
                ILProcessor.Emit(OpCodes.Starg_S, parameterDefinition);
            }
            else
            {
                ILProcessor.Emit(OpCodes.Starg, parameterDefinition);
            }
        }

        private void EmitAssignmentExpression(BoundAssignmentExpression boundAssignmentExpression)
        {
            var isInline = boundAssignmentExpression.Operator.SyntaxKind != SyntaxKind.EqualsToken;

            if (isInline && boundAssignmentExpression.Left is BoundElementAccessExpression elementAccess)
            {
                EmitElementCompoundAssignment(boundAssignmentExpression, elementAccess);
                return;
            }

            if (isInline && boundAssignmentExpression.Left is BoundMemberAccessExpression { IsStatic: false } memberAccess)
            {
                EmitMemberCompoundAssignment(boundAssignmentExpression, memberAccess);
                return;
            }

            EmitStore(boundAssignmentExpression.Left, () =>
            {
                // Inline operators (+=, -=, *=, /=) need the current value of the target
                // under the new one before applying the operator; plain `=` does not.
                if (isInline)
                {
                    EmitExpression(boundAssignmentExpression.Left);
                }

                EmitExpression(boundAssignmentExpression.Right);

                if (isInline)
                {
                    EmitBinaryOperator(boundAssignmentExpression.BinaryOperator);
                }
            });
        }

        // Returns an emitter for the receiver that evaluates it once. Variables are
        // re-addressed so struct mutations hit the variable, not a copy.
        private Action SpillReceiver(BoundExpression baseExpression)
        {
            if (!baseExpression.ResultType.IsReferenceType)
            {
                if (baseExpression is BoundVariableExpression { Variable: LocalVariableSymbol or ExceptionVariableSymbol or ParameterSymbol })
                {
                    return () => EmitInstanceCallReceiver(baseExpression);
                }

                var addressTemp = NewTemp(ResolveTypeReference(baseExpression.ResultType as ClrTypeSymbol));
                EmitExpression(baseExpression);
                EmitLocalStore(addressTemp);
                return () => EmitLocalAddress(addressTemp);
            }

            var temp = NewTemp(ResolveTypeReference(baseExpression.ResultType as ClrTypeSymbol));
            EmitExpression(baseExpression);
            EmitLocalStore(temp);
            return () => EmitLocalLoad(temp);
        }

        private void EmitMemberCompoundAssignment(
            BoundAssignmentExpression boundAssignmentExpression,
            BoundMemberAccessExpression memberAccess)
        {
            var emitReceiver = SpillReceiver(memberAccess.BoundBaseExpression);

            // Receiver for the store, then receiver for loading the current value.
            emitReceiver();
            emitReceiver();
            EmitMemberLoad(memberAccess);
            EmitExpression(boundAssignmentExpression.Right);
            EmitBinaryOperator(boundAssignmentExpression.BinaryOperator);
            EmitMemberStore(memberAccess);
        }

        private void EmitElementCompoundAssignment(
            BoundAssignmentExpression boundAssignmentExpression,
            BoundElementAccessExpression elementAccess)
        {
            var emitReceiver = SpillReceiver(elementAccess.BoundBaseExpression);
            var indexTemp = NewTemp(ResolveTypeReference(elementAccess.BoundIndexExpression.ResultType as ClrTypeSymbol));

            EmitExpression(elementAccess.BoundIndexExpression);
            EmitLocalStore(indexTemp);

            emitReceiver();
            EmitLocalLoad(indexTemp);
            emitReceiver();
            EmitLocalLoad(indexTemp);
            EmitElementLoad(elementAccess);
            EmitExpression(boundAssignmentExpression.Right);
            EmitBinaryOperator(boundAssignmentExpression.BinaryOperator);
            EmitElementStore(elementAccess);
        }

        private VariableDefinition NewTemp(TypeReference typeReference)
        {
            ILProcessor.Body.InitLocals = true;
            var temp = new VariableDefinition(typeReference);
            ILProcessor.Body.Variables.Add(temp);
            return temp;
        }

        private void EmitLocalAddress(VariableDefinition variableDefinition)
        {
            ILProcessor.Emit(variableDefinition.Index < 0xFF ? OpCodes.Ldloca_S : OpCodes.Ldloca, variableDefinition);
        }

        private void EmitLocalLoad(VariableDefinition variableDefinition)
        {
            switch (variableDefinition.Index)
            {
                case 0:
                    ILProcessor.Emit(OpCodes.Ldloc_0);
                    return;
                case 1:
                    ILProcessor.Emit(OpCodes.Ldloc_1);
                    return;
                case 2:
                    ILProcessor.Emit(OpCodes.Ldloc_2);
                    return;
                case 3:
                    ILProcessor.Emit(OpCodes.Ldloc_3);
                    return;
                case < 0xFF:
                    ILProcessor.Emit(OpCodes.Ldloc_S, variableDefinition);
                    return;
                default:
                    ILProcessor.Emit(OpCodes.Ldloc, variableDefinition);
                    return;
            }
        }

        private TypeReference ResolveElementTypeReference(TypeSymbol arrayType)
            => ResolveTypeReference(Compilation.ClrTypeCache.Resolve(((ClrTypeSymbol)arrayType).ClrType.GetElementType()));

        private void EmitArrayCreationExpression(BoundArrayCreationExpression boundArrayCreationExpression)
        {
            EmitExpression(boundArrayCreationExpression.BoundLengthExpression);
            ILProcessor.Emit(OpCodes.Newarr, ResolveElementTypeReference(boundArrayCreationExpression.ResultType));
        }

        private void EmitArrayLiteralExpression(BoundArrayLiteralExpression boundArrayLiteralExpression)
        {
            var elementType = ((ClrTypeSymbol)boundArrayLiteralExpression.ResultType).ClrType.GetElementType();
            var elementTypeReference = ResolveElementTypeReference(boundArrayLiteralExpression.ResultType);

            EmitIntValue(boundArrayLiteralExpression.BoundElements.Length);
            ILProcessor.Emit(OpCodes.Newarr, elementTypeReference);

            for (var i = 0; i < boundArrayLiteralExpression.BoundElements.Length; ++i)
            {
                ILProcessor.Emit(OpCodes.Dup);
                EmitIntValue(i);
                EmitExpression(boundArrayLiteralExpression.BoundElements[i]);
                EmitStelem(Compilation.ClrTypeCache.Resolve(elementType), elementTypeReference);
            }
        }

        private void EmitElementLoad(BoundElementAccessExpression boundElementAccessExpression)
        {
            switch (boundElementAccessExpression)
            {
                case BoundArrayElementAccessExpression:
                    var elementType = ((ClrTypeSymbol)boundElementAccessExpression.BoundBaseExpression.ResultType).ClrType.GetElementType();
                    EmitLdelem(Compilation.ClrTypeCache.Resolve(elementType), ResolveElementTypeReference(boundElementAccessExpression.BoundBaseExpression.ResultType));
                    return;
                case BoundIndexerAccessExpression boundIndexerAccessExpression:
                    EmitIndexerCall(boundIndexerAccessExpression, boundIndexerAccessExpression.GetMethod);
                    return;
                default:
                    throw new NotSupportedException($"Expression type {boundElementAccessExpression.GetType().Name} is not supported.");
            }
        }

        private void EmitElementStore(BoundElementAccessExpression boundElementAccessExpression)
        {
            switch (boundElementAccessExpression)
            {
                case BoundArrayElementAccessExpression:
                    var elementType = ((ClrTypeSymbol)boundElementAccessExpression.BoundBaseExpression.ResultType).ClrType.GetElementType();
                    EmitStelem(Compilation.ClrTypeCache.Resolve(elementType), ResolveElementTypeReference(boundElementAccessExpression.BoundBaseExpression.ResultType));
                    return;
                case BoundIndexerAccessExpression boundIndexerAccessExpression:
                    EmitIndexerCall(boundIndexerAccessExpression, boundIndexerAccessExpression.SetMethod);
                    return;
                default:
                    throw new NotSupportedException($"Expression type {boundElementAccessExpression.GetType().Name} is not supported.");
            }
        }

        private void EmitIndexerCall(BoundIndexerAccessExpression boundIndexerAccessExpression, MethodInfo methodInfo)
        {
            var methodReference = ImportMethodReference(methodInfo);
            EmitAccessorCall(methodInfo, boundIndexerAccessExpression.BoundBaseExpression, methodReference);
        }

        private void EmitLdelem(ClrTypeSymbol elementType, TypeReference elementTypeReference)
        {
            switch (elementType.SpecialType)
            {
                case SpecialType.ClrSByte:
                    ILProcessor.Emit(OpCodes.Ldelem_I1);
                    return;
                case SpecialType.ClrBoolean:
                case SpecialType.ClrByte:
                    ILProcessor.Emit(OpCodes.Ldelem_U1);
                    return;
                case SpecialType.ClrInt16:
                    ILProcessor.Emit(OpCodes.Ldelem_I2);
                    return;
                case SpecialType.ClrUInt16:
                case SpecialType.ClrChar:
                    ILProcessor.Emit(OpCodes.Ldelem_U2);
                    return;
                case SpecialType.ClrInt32:
                    ILProcessor.Emit(OpCodes.Ldelem_I4);
                    return;
                case SpecialType.ClrUInt32:
                    ILProcessor.Emit(OpCodes.Ldelem_U4);
                    return;
                case SpecialType.ClrInt64:
                case SpecialType.ClrUInt64:
                    ILProcessor.Emit(OpCodes.Ldelem_I8);
                    return;
                case SpecialType.ClrFloat:
                    ILProcessor.Emit(OpCodes.Ldelem_R4);
                    return;
                case SpecialType.ClrDouble:
                    ILProcessor.Emit(OpCodes.Ldelem_R8);
                    return;
                default:
                    if (elementType.IsReferenceType)
                    {
                        ILProcessor.Emit(OpCodes.Ldelem_Ref);
                    }
                    else
                    {
                        ILProcessor.Emit(OpCodes.Ldelem_Any, elementTypeReference);
                    }
                    return;
            }
        }

        private void EmitStelem(ClrTypeSymbol elementType, TypeReference elementTypeReference)
        {
            switch (elementType.SpecialType)
            {
                case SpecialType.ClrSByte:
                case SpecialType.ClrByte:
                case SpecialType.ClrBoolean:
                    ILProcessor.Emit(OpCodes.Stelem_I1);
                    return;
                case SpecialType.ClrInt16:
                case SpecialType.ClrUInt16:
                case SpecialType.ClrChar:
                    ILProcessor.Emit(OpCodes.Stelem_I2);
                    return;
                case SpecialType.ClrInt32:
                case SpecialType.ClrUInt32:
                    ILProcessor.Emit(OpCodes.Stelem_I4);
                    return;
                case SpecialType.ClrInt64:
                case SpecialType.ClrUInt64:
                    ILProcessor.Emit(OpCodes.Stelem_I8);
                    return;
                case SpecialType.ClrFloat:
                    ILProcessor.Emit(OpCodes.Stelem_R4);
                    return;
                case SpecialType.ClrDouble:
                    ILProcessor.Emit(OpCodes.Stelem_R8);
                    return;
                default:
                    if (elementType.IsReferenceType)
                    {
                        ILProcessor.Emit(OpCodes.Stelem_Ref);
                    }
                    else
                    {
                        ILProcessor.Emit(OpCodes.Stelem_Any, elementTypeReference);
                    }
                    return;
            }
        }
    }
}
