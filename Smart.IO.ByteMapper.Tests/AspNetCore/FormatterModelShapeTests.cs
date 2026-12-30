namespace Smart.IO.ByteMapper.AspNetCore;

using System;
using System.Collections;
using System.Collections.Generic;

using Smart.IO.ByteMapper.AspNetCore.Formatters;

public sealed class FormatterModelShapeTests
{
    public static TheoryData<Type, bool> ModelTypes => new()
    {
        { typeof(Item), true },
        { typeof(Unregistered), false },
        { typeof(Item[]), true },
        { typeof(Item[,]), true },
        { typeof(Unregistered[]), false },
        { typeof(IEnumerable<Item>), true },
        { typeof(List<Item>), true },
        { typeof(IEnumerable<Unregistered>), false },
        { typeof(ItemCollection), true },
        { typeof(SelfEnumerableCollection), true },
        { typeof(StringEnumerableItem), true },
        { typeof(string), false }
    };

    public static TheoryData<Type, bool> InputModelTypes => new()
    {
        { typeof(Item), true },
        { typeof(Unregistered), false },
        { typeof(Item[]), true },
        { typeof(Item[,]), false },
        { typeof(Unregistered[]), false },
        { typeof(IEnumerable<Item>), true },
        { typeof(IReadOnlyList<Item>), true },
        { typeof(IList<Item>), true },
        { typeof(List<Item>), false },
        { typeof(IEnumerable<Unregistered>), false },
        { typeof(ItemCollection), false },
        { typeof(SelfEnumerableCollection), true },
        { typeof(StringEnumerableItem), true },
        { typeof(string), false }
    };

    [Theory]
    [MemberData(nameof(InputModelTypes))]
    public void InputFormatterCanReadByElementType(Type type, bool expected)
    {
        var formatter = new ByteMapperInputFormatter(CreateRegistry(), new ByteMapperFormatterOptions());

        var first = formatter.CanRead(type);
        var second = formatter.CanRead(type);

        Assert.Equal(expected, first);
        Assert.Equal(expected, second);
    }

    [Theory]
    [MemberData(nameof(ModelTypes))]
    public void OutputFormatterCanWriteByElementType(Type type, bool expected)
    {
        var formatter = new ByteMapperOutputFormatter(CreateRegistry(), new ByteMapperFormatterOptions());

        var first = formatter.CanWrite(type);
        var second = formatter.CanWrite(type);

        Assert.Equal(expected, first);
        Assert.Equal(expected, second);
    }

    private static ByteMapperRegistry CreateRegistry() => TestRegistryBuilder.Build(
        new Dictionary<(Type Type, Type? Profile), ByteMapperBinding>
        {
            { (typeof(Item), null), TestRegistryBuilder.MakeBinding<Item>() },
            { (typeof(SelfEnumerableCollection), null), TestRegistryBuilder.MakeBinding<SelfEnumerableCollection>() },
            { (typeof(StringEnumerableItem), null), TestRegistryBuilder.MakeBinding<StringEnumerableItem>() }
        });

    public sealed class Item;

    public sealed class Unregistered;

    public sealed class ItemCollection : IEnumerable<Item>
    {
        public IEnumerator<Item> GetEnumerator()
        {
            yield break;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public sealed class StringEnumerableItem : IEnumerable<string>
    {
        public IEnumerator<string> GetEnumerator()
        {
            yield break;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public sealed class SelfEnumerableCollection : IEnumerable<SelfEnumerableCollection>
    {
        public IEnumerator<SelfEnumerableCollection> GetEnumerator()
        {
            yield break;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
