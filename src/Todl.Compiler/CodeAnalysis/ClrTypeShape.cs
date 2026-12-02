using System;
using System.Collections.Generic;

namespace Todl.Compiler.CodeAnalysis;

// Interim reflection-level classification; revisit when generics are properly implemented, where type symbols should replace it.
internal abstract record ClrTypeShape
{
    public sealed record PlainShape(Type Type) : ClrTypeShape;

    public sealed record GenericParameterShape(int Position) : ClrTypeShape;

    public sealed record ArrayShape(Type ElementType, int Rank, bool IsSzArray) : ClrTypeShape;

    public sealed record ByRefShape(Type ElementType) : ClrTypeShape;

    public sealed record ConstructedShape(Type Definition, IReadOnlyList<Type> Arguments) : ClrTypeShape;

    public static ClrTypeShape Of(Type type)
    {
        if (type.IsGenericParameter)
        {
            return new GenericParameterShape(type.GenericParameterPosition);
        }

        if (type.IsByRef)
        {
            return new ByRefShape(type.GetElementType());
        }

        if (type.IsArray)
        {
            return new ArrayShape(type.GetElementType(), type.GetArrayRank(), type.IsSZArray);
        }

        if (type.IsConstructedGenericType)
        {
            return new ConstructedShape(type.GetGenericTypeDefinition(), type.GetGenericArguments());
        }

        return new PlainShape(type);
    }
}
