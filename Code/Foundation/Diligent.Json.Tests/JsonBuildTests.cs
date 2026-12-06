using Xunit;

namespace Diligent.Json.Tests;

/// Building a document by hand, and what the accessors hand back.
///
/// The Beef's version of this file was also about ownership, with a `defer delete` on every
/// value it made. The collector owns them here, so what is left to check is the behaviour: that
/// an overwrite keeps its position, that a fresh value coerces, that Get hands back the LIVE
/// child, and that Clone is independent of it.
public class JsonBuildTests
{
    [Fact]
    public void AnObjectKeepsInsertionOrderThroughAnOverwrite()
    {
        JsonValue instance = JsonValue.MakeObject();

        instance.Set("id", JsonValue.MakeNumber(7));
        instance.Set("name", JsonValue.MakeString("tool"));

        JsonValue arguments = JsonValue.MakeArray();
        arguments.Add(JsonValue.MakeNumber(1));
        arguments.Add(JsonValue.MakeString("two"));
        instance.Set("args", arguments);

        // Overwriting replaces the value and KEEPS the position.
        instance.Set("id", JsonValue.MakeNumber(8));

        Assert.Equal(8, instance.Get("id")!.AsInt());
        Assert.Equal(2, instance.Get("args")!.Count);
        Assert.Equal("{\"id\":8,\"name\":\"tool\",\"args\":[1,\"two\"]}", instance.ToJson());
    }

    [Fact]
    public void AFreshValueCoercesOnItsFirstSetOrAdd()
    {
        JsonValue instance = new JsonValue();
        Assert.True(instance.IsNull);
        instance.Set("k", JsonValue.MakeBool(true));
        Assert.True(instance.IsObject);

        JsonValue array = new JsonValue();
        array.Add(JsonValue.MakeNumber(1));
        Assert.True(array.IsArray);
        Assert.Equal(1, array.Count);
    }

    [Fact]
    public void CoercingAValueDropsWhatItHeld()
    {
        JsonValue value = new JsonValue("was a string");
        value.Add(JsonValue.MakeNumber(1));
        Assert.True(value.IsArray);
        Assert.Equal(string.Empty, value.AsString());
    }

    [Fact]
    public void GetHandsBackTheLiveChild()
    {
        JsonValue instance = JsonValue.MakeObject();
        instance.Set("args", JsonValue.MakeArray());

        // The live child, not a copy: accessors hand back what the document holds, and Clone is
        // the way to an independent value.
        instance.Get("args")!.Add(JsonValue.MakeNumber(1));
        Assert.Equal(1, instance.Get("args")!.Count);
    }

    [Fact]
    public void CloneIsIndependent()
    {
        JsonValue instance = JsonValue.MakeObject();
        instance.Set("args", JsonValue.MakeArray());
        instance.Get("args")!.Add(JsonValue.MakeNumber(1));

        JsonValue copy = instance.Get("args")!.Clone();
        copy.Add(JsonValue.MakeNumber(2));

        Assert.Equal(2, copy.Count);

        // The original is untouched, which is what makes Clone the answer when a caller needs a
        // value that diverges from its document.
        Assert.Equal(1, instance.Get("args")!.Count);
    }

    [Fact]
    public void ADeepCloneCopiesEveryLevel()
    {
        JsonValue instance = JsonValue.MakeObject();
        instance.Set("nested", JsonValue.MakeObject());
        instance.Get("nested")!.Set("value", JsonValue.MakeNumber(1));

        JsonValue copy = instance.Clone();
        copy.Get("nested")!.Set("value", JsonValue.MakeNumber(2));

        Assert.Equal(1, instance.Get("nested")!.Get("value")!.AsInt());
        Assert.Equal(2, copy.Get("nested")!.Get("value")!.AsInt());
    }

    [Fact]
    public void RemoveDropsAMember()
    {
        JsonValue instance = JsonValue.MakeObject();
        instance.Set("a", JsonValue.MakeNumber(1));
        instance.Set("b", JsonValue.MakeNumber(2));

        Assert.True(instance.Remove("a"));
        Assert.False(instance.Remove("a"));
        Assert.Equal(1, instance.Count);
        Assert.Equal("b", instance.KeyAt(0).ToString());
    }

    [Fact]
    public void TheTypedReadsFallBackRatherThanFailing()
    {
        JsonValue value = new JsonValue("not a number");

        // A wire field of the wrong type reads as the default, so one bad field does not take
        // the whole message down.
        Assert.Equal(-1.0, value.AsNumber(-1.0));
        Assert.Equal(-1, value.AsInt(-1));
        Assert.True(value.AsBool(true));
    }
}
