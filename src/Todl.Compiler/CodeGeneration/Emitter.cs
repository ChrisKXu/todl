using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Todl.Compiler.CodeAnalysis;
using Todl.Compiler.CodeAnalysis.Binding.BoundTree;
using Todl.Compiler.CodeAnalysis.Symbols;
using MethodBase = System.Reflection.MethodBase;

namespace Todl.Compiler.CodeGeneration;

internal partial class Emitter
{
    public Emitter Parent { get; protected init; }

    public virtual Compilation Compilation
        => Parent?.Compilation;

    public virtual AssemblyDefinition AssemblyDefinition
        => Parent?.AssemblyDefinition;

    public virtual BoundTodlTypeDefinition BoundTodlTypeDefinition
        => Parent?.BoundTodlTypeDefinition;

    public virtual TypeDefinition TypeDefinition
        => Parent?.TypeDefinition;

    public virtual IDictionary<VariableSymbol, VariableDefinition> Variables
        => Parent?.Variables;

    public virtual IDictionary<ParameterSymbol, ParameterDefinition> Parameters
        => Parent?.Parameters;

    private TypeReference ResolveTypeReference(ClrTypeSymbol clrTypeSymbol)
    {
        var typeSystem = AssemblyDefinition.MainModule.TypeSystem;

        return clrTypeSymbol.SpecialType switch
        {
            SpecialType.ClrVoid => typeSystem.Void,
            SpecialType.ClrBoolean => typeSystem.Boolean,
            SpecialType.ClrByte => typeSystem.Byte,
            SpecialType.ClrObject => typeSystem.Object,
            SpecialType.ClrChar => typeSystem.Char,
            SpecialType.ClrString => typeSystem.String,
            SpecialType.ClrInt32 => typeSystem.Int32,
            SpecialType.ClrUInt32 => typeSystem.UInt32,
            SpecialType.ClrInt64 => typeSystem.Int64,
            SpecialType.ClrUInt64 => typeSystem.UInt64,
            SpecialType.ClrFloat => typeSystem.Single,
            SpecialType.ClrDouble => typeSystem.Double,
            _ => ResolveComplexTypeReference(clrTypeSymbol.ClrType)
        };
    }

    // MetadataLoadContext-sourced primitives import as CLASS<TypeRef> instead of intrinsic
    // element types, which the runtime rejects; route composite constituents back through
    // ResolveTypeReference so primitives hit the SpecialType fast path.
    private TypeReference ResolveComplexTypeReference(Type clrType)
        => ClrTypeShape.Of(clrType) switch
        {
            ClrTypeShape.GenericParameterShape parameter
                => CreateTypeGenericParameter(parameter.Position),
            ClrTypeShape.ArrayShape array
                => array.IsSzArray
                    ? new ArrayType(ResolveConstituentTypeReference(array.ElementType))
                    : new ArrayType(ResolveConstituentTypeReference(array.ElementType), array.Rank),
            ClrTypeShape.ByRefShape byRef
                => new ByReferenceType(ResolveConstituentTypeReference(byRef.ElementType)),
            ClrTypeShape.ConstructedShape constructed
                => CreateGenericInstanceType(constructed),
            ClrTypeShape.PlainShape plain
                => AssemblyDefinition.MainModule.ImportReference(plain.Type),
            _ => throw new NotSupportedException()
        };

    private GenericParameter CreateTypeGenericParameter(int position)
    {
        var owner = new TypeReference(string.Empty, string.Empty, AssemblyDefinition.MainModule, scope: null);

        for (var i = 0; i <= position; ++i)
        {
            owner.GenericParameters.Add(new GenericParameter(owner));
        }

        return owner.GenericParameters[position];
    }

    private TypeReference ResolveConstituentTypeReference(Type clrType)
        => clrType.ContainsGenericParameters
            ? ResolveComplexTypeReference(clrType)
            : ResolveTypeReference(Compilation.ClrTypeCache.Resolve(clrType));

    private GenericInstanceType CreateGenericInstanceType(ClrTypeShape.ConstructedShape constructed)
    {
        var genericInstanceType = new GenericInstanceType(AssemblyDefinition.MainModule.ImportReference(constructed.Definition));

        foreach (var typeArgument in constructed.Arguments)
        {
            genericInstanceType.GenericArguments.Add(ResolveConstituentTypeReference(typeArgument));
        }

        return genericInstanceType;
    }

