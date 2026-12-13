using Diligent.Editor.Mcp;
using Diligent.Json;
using Diligent.Mcp;
using Xunit;
using static Diligent.Integration.Mcp.McpCalls;

namespace Diligent.Integration.Mcp;

/// gui_validate: a document that builds is valid with the asset guids it names; a document that
/// does not build is invalid with its error's level; a sheet always reads, its unknown property a
/// warning on its rule's line.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class GuiValidateToolTests
{
    [Fact]
    public void ADocumentThatBuildsOneThatDoesNotASheetsWarning()
    {
        McpServer server = new McpServer();
        GuiValidateTool.Register(server);

        JsonValue good = CallOk(server, "gui_validate",
            With(With(Obj(), "kind", "document"), "source",
                "<Panel class=\"hud\">\n"
                + "  <Image src=\"{0b9d6a52-1c1e-4e0f-9a43-7d2f61c0aa01}\"/>\n"
                + "  <Label text=\"0\"/>\n"
                + "</Panel>\n"));
        Assert.True(good.Get("valid")!.AsBool(), good.Get("diagnostics")!.ToString());
        Assert.Equal(1, good.Get("references")!.Count);
        Assert.Contains("0b9d6a52",
            good.Get("references")!.At(0)!.AsString().ToLowerInvariant());

        JsonValue broken = CallOk(server, "gui_validate",
            With(With(Obj(), "kind", "document"), "source",
                "<Panel>\n  <Label text=\"0\">\n</Panel\n"));
        Assert.False(broken.Get("valid")!.AsBool());
        Assert.True(broken.Get("diagnostics")!.Count > 0);
        Assert.Equal("error", broken.Get("diagnostics")!.At(0)!.Get("level")!.AsString());

        // The name check reports the line of the rule holding the property.
        JsonValue sheet = CallOk(server, "gui_validate",
            With(With(Obj(), "kind", "sheet"), "source",
                ".a { padding: 2px; }\n\n.hud { padding: 8px; not-a-property: 3; }\n"));
        Assert.True(sheet.Get("valid")!.AsBool());
        Assert.True(sheet.Get("diagnostics")!.Count > 0);
        JsonValue warning = sheet.Get("diagnostics")!.At(0)!;
        Assert.Equal("warning", warning.Get("level")!.AsString());
        Assert.Equal(3.0, warning.Get("line")!.AsNumber());
        Assert.Contains("not-a-property", warning.Get("message")!.AsString());
    }
}
