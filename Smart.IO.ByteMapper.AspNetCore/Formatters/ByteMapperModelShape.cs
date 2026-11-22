namespace Smart.IO.ByteMapper.AspNetCore.Formatters;

using System;

internal readonly struct ByteMapperModelShape(bool isCollection, Type elementType)
{
    public bool IsCollection { get; } = isCollection;

    public Type ElementType { get; } = elementType;
}