    // The reflection importer closes primitives over metadata-style references; rebuild them with intrinsic element types.
    private MethodReference ImportMethodReference(MethodBase methodBase)
    {
        var signature = ClrMethodSignature.Of(methodBase);

        if (signature.IsGenericInstanceMember)
        {
            return CreateGenericInstanceMethodReference(signature);
        }

        var methodReference = AssemblyDefinition.MainModule.ImportReference(methodBase);

        for (var i = 0; i != methodReference.Parameters.Count; ++i)
        {
            methodReference.Parameters[i].ParameterType = ResolveConstituentTypeReference(signature.ParameterTypes[i]);
        }

        if (signature.ReturnType is not null)
        {
            methodReference.ReturnType = ResolveConstituentTypeReference(signature.ReturnType);
        }

        return methodReference;
    }

    // The reflection importer cannot resolve members of generic instances on a MetadataLoadContext.
    private MethodReference CreateGenericInstanceMethodReference(ClrMethodSignature signature)
    {
        var returnType = signature.ReturnType is null
            ? AssemblyDefinition.MainModule.TypeSystem.Void
            : ResolveConstituentTypeReference(signature.ReturnType);

        var methodReference = new MethodReference(signature.Name, returnType, ResolveComplexTypeReference(signature.DeclaringType))
        {
            HasThis = !signature.IsStatic
        };

        foreach (var parameterType in signature.ParameterTypes)
        {
            methodReference.Parameters.Add(new ParameterDefinition(ResolveConstituentTypeReference(parameterType)));
        }

        return methodReference;
    }

    private MethodReference ResolveMethodReference(BoundClrInvocationExpression boundClrInvocationExpression)
        => ImportMethodReference(boundClrInvocationExpression.MethodInfo);

    private MethodReference ResolveMethodReference(BoundObjectCreationExpression boundObjectCreationExpression)
        => ImportMethodReference(boundObjectCreationExpression.ConstructorInfo);

    protected virtual MethodReference ResolveMethodReference(BoundTodlInvocationExpression boundTodlInvocationExpression)
    {
        return Parent.ResolveMethodReference(boundTodlInvocationExpression);
    }

    public static AssemblyEmitter CreateAssemblyEmitter(Compilation compilation)
        => new(compilation);

    public TypeEmitter CreateTypeEmitter(BoundTodlTypeDefinition boundTodlTypeDefinition)
        => new(this, boundTodlTypeDefinition);

    internal sealed class AssemblyEmitter : Emitter
    {
        private readonly Compilation compilation;
        private readonly AssemblyDefinition assemblyDefinition;

        internal AssemblyEmitter(Compilation compilation)
        {
            this.compilation = compilation;

            var assemblyName = new AssemblyNameDefinition(compilation.AssemblyName, compilation.Version);
            var moduleParameters = new ModuleParameters
            {
                Kind = ModuleKind.Console,
                AssemblyResolver = CreateAssemblyResolver(compilation)
            };
            assemblyDefinition = AssemblyDefinition.CreateAssembly(assemblyName, compilation.AssemblyName, moduleParameters);
        }

        private static DefaultAssemblyResolver CreateAssemblyResolver(Compilation compilation)
        {
            var resolver = new DefaultAssemblyResolver();
            var directories = compilation.ClrTypeCache.Assemblies
                .Select(assembly => Path.GetDirectoryName(assembly.Location))
                .Where(directory => !string.IsNullOrEmpty(directory))
                .Distinct();

            foreach (var directory in directories)
            {
                resolver.AddSearchDirectory(directory);
            }

            return resolver;
        }

        public override Compilation Compilation => compilation;
        public override AssemblyDefinition AssemblyDefinition => assemblyDefinition;

        public AssemblyDefinition Emit()
        {
            foreach (var boundTodlTypeDefinition in Compilation.MainModule.Types)
            {
                var typeEmitter = CreateTypeEmitter(boundTodlTypeDefinition);
                var typeDefinition = typeEmitter.Emit();
                AssemblyDefinition.MainModule.Types.Add(typeDefinition);
            }

            return AssemblyDefinition;
        }
    }

    internal sealed class TypeEmitter : Emitter
    {
        private readonly Dictionary<FunctionSymbol, MethodDefinition> methodReferences = new();
        private readonly BoundTodlTypeDefinition boundTodlTypeDefinition;
        private readonly TypeDefinition typeDefinition;

