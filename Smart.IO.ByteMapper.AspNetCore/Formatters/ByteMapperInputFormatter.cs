namespace Smart.IO.ByteMapper.AspNetCore.Formatters;

using System;
using System.Buffers;
using System.Collections;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Mvc.Formatters;

public sealed class ByteMapperInputFormatter : InputFormatter
{
    private readonly ByteMapperRegistry registry;
    private readonly ByteMapperFormatterOptions options;
    private readonly ByteMapperModelShapeResolver shapes;

    public ByteMapperInputFormatter(ByteMapperRegistry registry, ByteMapperFormatterOptions options)
    {
        this.registry = registry;
        this.options = options;
        shapes = new ByteMapperModelShapeResolver(registry);

        foreach (var mediaType in options.SupportedMediaTypes)
        {
            SupportedMediaTypes.Add(mediaType);
        }
    }

    protected override bool CanReadType(Type type)
    {
        var shape = shapes.Resolve(type);
        return (!shape.IsCollection || shape.IsArrayAssignable) && registry.HasAnyBinding(shape.ElementType);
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
            return await ReadArrayAsync(context, binding, shape.ElementType, cancellationToken).ConfigureAwait(false);
        }

        return await ReadSingleAsync(context, binding, cancellationToken).ConfigureAwait(false);
    }

    private ByteMapperBinding GetRequiredBinding(Type elementType, Type? profile)
    {
        var binding = profile is not null ? registry.GetBinding(elementType, profile) : registry.GetBinding(elementType);
        return binding ?? throw new InvalidOperationException($"No ByteMapperBinding registered for {elementType.FullName} (profile={(profile is null ? "default" : profile.FullName)}).");
    }

    private static async ValueTask<InputFormatterResult> ReadSingleAsync(
        InputFormatterContext context,
        ByteMapperBinding binding,
        CancellationToken cancellationToken)
    {
        var size = binding.Size;
        var buffer = ArrayPool<byte>.Shared.Rent(size + 1);
        try
        {
            var read = await context.HttpContext.Request.Body.ReadAtLeastAsync(buffer.AsMemory(0, size + 1), size + 1, false, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return await InputFormatterResult.SuccessAsync(null).ConfigureAwait(false);
            }

            if (read != size)
            {
                return LengthMismatch(context, size);
            }

            var target = binding.Factory();
            binding.Read(buffer.AsSpan(0, size), target);
            return await InputFormatterResult.SuccessAsync(target).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private async ValueTask<InputFormatterResult> ReadArrayAsync(
        InputFormatterContext context,
        ByteMapperBinding elementBinding,
        Type elementType,
        CancellationToken cancellationToken)
    {
        var items = new List<object>();
        var remaining = await context.HttpContext.Request.Body.ReadRecordsAsync(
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
        if (remaining > 0)
        {
            return LengthMismatch(context, elementBinding.Size);
        }

        var array = ByteMapperModelShapeResolver.CreateArray(elementType, items.Count);
        ((ICollection)items).CopyTo(array, 0);
        return await InputFormatterResult.SuccessAsync(array).ConfigureAwait(false);
    }

    private static InputFormatterResult LengthMismatch(InputFormatterContext context, int size)
    {
        context.ModelState.TryAddModelError(context.ModelName, $"The request body length does not match the record size. size=[{size}]");
        return InputFormatterResult.Failure();
    }
}
