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

internal sealed class EndpointLengthEntity
{
    public byte Value { get; set; }
}

#pragma warning disable CA1812
internal sealed class EndpointLengthProfile;
#pragma warning restore CA1812

public class EndpointFilterLengthTests
{
    private const int Size = 4;

    private static ByteMapperRegistry CreateRegistry() =>
        new(
            new Dictionary<(Type, Type?), ByteMapperBinding>
            {
                [(typeof(EndpointLengthEntity), null)] = CreateBinding(),
                [(typeof(EndpointLengthEntity), typeof(EndpointLengthProfile))] = CreateBinding()
            },
            new Dictionary<(Type, Type?), object>
            {
                [(typeof(EndpointLengthEntity), null)] = CreateArrayBinding(),
                [(typeof(EndpointLengthEntity), typeof(EndpointLengthProfile))] = CreateArrayBinding()
            });

    private static ByteMapperBinding<EndpointLengthEntity> CreateBinding() =>
        new(
            Size,
            static (s, t) => t.Value = s[0],
            static (s, d) => d[0] = s.Value,
            static () => new EndpointLengthEntity());

    private static ByteMapperArrayBinding<EndpointLengthEntity> CreateArrayBinding() =>
        new(
            Size,
            static (s, t) => t.Value = s[0],
            static (s, d) => d[0] = s.Value,
            static () => new EndpointLengthEntity());

    // Returns the status code and the number of records the handler received (-1: null, null: not called).
    private static async Task<(int StatusCode, int? Records)> ExecuteAsync(Func<RouteHandlerBuilder, RouteHandlerBuilder> configure, Stream body)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddSingleton(CreateRegistry());
        await using var app = builder.Build();

        int? records = null;
        configure(app.MapPost("/", (HttpContext context) =>
        {
            var array = context.GetByteMapperArrayBody<EndpointLengthEntity>();
            var single = context.GetByteMapperBody<EndpointLengthEntity>();
            records = array?.Length ?? (single is null ? -1 : 1);
        }));

        var endpoint = ((IEndpointRouteBuilder)app).DataSources.SelectMany(static x => x.Endpoints).Single();
        var httpContext = new DefaultHttpContext
        {
            RequestServices = app.Services,
            Request =
            {
                Method = HttpMethods.Post,
                Body = body
            }
        };

        await endpoint.RequestDelegate!(httpContext);

        return (httpContext.Response.StatusCode, records);
    }

    private static RouteHandlerBuilder Single(RouteHandlerBuilder builder, bool profile) =>
        profile ? builder.WithByteMapperBody<EndpointLengthEntity, EndpointLengthProfile>() : builder.WithByteMapperBody<EndpointLengthEntity>();

    private static RouteHandlerBuilder Array(RouteHandlerBuilder builder, bool profile) =>
        profile ? builder.WithByteMapperArrayBody<EndpointLengthEntity, EndpointLengthProfile>() : builder.WithByteMapperArrayBody<EndpointLengthEntity>();

    [Theory]
    [InlineData(Size - 1, false)]
    [InlineData(Size + 1, false)]
    [InlineData(Size * 2, false)]
    [InlineData(Size - 1, true)]
    [InlineData(Size + 1, true)]
    public async Task WhenSingleLengthDoesNotMatchThenBadRequestWithoutHandler(int length, bool profile)
    {
        var result = await ExecuteAsync(x => Single(x, profile), new MemoryStream(new byte[length]));

        Assert.Equal((StatusCodes.Status400BadRequest, null), result);
    }

    [Theory]
    [InlineData(Size - 1, false)]
    [InlineData((Size * 2) + 1, false)]
    [InlineData(Size - 1, true)]
    [InlineData((Size * 2) + 1, true)]
    public async Task WhenArrayLengthDoesNotMatchThenBadRequestWithoutHandler(int length, bool profile)
    {
        var result = await ExecuteAsync(x => Array(x, profile), new MemoryStream(new byte[length]));

        Assert.Equal((StatusCodes.Status400BadRequest, null), result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhenBodyIsEmptyThenHandlerIsCalled(bool profile)
    {
        var single = await ExecuteAsync(x => Single(x, profile), new MemoryStream());
        var array = await ExecuteAsync(x => Array(x, profile), new MemoryStream());

        Assert.Equal((StatusCodes.Status200OK, -1), single);
        Assert.Equal((StatusCodes.Status200OK, 0), array);
    }

    [Fact]
    public async Task WhenBodyArrivesInPiecesThenLengthIsCheckedAsWhole()
    {
        var single = await ExecuteAsync(static x => Single(x, false), new ChunkedStream(new byte[Size], 1));
        var array = await ExecuteAsync(static x => Array(x, false), new ChunkedStream(new byte[Size * 2], 3));
        var longer = await ExecuteAsync(static x => Single(x, false), new ChunkedStream(new byte[Size + 1], Size));

        Assert.Equal((StatusCodes.Status200OK, 1), single);
        Assert.Equal((StatusCodes.Status200OK, 2), array);
        Assert.Equal((StatusCodes.Status400BadRequest, null), longer);
    }
}
