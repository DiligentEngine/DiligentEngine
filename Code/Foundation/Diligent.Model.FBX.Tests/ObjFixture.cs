using System;
using System.IO;

namespace Diligent.Model.FBX.Tests;

/// Writes a Wavefront OBJ, and its material library, to a scratch file.
///
/// OBJ rather than FBX because it is TEXT: a fixture can be written in the test and read by eye,
/// where an FBX would have to be a checked in binary nobody can diff. ufbx reads both through the
/// same path, so the geometry, material and node handling under test are the same ones an FBX
/// exercises. What OBJ cannot reach is skinning and animation, which it has no way to express.
///
/// DISPOSABLE where the Beef had a destructor: the scratch files are removed on the way out, and a
/// finalizer is the wrong place for file work.
internal sealed class ObjFixture : IDisposable
{
    private readonly string m_materialPath = string.Empty;

    /// `writeLibrary` false names a material library in the OBJ and then does NOT write it, which
    /// is the absent sidecar case: the reference has to be there for the loader to go looking, or
    /// there is nothing to fail to find.
    public ObjFixture(string name, string contents, string materialLibrary = "",
        bool writeLibrary = true)
    {
        Path = $"scratch_fbx_{name}.obj";

        // The mtllib line is written HERE rather than in the fixture text, so the reference and the
        // file it names cannot drift apart. They did: a fixture said one name while the library was
        // written under another, and the material simply never loaded, which looks exactly like a
        // loader that drops materials.
        string document = string.Empty;
        if (materialLibrary.Length > 0)
        {
            string libraryPath = $"scratch_fbx_{name}.mtl";
            if (writeLibrary)
            {
                m_materialPath = libraryPath;
                File.WriteAllText(m_materialPath, materialLibrary);
            }

            document = $"mtllib {libraryPath}\n";
        }

        File.WriteAllText(Path, document + contents);
    }

    public string Path { get; }

    public void Dispose()
    {
        File.Delete(Path);
        if (m_materialPath.Length > 0)
        {
            File.Delete(m_materialPath);
        }
    }
}
