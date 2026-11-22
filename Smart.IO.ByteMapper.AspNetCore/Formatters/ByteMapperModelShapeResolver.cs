namespace Smart.IO.ByteMapper.AspNetCore.Formatters;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

internal sealed class ByteMapperModelShapeResolver
{
    private readonly ConcurrentDictionary<Type, ByteMapperModelShape> shapes = new();

    public ByteMapperModelShape Resolve(Type type) =>
        type.IsArray ? new ByteMapperModelShape(true, type.GetElementType()!) : shapes.GetOrAdd(type, Create);

    private static ByteMapperModelShape Create(Type type)
    {
        var elementType = GetEnumerableElementType(type);
        return elementType is null ? new ByteMapperModelShape(false, type) : new ByteMapperModelShape(true, elementType);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Type is a well-known registered ByteMapper entity type; interface metadata is preserved by the source generator.")]
    private static Type? GetEnumerableElementType(Type type)
    {
        if (type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(IEnumerable<>)))
        {
            return type.GetGenericArguments()[0];
        }

        // ReSharper disable once LoopCanBeConvertedToQuery
        foreach (var iface in type.GetInterfaces())
        {
            if (iface.IsGenericType && (iface.GetGenericTypeDefinition() == typeof(IEnumerable<>)))
            {
                return iface.GetGenericArguments()[0];
            }
        }

        return null;
    }
}
