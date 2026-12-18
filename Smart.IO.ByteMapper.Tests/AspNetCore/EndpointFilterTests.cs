namespace Smart.IO.ByteMapper.AspNetCore;

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

using Smart.IO.ByteMapper.AspNetCore.Filters;

internal sealed class EndpointFilterEntity
{
    public byte Value { get; set; }
}

public class EndpointFilterTests
{
    private static ByteMapperRegistry CreateRegistry() =>
        new(
            new Dictionary<(Type, Type?), ByteMapperBinding>
            {
                [(typeof(EndpointFilterEntity), null)] = new ByteMapperBinding<EndpointFilterEntity>(
                    4,
                    static (s, t) => t.Value = s[0],
                    static (s, d) => d[0] = s.Value,
                    static () => new EndpointFilterEntity())
            },
            new Dictionary<(Type, Type?), object>
            {
                [(typeof(EndpointFilterEntity), null)] = new ByteMapperArrayBinding<EndpointFilterEntity>(
                    4,
                    static (s, t) => t.Value = s[0],
                    static (s, d) => d[0] = s.Value,
                    static () => new EndpointFilterEntity())
            });

    private static async Task<byte[]> ExecuteWithDirtyPoolAsync(Action<WebApplication> map)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddSingleton(CreateRegistry());
        await using var app = builder.Build();
        map(app);

        var endpoint = ((IEndpointRouteBuilder)app).DataSources.SelectMany(static x => x.Endpoints).Single();
        var httpContext = new DefaultHttpContext
        {
            RequestServices = app.Services,
            Request =
            {
                Method = HttpMethods.Get
            },
            Response =
            {
                Body = new MemoryStream()
            }
        };

        var buffer = ArrayPool<byte>.Shared.Rent(4);
        buffer.AsSpan().Fill(0xFF);
        ArrayPool<byte>.Shared.Return(buffer);

        await endpoint.RequestDelegate!(httpContext);

        return ((MemoryStream)httpContext.Response.Body).ToArray();
    }

    [Fact]
    public async Task WhenPooledBufferIsDirtyThenSingleResultFillsGapWithZero()
    {
        var written = await ExecuteWithDirtyPoolAsync(static app => app
            .MapGet("/", static () => new EndpointFilterEntity { Value = 0x01 })
            .WithByteMapperBody<EndpointFilterEntity>());

        Assert.Equal(new byte[] { 0x01, 0x00, 0x00, 0x00 }, written);
    }

    [Fact]
    public async Task WhenPooledBufferIsDirtyThenArrayResultFillsGapWithZero()
    {
        var written = await ExecuteWithDirtyPoolAsync(static app => app
            .MapGet("/", static () => new[] { new EndpointFilterEntity { Value = 0x01 }, new EndpointFilterEntity { Value = 0x02 } })
            .WithByteMapperArrayBody<EndpointFilterEntity>());

        Assert.Equal(new byte[] { 0x01, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00 }, written);
    }
}