        internal TypeEmitter(Emitter parent, BoundTodlTypeDefinition boundTodlTypeDefinition)
        {
            Parent = parent;
            this.boundTodlTypeDefinition = boundTodlTypeDefinition;

            typeDefinition = new TypeDefinition(
                @namespace: Compilation.AssemblyName,
                name: boundTodlTypeDefinition.Name,
                attributes: TypeAttributes.Class | TypeAttributes.Sealed | TypeAttributes.Abstract,
                baseType: AssemblyDefinition.MainModule.TypeSystem.Object);
        }

        public override BoundTodlTypeDefinition BoundTodlTypeDefinition => boundTodlTypeDefinition;
        public override TypeDefinition TypeDefinition => typeDefinition;

        public TypeDefinition Emit()
        {
            var functionMembers = BoundTodlTypeDefinition.BoundMembers.OfType<BoundFunctionMember>();
            var functionEmitters = new List<FunctionEmitter>();

            // Emit function reference first
            foreach (var functionMember in functionMembers)
            {
                var functionEmitter = CreateFunctionEmitter(functionMember);
                var methodDefinition = functionEmitter.MethodDefinition;
                functionEmitters.Add(functionEmitter);
                TypeDefinition.Methods.Add(methodDefinition);
                methodReferences[functionMember.FunctionSymbol] = methodDefinition;

                if (BoundTodlTypeDefinition is BoundEntryPointTypeDefinition entryPointType
                    && functionMember == entryPointType.EntryPointFunctionMember)
                {
                    AssemblyDefinition.EntryPoint = methodDefinition;
                }
            }

            // Emit function body
            functionEmitters.ForEach(e => e.Emit());

            return TypeDefinition;
        }

        public FunctionEmitter CreateFunctionEmitter(BoundFunctionMember boundFunctionMember)
            => new(this, boundFunctionMember);

        protected override MethodReference ResolveMethodReference(BoundTodlInvocationExpression boundTodlInvocationExpression)
            => methodReferences[boundTodlInvocationExpression.FunctionSymbol];
    }

    internal abstract partial class InstructionEmitter : Emitter
    {
        public abstract ILProcessor ILProcessor { get; }

        public override IDictionary<VariableSymbol, VariableDefinition> Variables { get; }
            = new Dictionary<VariableSymbol, VariableDefinition>();

        internal InstructionEmitter(Emitter parent)
        {
            Parent = parent;
        }
    }

    internal sealed partial class FunctionEmitter : InstructionEmitter
    {
        private readonly BoundFunctionMember boundFunctionMember;
        private readonly MethodDefinition methodDefinition;
        private readonly ILProcessor ilProcessor;

        internal FunctionEmitter(Emitter parent, BoundFunctionMember boundFunctionMember)
            : base(parent)
        {
            Parent = parent;
            this.boundFunctionMember = boundFunctionMember;

            var attributes = MethodAttributes.Static;
            attributes |= boundFunctionMember.IsPublic ? MethodAttributes.Public : MethodAttributes.Private;

            methodDefinition = new MethodDefinition(
                name: boundFunctionMember.FunctionSymbol.Name,
                attributes: attributes,
                returnType: ResolveTypeReference(boundFunctionMember.ReturnType as ClrTypeSymbol));

            foreach (var parameter in boundFunctionMember.FunctionSymbol.Parameters)
            {
                var paremeterDefinition = new ParameterDefinition(
                    name: parameter.Name,
                    attributes: ParameterAttributes.None,
                    parameterType: ResolveTypeReference(parameter.Type as ClrTypeSymbol));

                methodDefinition.Parameters.Add(paremeterDefinition);
                Parameters[parameter] = paremeterDefinition;
            }

            ilProcessor = methodDefinition.Body.GetILProcessor();
        }

        public MethodDefinition MethodDefinition => methodDefinition;
        public override ILProcessor ILProcessor => ilProcessor;
        public override IDictionary<ParameterSymbol, ParameterDefinition> Parameters { get; }
            = new Dictionary<ParameterSymbol, ParameterDefinition>();

        public MethodDefinition Emit()
        {
            var epilogue = ILProcessor.Create(OpCodes.Nop);
            VariableDefinition returnLocal = null;

            if (methodDefinition.ReturnType.MetadataType != MetadataType.Void)
            {
                returnLocal = new VariableDefinition(methodDefinition.ReturnType);
                methodDefinition.Body.Variables.Add(returnLocal);
            }

            ConfigureReturn(epilogue, returnLocal);
            EmitStatement(boundFunctionMember.Body);

            EmitReturnEpilogue();
            return methodDefinition;
        }
    }
}
