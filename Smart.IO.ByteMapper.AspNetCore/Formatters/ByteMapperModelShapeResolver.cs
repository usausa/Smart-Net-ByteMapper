namespace Smart.IO.ByteMapper.AspNetCore.Formatters;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

internal sealed class ByteMapperModelShapeResolver(ByteMapperRegistry registry)
{
    private readonly ConcurrentDictionary<Type, ByteMapperModelShape> shapes = new();

    public ByteMapperModelShape Resolve(Type type) =>
        type.IsArray ? new ByteMapperModelShape(true, type.GetElementType()!, type.IsSZArray) : shapes.GetOrAdd(type, Create, registry);

    private static ByteMapperModelShape Create(Type type, ByteMapperRegistry registry)
    {
        var elementType = registry.HasAnyBinding(type) ? null : GetEnumerableElementType(type);
        return elementType is null
            ? new ByteMapperModelShape(false, type, false)
            : new ByteMapperModelShape(true, elementType, type.IsInstanceOfType(CreateArray(elementType, 0)));
    }

    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Used only by the MVC formatters. MVC does not support Native AOT.")]
    public static Array CreateArray(Type elementType, int count) => Array.CreateInstance(elementType, count);

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Used only by the MVC formatters. MVC does not support trimming.")]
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
