namespace Smart.IO.ByteMapper.AspNetCore.Filters;

using System;
using System.Buffers;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

// Strongly-typed extension methods for registering ByteMapper body binding on Minimal API route handlers.
// typeof(T) resolves the binding at compile time.
// For POST/PUT endpoints the parsed value is stored in HttpContext.Items under the key typeof(T)
// so that handlers can retrieve it without triggering ASP.NET Core's JSON body binder.
// Use GetByteMapperBody<T> to retrieve the value inside a handler.
public static class ByteMapperEndpointFilterExtensions
{
    // Retrieves a body value parsed by WithByteMapperBody<T> from HttpContext.Items.
    // Returns null if the filter has not run or the body was empty.
    public static T? GetByteMapperBody<T>(this HttpContext httpContext)
        where T : class
        => httpContext.Items[typeof(T)] as T;

    // Retrieves an array body value parsed by WithByteMapperArrayBody<T> from HttpContext.Items.
    // Returns null if the filter has not run.
    public static T[]? GetByteMapperArrayBody<T>(this HttpContext httpContext)
        => httpContext.Items[typeof(T[])] as T[];
    // ----------------------------------------------------------------
    // Single entity
    // ----------------------------------------------------------------

    // Reads the HTTP request body as T using the registered ByteMapperBinding<T>,
    // and writes the return value back as binary when the handler returns a T.
    public static RouteHandlerBuilder WithByteMapperBody<T>(
        this RouteHandlerBuilder builder)
        => builder.AddEndpointFilterFactory((factoryContext, next) =>
        {
            var index = FindArgumentIndex<T>(factoryContext);
            return async invocationContext =>
            {
                var registry = invocationContext.HttpContext.RequestServices
                    .GetRequiredService<ByteMapperRegistry>();
                var binding = registry.GetBinding<T>()
                    ?? throw new InvalidOperationException(
                        $"No ByteMapperBinding registered for {typeof(T).FullName} (profile=default).");

                if (!await ReadIntoArgumentAsync(invocationContext, binding, index).ConfigureAwait(false))
                {
                    return TypedResults.BadRequest();
                }

                var result = await next(invocationContext).ConfigureAwait(false);
                if (result is T typed)
                {
                    return new ByteMapperResult<T>(typed, binding);
                }

                return result;
            };
        });

    // Reads the HTTP request body as TEntity using the registered ByteMapperBinding<T> for the specified
    // profile, and writes the return value back as binary when the handler returns a TEntity.
    public static RouteHandlerBuilder WithByteMapperBody<TEntity, TProfile>(
        this RouteHandlerBuilder builder)
        where TProfile : class
        => builder.AddEndpointFilterFactory((factoryContext, next) =>
        {
            var index = FindArgumentIndex<TEntity>(factoryContext);
            return async invocationContext =>
            {
                var registry = invocationContext.HttpContext.RequestServices
                    .GetRequiredService<ByteMapperRegistry>();
                var binding = registry.GetBinding<TEntity, TProfile>()
                    ?? throw new InvalidOperationException(
                        $"No ByteMapperBinding registered for {typeof(TEntity).FullName} (profile={typeof(TProfile).FullName}).");

                if (!await ReadIntoArgumentAsync(invocationContext, binding, index).ConfigureAwait(false))
                {
                    return TypedResults.BadRequest();
                }

                var result = await next(invocationContext).ConfigureAwait(false);
                if (result is TEntity typed)
                {
                    return new ByteMapperResult<TEntity>(typed, binding);
                }

                return result;
            };
        });

    // ----------------------------------------------------------------
    // Array
    // ----------------------------------------------------------------

    // Reads the HTTP request body as T[] using the registered ByteMapperArrayBinding<T>.
    public static RouteHandlerBuilder WithByteMapperArrayBody<T>(
        this RouteHandlerBuilder builder)
        => builder.AddEndpointFilterFactory((factoryContext, next) =>
        {
            var index = FindArgumentIndex<T[]>(factoryContext);
            return async invocationContext =>
            {
                var registry = invocationContext.HttpContext.RequestServices
                    .GetRequiredService<ByteMapperRegistry>();
                var binding = registry.GetArrayBinding<T>()
                    ?? throw new InvalidOperationException(
                        $"No ByteMapperArrayBinding registered for {typeof(T).FullName} (profile=default).");

                if (!await ReadIntoArgumentAsync(invocationContext, binding, index).ConfigureAwait(false))
                {
                    return TypedResults.BadRequest();
                }

                var result = await next(invocationContext).ConfigureAwait(false);
                if (result is T[] typedArray)
                {
                    return new ByteMapperArrayResult<T>(typedArray, binding);
                }

                return result;
            };
        });

