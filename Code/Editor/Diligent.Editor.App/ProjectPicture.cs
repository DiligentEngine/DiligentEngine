using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Image.IO;

namespace Diligent.Editor.App;

/// The picture a project is shown by: the thumbnail the editor keeps in the project's editor folder
/// (EditorProject.ThumbnailPath), else the project's initial on a quiet tile. Its size and corners
/// are the sheet's (`.project-picture`, and a class of the caller's: the home's header, a manager's
/// row).
public static class ProjectPicture
{
    /// The picture of the project named `name` in `projectDirectory`, with the class `size` (the
    /// sheet's size for where it shows): its thumbnail when one reads (an empty directory never
    /// does), else its initial. The image a thumbnail shows is added to `keep`, which must outlive
    /// the picture.
    public static Node Make(string projectDirectory, string name, string size,
        List<Imaging.Image> keep)
    {
        ArgumentNullException.ThrowIfNull(keep);
        if (!string.IsNullOrEmpty(projectDirectory))
        {
            Imaging.Image image = new Imaging.Image();
            if (ImageIO.LoadImage(EditorProject.ThumbnailPath(projectDirectory), image).IsOk)
            {
                // The picture borrows it.
                keep.Add(image);
                GUI.Image picture = new GUI.Image();
                picture.AddClass("project-picture");
                picture.AddClass(size);
                picture.Fit = ObjectFit.Cover;
                picture.SetDrawable(new ImageDrawable(image));
                return picture;
            }
        }

        // No picture yet: the project's initial on a quiet tile.
        Panel tile = new Panel();
        tile.AddClass("project-picture");
        tile.AddClass("project-initial");
        tile.AddClass(size);
        string initial = "?";
        if (!string.IsNullOrEmpty(name))
        {
            // The first TEXT ELEMENT, not the first char: a name starting with an emoji or any
            // other surrogate pair shows that character whole, as the Beef's DecodedChars gave.
            System.Globalization.StringInfo info = new System.Globalization.StringInfo(name);
            initial = info.SubstringByTextElements(0, 1);
        }

        Label letter = new Label
        {
            Text = initial,
        };
        tile.AddChild(letter);
        return tile;
    }
}
