namespace Diligent.Xml.Tests;

using System.Collections.Generic;
using Xunit;

/// Reading an XML property list into plain values.
public class PropertyListTests
{
    [Fact]
    public void APropertyListReadsAsDictsArraysAndScalars()
    {
        const string text = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" "
            + "\"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n"
            + "<plist version=\"1.0\"><dict>"
            + "<key>name</key><string>sheet.png</string>"
            + "<key>format</key><integer>2</integer>"
            + "<key>scale</key><real>0.5</real>"
            + "<key>rotated</key><true/>"
            + "<key>list</key><array><integer>1</integer><false/></array>"
            + "<key>inner</key><dict><key>size</key><string>{4,8}</string></dict>"
            + "</dict></plist>";

        Assert.Equal(XmlResult.Ok, PropertyList.Read(text, out object? root));
        Dictionary<string, object> dict = Assert.IsType<Dictionary<string, object>>(root);
        Assert.Equal("sheet.png", dict["name"]);
        Assert.Equal(2L, dict["format"]);
        Assert.Equal(0.5, PropertyList.Number(dict, "scale"));
        Assert.Equal(2.0, PropertyList.Number(dict, "format"));
        Assert.True((bool)dict["rotated"]);
        Assert.Equal(new List<object> { 1L, false }, dict["list"]);
        Assert.True(PropertyList.TryGet(dict, "inner", out Dictionary<string, object> inner));
        Assert.Equal("{4,8}", inner["size"]);
        Assert.False(PropertyList.TryGet(dict, "name", out long _));
    }

    [Fact]
    public void ADocumentThatIsNotAPropertyListIsRefused()
    {
        Assert.Equal(XmlResult.SyntaxError, PropertyList.Read("<root/>", out _));
        Assert.Equal(XmlResult.SyntaxError,
            PropertyList.Read("<plist><dict><key>a</key></dict></plist>", out _));
        Assert.Equal(XmlResult.SyntaxError,
            PropertyList.Read("<plist><integer>x</integer></plist>", out _));
        Assert.NotEqual(XmlResult.Ok, PropertyList.Read("<plist>", out _));
    }
}
