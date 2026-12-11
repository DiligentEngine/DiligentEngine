using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Image.IO;
using Diligent.Imaging;

namespace Diligent.Textures.Pipeline;

/// Authoring helpers that configure a texture asset for a source, and load a cube's faces.
///
/// An asset is filled IN PLACE rather than returned, as the Beef's was.
public static class TextureImporter
{
    /// A standard surface texture, with mips and anisotropy.
    public static void Import2D(string path, ImageColorSpace colorSpace, TextureAsset outAsset)
    {
        ArgumentNullException.ThrowIfNull(outAsset);

        outAsset.FileName.Set(path);
        outAsset.SetupFor3D();
        outAsset.ColorSpace = colorSpace;
    }

    /// A radiance sky: linear, clamped, and without mips.
    public static void ImportEquirectangular(string path, TextureAsset outAsset)
    {
        ArgumentNullException.ThrowIfNull(outAsset);

        outAsset.FileName.Set(path);
        outAsset.SetupForEquirectangularSkybox();
    }

    /// A cube sky from six face files. The FIRST is what the asset stores; the rest derive from its
    /// naming at cook time.
    public static void ImportCubemap(string firstFacePath, TextureAsset outAsset)
    {
        ArgumentNullException.ThrowIfNull(outAsset);

        outAsset.FileName.Set(firstFacePath);
        outAsset.SetupForCubemapSkybox();
    }

    /// Loads six faces into one buffer, concatenated in cube order, which is the layout a six layer
    /// texture expects.
    ///
    /// Every face has to be square, the same size and the same format; the caller supplies the
    /// explicit paths.
    public static Result LoadCubemap(IReadOnlyList<string> facePaths, List<byte> outPixels,
        out uint outFaceSize)
    {
        ArgumentNullException.ThrowIfNull(facePaths);
        ArgumentNullException.ThrowIfNull(outPixels);

        outFaceSize = 0;
        if (facePaths.Count != 6)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        List<Imaging.Image> faces = [];
        uint faceSize = 0;
        int faceBytes = 0;

        for (int i = 0; i < 6; i++)
        {
            Imaging.Image face = new Imaging.Image();
            faces.Add(face);
            if (!ImageIO.LoadImage(facePaths[i], face).IsOk)
            {
                return Result.Fail(ErrorCode.Unknown);
            }

            if (face.Width != face.Height)
            {
                // A cube face is square.
                return Result.Fail(ErrorCode.Unknown);
            }

            if (i == 0)
            {
                faceSize = face.Width;
                faceBytes = face.PixelData.Length;
            }
            else if ((face.Width != faceSize) || (face.PixelData.Length != faceBytes)
                || (face.Format != faces[0].Format))
            {
                // Every face has to match.
                return Result.Fail(ErrorCode.Unknown);
            }
        }

        if ((faceSize == 0) || (faceBytes == 0))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        outPixels.Clear();
        foreach (Imaging.Image face in faces)
        {
            outPixels.AddRange(face.PixelData);
        }

        outFaceSize = faceSize;
        return Result.Ok;
    }
}
