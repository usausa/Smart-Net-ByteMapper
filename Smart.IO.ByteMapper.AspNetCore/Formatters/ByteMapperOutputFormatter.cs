namespace Smart.IO.ByteMapper.AspNetCore.Formatters;

using System;
using System.Buffers;
using System.Collections;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Mvc.Formatters;

public sealed class ByteMapperOutputFormatter : OutputFormatter
{
    private readonly ByteMapperRegistry registry;
    private readonly ByteMapperFormatterOptions options;
    private readonly ByteMapperModelShapeResolver shapes;

    public ByteMapperOutputFormatter(ByteMapperRegistry registry, ByteMapperFormatterOptions options)
    {
        this.registry = registry;
        this.options = options;
        shapes = new ByteMapperModelShapeResolver(registry);

        foreach (var mediaType in options.SupportedMediaTypes)
        {
            SupportedMediaTypes.Add(mediaType);
        }
    }

    protected override bool CanWriteType(Type? type) =>
        (type is not null) && registry.HasAnyBinding(shapes.Resolve(type).ElementType);

    public override bool CanWriteResult(OutputFormatterCanWriteContext context)
    {
        if (!base.CanWriteResult(context))
        {
            return false;
        }

        var objectType = context.ObjectType;
        if (objectType is null)
        {
            return false;
        }

        if (context.HttpContext.Items[ByteMapperConst.ProfileKey] is Type)
        {
            return true;
        }

        return registry.GetBinding(shapes.Resolve(objectType).ElementType) is not null;
    }

    public override async Task WriteResponseBodyAsync(OutputFormatterWriteContext context)
    {
        var objectType = context.ObjectType;
        if (objectType is null)
        {
            return;
        }

        var httpContext = context.HttpContext;
        var cancellationToken = httpContext.RequestAborted;
        var profile = httpContext.Items[ByteMapperConst.ProfileKey] as Type;
        var shape = shapes.Resolve(objectType);
        var binding = GetRequiredBinding(shape.ElementType, profile);

        if (shape.IsCollection)
        {
            if (context.Object is IEnumerable enumerable)
            {
                await WriteEnumerableAsync(binding, enumerable, httpContext.Response.Body, cancellationToken).ConfigureAwait(false);
            }

            return;
        }

        if (context.Object is not null)
        {
            await WriteSingleAsync(binding, context.Object, httpContext.Response.Body, cancellationToken).ConfigureAwait(false);
        }
    }

    private ByteMapperBinding GetRequiredBinding(Type elementType, Type? profile)
    {
        var binding = profile is not null ? registry.GetBinding(elementType, profile) : registry.GetBinding(elementType);
        return binding ?? throw new InvalidOperationException($"No ByteMapperBinding registered for {elementType.FullName} (profile={(profile is null ? "default" : profile.FullName)}).");
    }

    private static async ValueTask WriteSingleAsync(
        ByteMapperBinding binding,
        object value,
        Stream body,
        CancellationToken cancellationToken)
    {
        var size = binding.Size;
        var buffer = ArrayPool<byte>.Shared.Rent(size);
        try
        {
            var span = buffer.AsSpan(0, size);
            span.Clear();
            binding.Write(value, span);
            await body.WriteAsync(buffer.AsMemory(0, size), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private async ValueTask WriteEnumerableAsync(
        ByteMapperBinding elementBinding,
        IEnumerable enumerable,
        Stream body,
        CancellationToken cancellationToken)
    {
        var elementSize = elementBinding.Size;
        var bufferSize = Math.Max(options.BufferSize, elementSize);
        var buffer = ArrayPool<byte>.Shared.Rent(bufferSize);
        try
        {
            var pos = 0;
            var limit = buffer.Length - elementSize;

            foreach (var item in enumerable)
            {
                var span = buffer.AsSpan(pos, elementSize);
                span.Clear();
                elementBinding.Write(item, span);
                pos += elementSize;

                if (pos > limit)
                {
                    await body.WriteAsync(buffer.AsMemory(0, pos), cancellationToken).ConfigureAwait(false);
                    pos = 0;
                }
            }

            if (pos > 0)
            {
                await body.WriteAsync(buffer.AsMemory(0, pos), cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