    // Reads the HTTP request body as TEntity[] using the registered ByteMapperArrayBinding<T> for the specified profile.
    public static RouteHandlerBuilder WithByteMapperArrayBody<TEntity, TProfile>(
        this RouteHandlerBuilder builder)
        where TProfile : class
        => builder.AddEndpointFilterFactory((factoryContext, next) =>
        {
            var index = FindArgumentIndex<TEntity[]>(factoryContext);
            return async invocationContext =>
            {
                var registry = invocationContext.HttpContext.RequestServices
                    .GetRequiredService<ByteMapperRegistry>();
                var binding = registry.GetArrayBinding<TEntity, TProfile>()
                    ?? throw new InvalidOperationException(
                        $"No ByteMapperArrayBinding registered for {typeof(TEntity).FullName} (profile={typeof(TProfile).FullName}).");

                if (!await ReadIntoArgumentAsync(invocationContext, binding, index).ConfigureAwait(false))
                {
                    return TypedResults.BadRequest();
                }

                var result = await next(invocationContext).ConfigureAwait(false);
                if (result is TEntity[] typedArray)
                {
                    return new ByteMapperArrayResult<TEntity>(typedArray, binding);
                }

                return result;
            };
        });

    // ----------------------------------------------------------------
    // Helpers
    // ----------------------------------------------------------------

    private static async ValueTask<bool> ReadIntoArgumentAsync<T>(
        EndpointFilterInvocationContext context,
        ByteMapperBinding<T> binding,
        int index)
    {
        var httpContext = context.HttpContext;
        var size = binding.Size;
        var buffer = ArrayPool<byte>.Shared.Rent(size + 1);
        try
        {
            var read = await httpContext.Request.Body
                .ReadAtLeastAsync(buffer.AsMemory(0, size + 1), size + 1, false, httpContext.RequestAborted)
                .ConfigureAwait(false);
            if (read != size)
            {
                return read == 0;
            }

            var target = binding.Create();
            binding.Read(buffer.AsSpan(0, size), target);

            // Store in HttpContext.Items so handlers that take HttpContext can retrieve it.
            httpContext.Items[typeof(T)] = target;
            // Also replace the matching argument slot if one exists.
            ReplaceArgument(context, index, target);
            return true;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static async ValueTask<bool> ReadIntoArgumentAsync<T>(
        EndpointFilterInvocationContext context,
        ByteMapperArrayBinding<T> binding,
        int index)
    {
        var httpContext = context.HttpContext;
        var bufferSize = httpContext.RequestServices.GetService<ByteMapperFormatterOptions>()?.BufferSize ?? ByteMapperFormatterOptions.DefaultBufferSize;
        var items = new List<T>();
        var remaining = await httpContext.Request.Body.ReadRecordsAsync(
            binding.ElementSize,
            bufferSize,
            (items, binding),
            static (s, mem) =>
            {
                var item = s.binding.Factory();
                s.binding.ReadElement(mem.Span, item);
                s.items.Add(item);
            },
            httpContext.RequestAborted).ConfigureAwait(false);
        if (remaining > 0)
        {
            return false;
        }

        var result = items.ToArray();
        // Store in HttpContext.Items so handlers that take HttpContext can retrieve it.
        httpContext.Items[typeof(T[])] = result;
        // Also replace the matching argument slot if one exists.
        ReplaceArgument(context, index, result);
        return true;
    }

    private static int FindArgumentIndex<T>(EndpointFilterFactoryContext context) =>
        Array.FindIndex(context.MethodInfo.GetParameters(), static x => x.ParameterType == typeof(T));

    private static void ReplaceArgument<T>(EndpointFilterInvocationContext context, int index, T value)
    {
        if (index >= 0)
        {
            context.Arguments[index] = value;
        }
    }

    internal static string GetContentType(HttpContext httpContext) =>
        httpContext.RequestServices.GetService<ByteMapperFormatterOptions>()?.SupportedMediaTypes.FirstOrDefault() ?? "application/octet-stream";
}

// ----------------------------------------------------------------
// IResult implementations
// ----------------------------------------------------------------

internal sealed class ByteMapperResult<T> : IResult
{
    private readonly T value;
    private readonly ByteMapperBinding<T> binding;

    internal ByteMapperResult(T value, ByteMapperBinding<T> binding)
    {
        this.value = value;
        this.binding = binding;
    }

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        var size = binding.Size;
        var buffer = ArrayPool<byte>.Shared.Rent(size);
        try
        {
            var span = buffer.AsSpan(0, size);
            span.Clear();
            binding.Write(value, span);
            httpContext.Response.ContentType ??= ByteMapperEndpointFilterExtensions.GetContentType(httpContext);
            httpContext.Response.ContentLength = size;
            await httpContext.Response.Body
                .WriteAsync(buffer.AsMemory(0, size), httpContext.RequestAborted)
                .ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}

internal sealed class ByteMapperArrayResult<T> : IResult
{
    private readonly T[] values;
    private readonly ByteMapperArrayBinding<T> binding;

    internal ByteMapperArrayResult(T[] values, ByteMapperArrayBinding<T> binding)
    {
        this.values = values;
        this.binding = binding;
    }

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        var elementSize = binding.ElementSize;
        var totalSize = elementSize * values.Length;
        var buffer = ArrayPool<byte>.Shared.Rent(elementSize);
        try
        {
            httpContext.Response.ContentType ??= ByteMapperEndpointFilterExtensions.GetContentType(httpContext);
            httpContext.Response.ContentLength = totalSize;
            foreach (var item in values)
            {
                var span = buffer.AsSpan(0, elementSize);
                span.Clear();
                binding.WriteElement(item, span);
                await httpContext.Response.Body
                    .WriteAsync(buffer.AsMemory(0, elementSize), httpContext.RequestAborted)
                    .ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
