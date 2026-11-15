namespace Smart.IO.ByteMapper.AspNetCore.Formatters;

using System;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Mvc.Formatters;

public sealed class ByteMapperInputFormatter : InputFormatter
{
    private readonly ByteMapperRegistry registry;
    private readonly ByteMapperFormatterOptions options;

    public ByteMapperInputFormatter(ByteMapperRegistry registry, ByteMapperFormatterOptions options)
    {
        this.registry = registry;
        this.options = options;

        foreach (var mediaType in options.SupportedMediaTypes)
        {
            SupportedMediaTypes.Add(mediaType);
        }
    }

    protected override bool CanReadType(Type type)
    {
        if (type.IsArray)
        {
            return registry.HasAnyBinding(type.GetElementType()!);
        }

        // IEnumerable<T>
        var enumElem = GetEnumerableElementType(type);
        if (enumElem is not null)
        {
            return registry.HasAnyBinding(enumElem);
        }

        return registry.HasAnyBinding(type);
    }

    public override bool CanRead(InputFormatterContext context)
    {
        if (!base.CanRead(context))
        {
            return false;
        }

        if (context.HttpContext.Items[ByteMapperConst.ProfileKey] is Type)
        {
            return true;
        }

        return registry.GetBinding(ResolveElementType(context.ModelType)) is not null;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Type is a well-known registered ByteMapper entity type; interface metadata is preserved by the source generator.")]
    private static Type? GetEnumerableElementType(Type type)
    {
        // IEnumerable<T>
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

    public override async Task<InputFormatterResult> ReadRequestBodyAsync(InputFormatterContext context)
    {
        var modelType = context.ModelType;
        var httpContext = context.HttpContext;
        var cancellationToken = httpContext.RequestAborted;
        var profile = httpContext.Items[ByteMapperConst.ProfileKey] as Type;

        if (modelType.IsArray)
        {
            var elementType = modelType.GetElementType()!;
            var binding = GetRequiredBinding(elementType, profile);
            var result = await ReadArrayAsync(binding, elementType, httpContext.Request.Body, cancellationToken).ConfigureAwait(false);
            return await InputFormatterResult.SuccessAsync(result).ConfigureAwait(false);
        }

        // IEnumerable<T>
        var enumElemType = GetEnumerableElementType(modelType);
        if (enumElemType is not null)
        {
            var binding = GetRequiredBinding(enumElemType, profile);
            var result = await ReadArrayAsync(binding, enumElemType, httpContext.Request.Body, cancellationToken).ConfigureAwait(false);
            return await InputFormatterResult.SuccessAsync(result).ConfigureAwait(false);
        }

        {
            var binding = GetRequiredBinding(modelType, profile);
            var result = await ReadSingleAsync(binding, httpContext.Request.Body, cancellationToken).ConfigureAwait(false);
            return await InputFormatterResult.SuccessAsync(result).ConfigureAwait(false);
        }
    }

    private ByteMapperBinding GetRequiredBinding(Type elementType, Type? profile)
    {
        var binding = profile is not null ? registry.GetBinding(elementType, profile) : registry.GetBinding(elementType);
        return binding ?? throw new InvalidOperationException($"No ByteMapperBinding registered for {elementType.FullName} (profile={(profile is null ? "default" : profile.FullName)}).");
    }

    private static Type ResolveElementType(Type type)
        => type.IsArray ? type.GetElementType()! : GetEnumerableElementType(type) ?? type;

    private static async ValueTask<object?> ReadSingleAsync(
        ByteMapperBinding binding,
        Stream body,
        CancellationToken cancellationToken)
    {
        var size = binding.Size;
        var buffer = ArrayPool<byte>.Shared.Rent(size);
        try
        {
            if (!await body.ReadExactAsync(buffer, size, cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            var target = binding.Factory();
            binding.Read(buffer.AsSpan(0, size), target);
            return target;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private async ValueTask<Array> ReadArrayAsync(
        ByteMapperBinding elementBinding,
        Type elementType,
        Stream body,
        CancellationToken cancellationToken)
    {
        var items = new List<object>();
        await body.ReadRecordsAsync(
            elementBinding.Size,
            options.BufferSize,
            (Items: items, Binding: elementBinding),
            static (s, mem) =>
            {
                var target = s.Binding.Factory();
                s.Binding.Read(mem.Span, target);
                s.Items.Add(target);
            },
            cancellationToken).ConfigureAwait(false);

        var array = CreateArrayInstance(elementType, items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            array.SetValue(items[i], i);
        }

        return array;
    }

    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "elementType is a registered ByteMapper entity type; array creation is safe at runtime.")]
    private static Array CreateArrayInstance(Type elementType, int count) => Array.CreateInstance(elementType, count);
}
