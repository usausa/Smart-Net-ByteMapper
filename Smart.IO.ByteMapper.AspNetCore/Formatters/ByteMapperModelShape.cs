namespace Smart.IO.ByteMapper.AspNetCore.Formatters;

using System;

internal readonly struct ByteMapperModelShape(bool isCollection, Type elementType, bool isArrayAssignable)
{
    public bool IsCollection { get; } = isCollection;

    public Type ElementType { get; } = elementType;

    public bool IsArrayAssignable { get; } = isArrayAssignable;
}
