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
    private readonly ByteMapperModelShapeResolver shapes = new();

    public ByteMapperInputFormatter(ByteMapperRegistry registry, ByteMapperFormatterOptions options)
    {
        this.registry = registry;
        this.options = options;

        foreach (var mediaType in options.SupportedMediaTypes)
        {
            SupportedMediaTypes.Add(mediaType);
        }
    }

    protected override bool CanReadType(Type type) => registry.HasAnyBinding(shapes.Resolve(type).ElementType);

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

        return registry.GetBinding(shapes.Resolve(context.ModelType).ElementType) is not null;
    }

    public override async Task<InputFormatterResult> ReadRequestBodyAsync(InputFormatterContext context)
    {
        var httpContext = context.HttpContext;
        var cancellationToken = httpContext.RequestAborted;
        var profile = httpContext.Items[ByteMapperConst.ProfileKey] as Type;
        var shape = shapes.Resolve(context.ModelType);
        var binding = GetRequiredBinding(shape.ElementType, profile);

        if (shape.IsCollection)
        {
            var array = await ReadArrayAsync(binding, shape.ElementType, httpContext.Request.Body, cancellationToken).ConfigureAwait(false);
            return await InputFormatterResult.SuccessAsync(array).ConfigureAwait(false);
        }

        var result = await ReadSingleAsync(binding, httpContext.Request.Body, cancellationToken).ConfigureAwait(false);
        return await InputFormatterResult.SuccessAsync(result).ConfigureAwait(false);
    }

    private ByteMapperBinding GetRequiredBinding(Type elementType, Type? profile)
    {
        var binding = profile is not null ? registry.GetBinding(elementType, profile) : registry.GetBinding(elementType);
        return binding ?? throw new InvalidOperationException($"No ByteMapperBinding registered for {elementType.FullName} (profile={(profile is null ? "default" : profile.FullName)}).");
    }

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
