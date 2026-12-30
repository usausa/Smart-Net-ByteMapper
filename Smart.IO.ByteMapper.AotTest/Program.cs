using System.Text;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

using Smart.IO.ByteMapper.AotTest.Mappers;
using Smart.IO.ByteMapper.AotTest.Models;
using Smart.IO.ByteMapper.AspNetCore;
using Smart.IO.ByteMapper.AspNetCore.Filters;
using Smart.IO.ByteMapper.Converters;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

Console.WriteLine("=== Smart.IO.ByteMapper AOT Test ===");

//-----------------------------------------------------------------------
// Core
//-----------------------------------------------------------------------

var record = new SampleRecord
{
    Code = "ITEM0001",
    Name = "Test Product",
    Qty = 100,
    Flag = true,
    Value = 12345
};

var buffer = SampleRecordMappers.WriteAlloc(record);
AssertEqual(40, buffer.Length, "Length");
AssertSampleRecord(record, SampleRecordMappers.ReadNew(buffer), "SampleRecord");

var text = new TextRecord
{
    Name = "\u65E5\u672C\u8A9E",
    Date = new DateTime(2025, 1, 15),
    Day = new DateOnly(2025, 2, 16),
    Time = new TimeOnly(10, 30, 5)
};

var textBuffer = TextRecordMappers.Write(text);
AssertEqual("93FA967B8CEA2020202032303235303131353230323530323136313033303035", Convert.ToHexString(textBuffer), "TextRecord");
var textResult = TextRecordMappers.Read(textBuffer);
AssertEqual(text.Name, textResult.Name, "TextRecord.Name");
AssertEqual(text.Date, textResult.Date, "TextRecord.Date");
AssertEqual(text.Day, textResult.Day, "TextRecord.Day");
AssertEqual(text.Time, textResult.Time, "TextRecord.Time");

//-----------------------------------------------------------------------
// Profile
//-----------------------------------------------------------------------

var profileBuffer = new byte[14];
SampleRecordEndpointMappers.WriteProfile(profileBuffer, record);
AssertEqual("ITEM0001   100", Encoding.ASCII.GetString(profileBuffer), "Profile");
var profileResult = new SampleRecord();
SampleRecordEndpointMappers.ReadProfile(profileBuffer, profileResult);
AssertEqual(record.Code, profileResult.Code, "Profile.Code");
AssertEqual(record.Qty, profileResult.Qty, "Profile.Qty");

//-----------------------------------------------------------------------
// Fast
//-----------------------------------------------------------------------

var intConverter = new FastIntegerConverter<int>(10);
var intBuffer = new byte[10];
intConverter.Write(intBuffer, 42);
AssertEqual(42, intConverter.Read(intBuffer), "FastIntegerConverter");

var decimalConverter = new FastDecimalConverter(12, scale: 2);
var decimalBuffer = new byte[12];
decimalConverter.Write(decimalBuffer, 123.45m);
AssertEqual(123.45m, decimalConverter.Read(decimalBuffer), "FastDecimalConverter");

var dateTime = new DateTime(2025, 1, 15, 10, 30, 0);
var dateTimeConverter = new FastDateTimeConverter("yyyyMMddHHmmss");
var dateTimeBuffer = new byte[14];
dateTimeConverter.Write(dateTimeBuffer, dateTime);
AssertEqual(dateTime, dateTimeConverter.Read(dateTimeBuffer), "FastDateTimeConverter");

var unicodeConverter = new FastUnicodeConverter(20);
var unicodeBuffer = new byte[20];
unicodeConverter.Write(unicodeBuffer, "Hello");
AssertEqual("Hello", unicodeConverter.Read(unicodeBuffer), "FastUnicodeConverter");

var fast = new FastRecord
{
    Id = 42,
    Amount = 123.45m,
    Date = new DateTime(2025, 1, 15),
    Stamp = new DateTimeOffset(2025, 2, 16, 0, 0, 0, TimeSpan.Zero),
    Name = "\u65E5\u672C\u8A9E"
};

var fastResult = FastRecordMappers.Read(FastRecordMappers.Write(fast));
AssertEqual(fast.Id, fastResult.Id, "FastRecord.Id");
AssertEqual(fast.Amount, fastResult.Amount, "FastRecord.Amount");
AssertEqual(fast.Date, fastResult.Date, "FastRecord.Date");
AssertEqual(fast.Stamp?.Date, fastResult.Stamp?.Date, "FastRecord.Stamp");
AssertEqual(fast.Name, fastResult.Name, "FastRecord.Name");

//-----------------------------------------------------------------------
// Minimal API
//-----------------------------------------------------------------------

var builder = WebApplication.CreateSlimBuilder(args);
builder.Services.AddByteMapperFormatters(static options => options.SupportedMediaTypes.Insert(0, "text/x-fixedrecord"));
builder.Services.ConfigureHttpJsonOptions(static options => options.SerializerOptions.TypeInfoResolverChain.Insert(0, SampleJsonContext.Default));

var app = builder.Build();
app.MapPost("/single", static (string? tag, HttpContext context) => tag is null ? context.GetByteMapperBody<SampleRecord>() : null)
    .WithByteMapperBody<SampleRecord>();
app.MapPost("/argument", static ([FromKeyedServices("none")] SampleRecord? value) => value)
    .WithByteMapperBody<SampleRecord>();
app.MapPost("/array", static (HttpContext context) => context.GetByteMapperArrayBody<SampleRecord>())
    .WithByteMapperArrayBody<SampleRecord>();
app.MapPost("/profile", static (HttpContext context) => context.GetByteMapperArrayBody<SampleRecord>())
    .WithByteMapperArrayBody<SampleRecord, SampleRecordProfile>();

await AssertEchoAsync("/single", buffer).ConfigureAwait(false);
await AssertEchoAsync("/argument", buffer).ConfigureAwait(false);
await AssertEchoAsync("/array", [.. buffer, .. buffer]).ConfigureAwait(false);
await AssertEchoAsync("/profile", [.. profileBuffer, .. profileBuffer]).ConfigureAwait(false);

await app.DisposeAsync().ConfigureAwait(false);

Console.WriteLine("=== All tests passed ===");

async Task AssertEchoAsync(string path, byte[] body)
{
    var endpoint = ((IEndpointRouteBuilder)app).DataSources
        .SelectMany(static x => x.Endpoints)
        .OfType<RouteEndpoint>()
        .Single(x => x.RoutePattern.RawText == path);
    var context = new DefaultHttpContext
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

    await endpoint.RequestDelegate!(context).ConfigureAwait(false);

    AssertEqual(Convert.ToHexString(body), Convert.ToHexString(((MemoryStream)context.Response.Body).ToArray()), path);
    AssertEqual("text/x-fixedrecord", context.Response.ContentType, $"{path} ContentType");
}

static void AssertSampleRecord(SampleRecord expected, SampleRecord actual, string name)
{
    AssertEqual(expected.Code, actual.Code, $"{name}.Code");
    AssertEqual(expected.Name, actual.Name, $"{name}.Name");
    AssertEqual(expected.Qty, actual.Qty, $"{name}.Qty");
    AssertEqual(expected.Flag, actual.Flag, $"{name}.Flag");
    AssertEqual(expected.Value, actual.Value, $"{name}.Value");
}

static void AssertEqual<T>(T expected, T actual, string name)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        Console.Error.WriteLine($"FAIL: {name} expected=[{expected}], actual=[{actual}]");
        Environment.Exit(1);
    }

    Console.WriteLine($"OK: {name}");
}
