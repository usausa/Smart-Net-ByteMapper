// ReSharper disable UseUtf8StringLiteral
#pragma warning disable IDE0230
namespace Smart.IO.ByteMapper;

using System;
using System.Buffers;
using System.Collections;
using System.Collections.Generic;
using System.IO;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Primitives;

using Smart.IO.ByteMapper.AspNetCore;
using Smart.IO.ByteMapper.AspNetCore.Formatters;

// ---- テスト用エンティティ/プロファイル ----

internal sealed class FormatterEntity
{
    public byte Value { get; set; }
}

internal sealed class EnumerableFormatterEntity : IEnumerable<EnumerableFormatterEntity>
{
    public byte Value { get; set; }

    public IEnumerator<EnumerableFormatterEntity> GetEnumerator()
    {
        yield break;
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

#pragma warning disable CA1812
internal sealed class FormatterProfile;
#pragma warning restore CA1812

// MVC フォーマッターのプロファイル解決を検証する。
//   * プロファイル指定時は (entity, profile) を厳密に解決し、未登録はデフォルトへフォールバックせず例外
//   * プロファイル未指定時はデフォルトバインディングの存在が交渉 (CanRead/CanWriteResult) の条件
public class ByteMapperFormatterTests
{
    private const string MediaType = "application/octet-stream";

    // default: 8バイトレコード / profile: 4バイトレコード(どちらも先頭バイトが Value)
    private static ByteMapperRegistry CreateRegistry(bool withDefault, bool withProfile)
    {
        var single = new Dictionary<(Type, Type?), ByteMapperBinding>();
        if (withDefault)
        {
            single[(typeof(FormatterEntity), null)] = new ByteMapperBinding<FormatterEntity>(
                8,
                static (s, t) => t.Value = s[0],
                static (s, d) => d[0] = s.Value,
                static () => new FormatterEntity());
        }
        if (withProfile)
        {
            single[(typeof(FormatterEntity), typeof(FormatterProfile))] = new ByteMapperBinding<FormatterEntity>(
                4,
                static (s, t) => t.Value = s[0],
                static (s, d) => d[0] = s.Value,
                static () => new FormatterEntity());
        }
        return new ByteMapperRegistry(single, new Dictionary<(Type, Type?), object>());
    }

    private static ByteMapperRegistry CreateEnumerableRegistry() =>
        new(
            new Dictionary<(Type, Type?), ByteMapperBinding>
            {
                [(typeof(EnumerableFormatterEntity), null)] = new ByteMapperBinding<EnumerableFormatterEntity>(
                    2,
                    static (s, t) => t.Value = s[0],
                    static (s, d) => d[0] = s.Value,
                    static () => new EnumerableFormatterEntity())
            },
            new Dictionary<(Type, Type?), object>());

    private static ByteMapperInputFormatter CreateInputFormatter(bool withDefault, bool withProfile) =>
        new(CreateRegistry(withDefault, withProfile), new ByteMapperFormatterOptions());

    private static ByteMapperOutputFormatter CreateOutputFormatter(bool withDefault, bool withProfile) =>
        new(CreateRegistry(withDefault, withProfile), new ByteMapperFormatterOptions());

    private static DefaultHttpContext CreateHttpContext(Type? profile, byte[]? requestBody = null)
    {
        var httpContext = new DefaultHttpContext
        {
            Request =
            {
                ContentType = MediaType,
                Body = new MemoryStream(requestBody ?? [])
            },
            Response =
            {
                Body = new MemoryStream()
            }
        };
        if (profile is not null)
        {
            httpContext.Items[ByteMapperConst.ProfileKey] = profile;
        }
        return httpContext;
    }

    private static InputFormatterContext CreateInputContext(HttpContext httpContext, Type modelType) =>
        new(
            httpContext,
            "model",
            new ModelStateDictionary(),
            new EmptyModelMetadataProvider().GetMetadataForType(modelType),
            static (stream, encoding) => new StreamReader(stream, encoding));

    private static OutputFormatterWriteContext CreateOutputContext(HttpContext httpContext, Type objectType, object? value) =>
        new(
            httpContext,
            static (stream, encoding) => new StreamWriter(stream, encoding),
            objectType,
            value)
        {
            ContentType = new StringSegment(MediaType)
        };

    private static void DirtyPool(int size)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(size);
        buffer.AsSpan().Fill(0xFF);
        ArrayPool<byte>.Shared.Return(buffer);
    }

    //--------------------------------------------------------------------------------
    // CanRead / CanWriteResult
    //--------------------------------------------------------------------------------

    [Fact]
    public void WhenDefaultBindingExistsThenCanReadIsTrue()
    {
        var formatter = CreateInputFormatter(withDefault: true, withProfile: false);
        var context = CreateInputContext(CreateHttpContext(profile: null), typeof(FormatterEntity));

        Assert.True(formatter.CanRead(context));
    }

    [Fact]
    public void WhenOnlyProfileBindingsAndNoProfileThenCanReadIsFalse()
    {
        var formatter = CreateInputFormatter(withDefault: false, withProfile: true);
        var context = CreateInputContext(CreateHttpContext(profile: null), typeof(FormatterEntity));

        Assert.False(formatter.CanRead(context));
    }

    [Fact]
    public void WhenOnlyProfileBindingsAndNoProfileThenCanReadIsFalseForArray()
    {
        var formatter = CreateInputFormatter(withDefault: false, withProfile: true);
        var context = CreateInputContext(CreateHttpContext(profile: null), typeof(FormatterEntity[]));

        Assert.False(formatter.CanRead(context));
    }

    [Fact]
    public void WhenProfileDeclaredThenCanReadIsTrue()
    {
        // プロファイル指定時は引き受け、未登録は ReadRequestBodyAsync 側で設定エラーにする
        var formatter = CreateInputFormatter(withDefault: true, withProfile: false);
        var context = CreateInputContext(CreateHttpContext(typeof(FormatterProfile)), typeof(FormatterEntity));

        Assert.True(formatter.CanRead(context));
    }

    [Fact]
    public void WhenOnlyProfileBindingsAndNoProfileThenCanWriteResultIsFalse()
    {
        var formatter = CreateOutputFormatter(withDefault: false, withProfile: true);
        var context = CreateOutputContext(CreateHttpContext(profile: null), typeof(FormatterEntity), new FormatterEntity());

        Assert.False(formatter.CanWriteResult(context));
    }

    [Fact]
    public void WhenDefaultBindingExistsThenCanWriteResultIsTrue()
    {
        var formatter = CreateOutputFormatter(withDefault: true, withProfile: false);
        var context = CreateOutputContext(CreateHttpContext(profile: null), typeof(FormatterEntity), new FormatterEntity());

        Assert.True(formatter.CanWriteResult(context));
    }

    //--------------------------------------------------------------------------------
    // 厳密なプロファイル解決(フォールバック除去)
    //--------------------------------------------------------------------------------

    [Fact]
    public async Task WhenDeclaredProfileBindingMissingThenReadThrows()
    {
        // 修正前はデフォルトレイアウトへ無言フォールバックして誤ったフレーミングで読んでいた
        var formatter = CreateInputFormatter(withDefault: true, withProfile: false);
        var context = CreateInputContext(CreateHttpContext(typeof(FormatterProfile), new byte[8]), typeof(FormatterEntity));

        await Assert.ThrowsAsync<InvalidOperationException>(() => formatter.ReadRequestBodyAsync(context));
    }

    [Fact]
    public async Task WhenDeclaredProfileBindingMissingThenWriteThrows()
    {
        var formatter = CreateOutputFormatter(withDefault: true, withProfile: false);
        var context = CreateOutputContext(CreateHttpContext(typeof(FormatterProfile)), typeof(FormatterEntity), new FormatterEntity());

        await Assert.ThrowsAsync<InvalidOperationException>(() => formatter.WriteResponseBodyAsync(context));
    }

    //--------------------------------------------------------------------------------
    // プロファイル/デフォルトの選択
    //--------------------------------------------------------------------------------

    [Fact]
    public async Task WhenProfileBindingExistsThenReadUsesProfileSize()
    {
        var formatter = CreateInputFormatter(withDefault: true, withProfile: true);
        var body = new byte[] { 0x7B, 0x00, 0x00, 0x00 };  // プロファイルサイズ = 4
        var context = CreateInputContext(CreateHttpContext(typeof(FormatterProfile), body), typeof(FormatterEntity));

        var result = await formatter.ReadRequestBodyAsync(context);

        var model = Assert.IsType<FormatterEntity>(result.Model);
        Assert.Equal(0x7B, model.Value);
    }

    [Fact]
    public async Task WhenProfileBindingExistsThenWriteUsesProfileSize()
    {
        var formatter = CreateOutputFormatter(withDefault: true, withProfile: true);
        var httpContext = CreateHttpContext(typeof(FormatterProfile));
        var context = CreateOutputContext(httpContext, typeof(FormatterEntity), new FormatterEntity { Value = 0x7B });

        await formatter.WriteResponseBodyAsync(context);

        var written = ((MemoryStream)httpContext.Response.Body).ToArray();
        Assert.Equal(4, written.Length);
        Assert.Equal(0x7B, written[0]);
    }

    [Fact]
    public async Task WhenNoProfileThenWriteUsesDefaultSize()
    {
        var formatter = CreateOutputFormatter(withDefault: true, withProfile: true);
        var httpContext = CreateHttpContext(profile: null);
        var context = CreateOutputContext(httpContext, typeof(FormatterEntity), new FormatterEntity { Value = 0x01 });

        await formatter.WriteResponseBodyAsync(context);

        var written = ((MemoryStream)httpContext.Response.Body).ToArray();
        Assert.Equal(8, written.Length);
        Assert.Equal(0x01, written[0]);
    }

    [Theory]
    [InlineData(typeof(FormatterEntity[]))]
    [InlineData(typeof(IEnumerable<FormatterEntity>))]
    public async Task WhenCollectionModelThenReadReturnsElementArray(Type modelType)
    {
        var formatter = CreateInputFormatter(withDefault: true, withProfile: false);
        var body = new byte[16];
        body[0] = 0x01;
        body[8] = 0x02;
        var context = CreateInputContext(CreateHttpContext(profile: null, body), modelType);

        var result = await formatter.ReadRequestBodyAsync(context);

        var model = Assert.IsType<FormatterEntity[]>(result.Model);
        Assert.Equal(2, model.Length);
        Assert.Equal(0x01, model[0].Value);
        Assert.Equal(0x02, model[1].Value);
    }

    [Theory]
    [InlineData(typeof(FormatterEntity), 1)]
    [InlineData(typeof(FormatterEntity), 7)]
    [InlineData(typeof(FormatterEntity), 9)]
    [InlineData(typeof(FormatterEntity), 16)]
    [InlineData(typeof(FormatterEntity[]), 1)]
    [InlineData(typeof(FormatterEntity[]), 7)]
    [InlineData(typeof(FormatterEntity[]), 17)]
    public async Task WhenBodyLengthDoesNotMatchThenReadFailsWithModelError(Type modelType, int length)
    {
        var formatter = CreateInputFormatter(withDefault: true, withProfile: false);
        var context = CreateInputContext(CreateHttpContext(profile: null, new byte[length]), modelType);

        var result = await formatter.ReadRequestBodyAsync(context);

        Assert.True(result.HasError);
        var error = Assert.Single(context.ModelState["model"]!.Errors);
        Assert.Equal("The request body length does not match the record size. size=[8]", error.ErrorMessage);
    }

    [Fact]
    public async Task WhenBodyIsEmptyThenSingleReadReturnsNull()
    {
        var formatter = CreateInputFormatter(withDefault: true, withProfile: false);
        var context = CreateInputContext(CreateHttpContext(profile: null), typeof(FormatterEntity));

        var result = await formatter.ReadRequestBodyAsync(context);

        Assert.False(result.HasError);
        Assert.Null(result.Model);
        Assert.True(context.ModelState.IsValid);
    }

    [Fact]
    public async Task WhenBodyIsEmptyThenArrayReadReturnsEmpty()
    {
        var formatter = CreateInputFormatter(withDefault: true, withProfile: false);
        var context = CreateInputContext(CreateHttpContext(profile: null), typeof(FormatterEntity[]));

        var result = await formatter.ReadRequestBodyAsync(context);

        Assert.Empty(Assert.IsType<FormatterEntity[]>(result.Model));
    }

    [Fact]
    public async Task WhenEntityIsEnumerableThenReadReturnsSingle()
    {
        var formatter = new ByteMapperInputFormatter(CreateEnumerableRegistry(), new ByteMapperFormatterOptions());
        var context = CreateInputContext(CreateHttpContext(profile: null, [0x7B, 0x00]), typeof(EnumerableFormatterEntity));

        var result = await formatter.ReadRequestBodyAsync(context);

        var model = Assert.IsType<EnumerableFormatterEntity>(result.Model);
        Assert.Equal(0x7B, model.Value);
    }

    [Fact]
    public async Task WhenEntityIsEnumerableThenWriteWritesSingle()
    {
        var formatter = new ByteMapperOutputFormatter(CreateEnumerableRegistry(), new ByteMapperFormatterOptions());
        var httpContext = CreateHttpContext(profile: null);
        var context = CreateOutputContext(httpContext, typeof(EnumerableFormatterEntity), new EnumerableFormatterEntity { Value = 0x7B });

        await formatter.WriteResponseBodyAsync(context);

        var written = ((MemoryStream)httpContext.Response.Body).ToArray();
        Assert.Equal(new byte[] { 0x7B, 0x00 }, written);
    }

    [Fact]
    public async Task WhenArrayModelThenWriteWritesEachRecord()
    {
        var formatter = CreateOutputFormatter(withDefault: true, withProfile: false);
        var httpContext = CreateHttpContext(profile: null);
        var value = new[] { new FormatterEntity { Value = 0x01 }, new FormatterEntity { Value = 0x02 } };
        var context = CreateOutputContext(httpContext, typeof(FormatterEntity[]), value);

        await formatter.WriteResponseBodyAsync(context);

        var written = ((MemoryStream)httpContext.Response.Body).ToArray();
        Assert.Equal(16, written.Length);
        Assert.Equal(0x01, written[0]);
        Assert.Equal(0x02, written[8]);
    }

    [Fact]
    public async Task WhenEnumerableModelThenWriteWritesEachRecord()
    {
        var formatter = CreateOutputFormatter(withDefault: true, withProfile: false);
        var httpContext = CreateHttpContext(profile: null);
        var value = new List<FormatterEntity> { new() { Value = 0x01 }, new() { Value = 0x02 } };
        var context = CreateOutputContext(httpContext, typeof(List<FormatterEntity>), value);

        await formatter.WriteResponseBodyAsync(context);

        var written = ((MemoryStream)httpContext.Response.Body).ToArray();
        Assert.Equal(16, written.Length);
        Assert.Equal(0x01, written[0]);
        Assert.Equal(0x02, written[8]);
    }

    [Fact]
    public async Task WhenPooledBufferIsDirtyThenSingleWriteFillsGapWithZero()
    {
        var formatter = CreateOutputFormatter(withDefault: true, withProfile: false);
        var httpContext = CreateHttpContext(profile: null);
        var context = CreateOutputContext(httpContext, typeof(FormatterEntity), new FormatterEntity { Value = 0x01 });

        DirtyPool(8);
        await formatter.WriteResponseBodyAsync(context);

        var written = ((MemoryStream)httpContext.Response.Body).ToArray();
        Assert.Equal(new byte[] { 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }, written);
    }

    [Fact]
    public async Task WhenPooledBufferIsDirtyThenArrayWriteFillsGapWithZero()
    {
        var formatter = CreateOutputFormatter(withDefault: true, withProfile: false);
        var httpContext = CreateHttpContext(profile: null);
        var value = new[] { new FormatterEntity { Value = 0x01 }, new FormatterEntity { Value = 0x02 } };
        var context = CreateOutputContext(httpContext, typeof(FormatterEntity[]), value);

        DirtyPool(ByteMapperFormatterOptions.DefaultBufferSize);
        await formatter.WriteResponseBodyAsync(context);

        var written = ((MemoryStream)httpContext.Response.Body).ToArray();
        Assert.Equal(new byte[] { 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }, written);
    }
}
