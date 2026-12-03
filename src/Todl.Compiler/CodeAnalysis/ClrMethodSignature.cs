using System;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;

namespace Todl.Compiler.CodeAnalysis;

// Interim: revisit when generics and method overloads are properly implemented, where method symbols should replace it.
// The signature of a CLR method or constructor in the terms of its declaration: for a member of a constructed generic type,
// types are taken from the generic type definition so that type parameters stay open.
internal sealed record ClrMethodSignature(
    Type DeclaringType,
    string Name,
    bool IsStatic,
    Type ReturnType,
    ImmutableArray<Type> ParameterTypes)
{
    public bool IsGenericInstanceMember => DeclaringType.IsConstructedGenericType;

    public static ClrMethodSignature Of(MethodBase member)
    {
        var declaringType = member.DeclaringType;
        var declaration = declaringType.IsConstructedGenericType ? FindGenericDefinition(member, declaringType) : member;

        return new(
            declaringType,
            member.Name,
            member.IsStatic,
            declaration is MethodInfo methodInfo ? methodInfo.ReturnType : null,
            declaration.GetParameters().Select(p => p.ParameterType).ToImmutableArray());
    }

    private static MethodBase FindGenericDefinition(MethodBase member, Type constructedType)
    {
        const BindingFlags flags = BindingFlags.Public
            | BindingFlags.NonPublic
            | BindingFlags.Instance
            | BindingFlags.Static
            | BindingFlags.DeclaredOnly;

        var openType = constructedType.GetGenericTypeDefinition();

        return member is ConstructorInfo
            ? openType.GetConstructors(flags).Single(c => c.MetadataToken == member.MetadataToken)
            : openType.GetMethods(flags).Single(m => m.MetadataToken == member.MetadataToken);
    }
}
