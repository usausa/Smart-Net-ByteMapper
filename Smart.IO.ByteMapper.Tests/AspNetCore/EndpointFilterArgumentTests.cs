namespace Smart.IO.ByteMapper.AspNetCore;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

using Smart.IO.ByteMapper.AspNetCore.Filters;

internal sealed class EndpointArgumentEntity
{
    public byte Value { get; set; }
}

#pragma warning disable CA1812
internal sealed class EndpointArgumentProfile;
#pragma warning restore CA1812

public class EndpointFilterArgumentTests
{
    private static ByteMapperRegistry CreateRegistry() =>
        new(
            new Dictionary<(Type, Type?), ByteMapperBinding>
            {
                [(typeof(EndpointArgumentEntity), null)] = CreateBinding(),
                [(typeof(EndpointArgumentEntity), typeof(EndpointArgumentProfile))] = CreateBinding()
            },
            new Dictionary<(Type, Type?), object>
            {
                [(typeof(EndpointArgumentEntity), null)] = CreateArrayBinding(),
                [(typeof(EndpointArgumentEntity), typeof(EndpointArgumentProfile))] = CreateArrayBinding()
            });

    private static ByteMapperBinding<EndpointArgumentEntity> CreateBinding() =>
        new(
            1,
            static (s, t) => t.Value = s[0],
            static (s, d) => d[0] = s.Value,
            static () => new EndpointArgumentEntity());

    private static ByteMapperArrayBinding<EndpointArgumentEntity> CreateArrayBinding() =>
        new(
            1,
            static (s, t) => t.Value = s[0],
            static (s, d) => d[0] = s.Value,
            static () => new EndpointArgumentEntity());

    private static async Task<(byte[] Body, string? ContentType)> ExecuteAsync(
        Action<WebApplication> map,
        byte[] body,
        ByteMapperFormatterOptions? options = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddSingleton(CreateRegistry());
        if (options is not null)
        {
            builder.Services.AddSingleton(options);
        }

        await using var app = builder.Build();
        map(app);

        var endpoint = ((IEndpointRouteBuilder)app).DataSources.SelectMany(static x => x.Endpoints).Single();
        var httpContext = new DefaultHttpContext
        {
            RequestServices = app.Services,
            Request =
            {
                Method = HttpMethods.Post,
                Body = new MemoryStream(body)
            },
            Response =
            {
                Body = new MemoryStream()
            }
        };

        await endpoint.RequestDelegate!(httpContext);

        Assert.Equal(StatusCodes.Status200OK, httpContext.Response.StatusCode);
        return (((MemoryStream)httpContext.Response.Body).ToArray(), httpContext.Response.ContentType);
    }

    private static RouteHandlerBuilder MapSingle(WebApplication app) =>
        app.MapPost("/", static (string? tag, HttpContext context, [FromKeyedServices("none")] EndpointArgumentEntity? value) =>
            (tag is null) && ReferenceEquals(value, context.GetByteMapperBody<EndpointArgumentEntity>()) ? value : null);

    private static RouteHandlerBuilder MapArray(WebApplication app) =>
        app.MapPost("/", static (string? tag, HttpContext context, [FromKeyedServices("none")] EndpointArgumentEntity[]? values) =>
            (tag is null) && ReferenceEquals(values, context.GetByteMapperArrayBody<EndpointArgumentEntity>()) ? values : null);

    [Fact]
    public async Task WhenOtherArgumentIsNullThenSingleIsSetToEntityArgument()
    {
        var (body, _) = await ExecuteAsync(static app => MapSingle(app).WithByteMapperBody<EndpointArgumentEntity>(), [0x01]);

        Assert.Equal(new byte[] { 0x01 }, body);
    }

    [Fact]
    public async Task WhenOtherArgumentIsNullThenSingleWithProfileIsSetToEntityArgument()
    {
        var (body, _) = await ExecuteAsync(static app => MapSingle(app).WithByteMapperBody<EndpointArgumentEntity, EndpointArgumentProfile>(), [0x01]);

        Assert.Equal(new byte[] { 0x01 }, body);
    }

    [Fact]
    public async Task WhenOtherArgumentIsNullThenArrayIsSetToArrayArgument()
    {
        var (body, _) = await ExecuteAsync(static app => MapArray(app).WithByteMapperArrayBody<EndpointArgumentEntity>(), [0x01, 0x02]);

        Assert.Equal(new byte[] { 0x01, 0x02 }, body);
    }

    [Fact]
    public async Task WhenOtherArgumentIsNullThenArrayWithProfileIsSetToArrayArgument()
    {
        var (body, _) = await ExecuteAsync(static app => MapArray(app).WithByteMapperArrayBody<EndpointArgumentEntity, EndpointArgumentProfile>(), [0x01, 0x02]);

        Assert.Equal(new byte[] { 0x01, 0x02 }, body);
    }

    [Fact]
    public async Task WhenHandlerHasNoEntityArgumentThenNullArgumentIsKept()
    {
        var (body, _) = await ExecuteAsync(
            static app => app
                .MapPost("/", static (string? tag, HttpContext context) => tag is null ? context.GetByteMapperBody<EndpointArgumentEntity>() : null)
                .WithByteMapperBody<EndpointArgumentEntity>(),
            [0x01]);

        Assert.Equal(new byte[] { 0x01 }, body);
    }

    [Fact]
    public async Task WhenOptionsAreNotRegisteredThenContentTypeIsOctetStream()
    {
        var (_, single) = await ExecuteAsync(static app => MapSingle(app).WithByteMapperBody<EndpointArgumentEntity>(), [0x01]);
        var (_, array) = await ExecuteAsync(static app => MapArray(app).WithByteMapperArrayBody<EndpointArgumentEntity>(), [0x01]);

        Assert.Equal("application/octet-stream", single);
        Assert.Equal("application/octet-stream", array);
    }

    [Fact]
    public async Task WhenOptionsAreRegisteredThenContentTypeIsFirstMediaType()
    {
        var options = new ByteMapperFormatterOptions();
        options.SupportedMediaTypes.Insert(0, "text/x-fixedrecord");

        var (_, single) = await ExecuteAsync(static app => MapSingle(app).WithByteMapperBody<EndpointArgumentEntity>(), [0x01], options);
        var (_, array) = await ExecuteAsync(static app => MapArray(app).WithByteMapperArrayBody<EndpointArgumentEntity>(), [0x01], options);

        Assert.Equal("text/x-fixedrecord", single);
        Assert.Equal("text/x-fixedrecord", array);
    }

    [Fact]
    public async Task WhenHandlerSetsContentTypeThenItIsKept()
    {
        var (_, single) = await ExecuteAsync(
            static app => app
                .MapPost("/", static (HttpContext context) =>
                {
                    context.Response.ContentType = "text/plain";
                    return new EndpointArgumentEntity();
                })
                .WithByteMapperBody<EndpointArgumentEntity>(),
            []);
        var (_, array) = await ExecuteAsync(
            static app => app
                .MapPost("/", static (HttpContext context) =>
                {
                    context.Response.ContentType = "text/plain";
                    return new[] { new EndpointArgumentEntity() };
                })
                .WithByteMapperArrayBody<EndpointArgumentEntity>(),
            []);

        Assert.Equal("text/plain", single);
        Assert.Equal("text/plain", array);
    }
}
