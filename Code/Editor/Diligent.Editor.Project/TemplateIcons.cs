using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core.IO;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// The icons the editor shows an export preset by: its platform's built-in one, or an Android
/// template's own (an SVG file in its bundle, IconFile, named by the manifest's Icon). The built-in
/// set is drawn for the engine, no third-party marks.
public static class TemplateIcons
{
    /// The icon's file in a template bundle, the one creating a template writes.
    public const string IconFile = "icon.svg";

    /// A desktop of no named OS: a monitor on a stand.
    private const string Desktop = """
        <svg viewBox="0 0 24 24">
          <rect x="2.5" y="4" width="19" height="13" rx="1.5" fill="none" stroke="#E0E0E0" stroke-width="1.5"/>
          <path d="M9 21h6M12 17v4" fill="none" stroke="#E0E0E0" stroke-width="1.5" stroke-linecap="round"/>
        </svg>
        """;

    /// Windows desktop: a monitor on a stand, four panes on its screen.
    private const string Windows = """
        <svg viewBox="0 0 24 24">
          <rect x="2.5" y="4" width="19" height="13" rx="1.5" fill="none" stroke="#E0E0E0" stroke-width="1.5"/>
          <path d="M9 21h6M12 17v4" fill="none" stroke="#E0E0E0" stroke-width="1.5" stroke-linecap="round"/>
          <rect x="7.5" y="7" width="4" height="3" fill="#E0E0E0"/>
          <rect x="12.5" y="7" width="4" height="3" fill="#E0E0E0"/>
          <rect x="7.5" y="11" width="4" height="3" fill="#E0E0E0"/>
          <rect x="12.5" y="11" width="4" height="3" fill="#E0E0E0"/>
        </svg>
        """;

    /// Linux desktop: a monitor on a stand, a shell prompt on its screen.
    private const string Linux = """
        <svg viewBox="0 0 24 24">
          <rect x="2.5" y="4" width="19" height="13" rx="1.5" fill="none" stroke="#E0E0E0" stroke-width="1.5"/>
          <path d="M9 21h6M12 17v4" fill="none" stroke="#E0E0E0" stroke-width="1.5" stroke-linecap="round"/>
          <path d="M6.5 8l3 2.5-3 2.5" fill="none" stroke="#E0E0E0" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"/>
          <path d="M11 13.5h5" fill="none" stroke="#E0E0E0" stroke-width="1.6" stroke-linecap="round"/>
        </svg>
        """;

    /// Handheld: a wide body, its screen between a d-pad and two buttons.
    private const string Handheld = """
        <svg viewBox="0 0 24 24">
          <rect x="1.5" y="6.5" width="21" height="11" rx="3.5" fill="none" stroke="#E0E0E0" stroke-width="1.5"/>
          <rect x="7.5" y="8.5" width="9" height="7" rx="0.8" fill="none" stroke="#E0E0E0" stroke-width="1.2"/>
          <path d="M4.5 12h2M5.5 11v2" fill="none" stroke="#E0E0E0" stroke-width="1.2" stroke-linecap="round"/>
          <circle cx="18.6" cy="11" r="0.9" fill="#E0E0E0"/>
          <circle cx="19.6" cy="13.2" r="0.9" fill="#E0E0E0"/>
        </svg>
        """;

    /// Web: a globe, its outline, an equator and a meridian's two halves.
    private const string Web = """
        <svg viewBox="0 0 24 24">
          <circle cx="12" cy="12" r="9" fill="none" stroke="#E0E0E0" stroke-width="1.5"/>
          <path d="M3 12h18M12 3c-3 3.2-3 14.8 0 18M12 3c3 3.2 3 14.8 0 18" fill="none" stroke="#E0E0E0" stroke-width="1.3"/>
          <path d="M4.6 7.5h14.8M4.6 16.5h14.8" fill="none" stroke="#E0E0E0" stroke-width="1"/>
        </svg>
        """;

    /// Phone: a tall rounded body, a speaker slot and a home bar.
    private const string Phone = """
        <svg viewBox="0 0 24 24">
          <rect x="6.5" y="2.5" width="11" height="19" rx="2.2" fill="none" stroke="#E0E0E0" stroke-width="1.5"/>
          <path d="M10.5 5h3M10 18.5h4" fill="none" stroke="#E0E0E0" stroke-width="1.3" stroke-linecap="round"/>
        </svg>
        """;


    /// A built-in icon's SVG by name; empty when there is no such icon.
    public static string BuiltInSvg(string name) => name switch
    {
        "desktop" => Desktop,
        "windows" => Windows,
        "linux" => Linux,
        "handheld" => Handheld,
        "web" => Web,
        "phone" => Phone,
        _ => string.Empty,
    };

    /// The built-in icon of `platform`: the export platform's, or the plain desktop for a platform
    /// not among them.
    public static string DefaultName(string platform)
    {
        ExportPlatform? known = ExportPlatform.Find(platform);
        return (known == null) ? "desktop" : known.Value.Icon;
    }

    /// The SVG a template is shown by: the icon file in its bundle, or (a bundle from before icons,
    /// an unreadable file) its platform's built-in icon.
    public static string SvgFor(ExportTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        if ((template.Icon.Length > 0) && (template.Directory.Length > 0))
        {
            List<byte> bytes = [];
            if (FileSystem.ReadFile(IoPath.Join(template.Directory, template.Icon), bytes).IsOk
                && (bytes.Count > 0))
            {
                return Encoding.UTF8.GetString(bytes.ToArray());
            }
        }

        return BuiltInSvg(DefaultName(template.Platform));
    }
}
