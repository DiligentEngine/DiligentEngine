namespace Diligent.Pipeline.Importer;

/// One fact about a part a file would make, read from the file (IFileImporter.DescribePart):
/// "Triangles", "4,992".
public sealed class ImportPartFact
{
    public ImportPartFact(string label, string value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }

    public string Value { get; }
}
