using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.GUI;
using Diligent.Runtime;
using Diligent.Core;

namespace Diligent.Editor.App;

// Add Native Code's dialog: a small window over its markup (Data/Editor/AddNativeCode.xml) that asks
// which parts of the game's plugin package to scaffold, a check box per part kind. A part the package
// already has shows checked and cannot be unchecked; Engine starts checked for a package not made
// yet. Add is enabled while a part the package lacks is checked, and the line under the boxes says
// what it makes. It makes nothing itself: Add hands the parts to make to the request. Escape or
// Cancel closes.

/// What Add Native Code's dialog asks about.
public sealed class NativeCodeRequest
{
    /// The package's path in the project ("Plugins/MyGame").
    public string Path = string.Empty;

    /// The parts the package has (none: not made yet).
    public List<PluginPartKind> Existing { get; } = [];

    /// Gets the parts to make, in load order, after the dialog has closed.
    public ChosenParts? Accepted { get; set; }

    /// The parts to make, in load order.
    public delegate void ChosenParts(ReadOnlySpan<PluginPartKind> parts);
}

public sealed class NativeCodeDialog
{
    /// Its markup, under the data root.
    public const string MarkupPath = "Editor/AddNativeCode.xml";

    public const float Width = 560.0f;

    public const float Height = 260.0f;

    // The body's: the window holds them. One per kind, in the kinds' order.
    private readonly CheckBox[] m_boxes = new CheckBox[PluginPartKinds.Count];

    private Label m_what = null!;
    private Button m_add = null!;
    private Window m_window = null!;
    private NativeCodeRequest m_request = null!;

    private NativeCodeDialog()
    {
    }

    /// Its window.
    public Window Window => m_window;

    public bool IsOpen => m_window.IsOpen;

    /// The check box of `kind`'s id in the markup: native-code-&lt;kind, lower case&gt;.
    public static string BoxId(PluginPartKind kind) =>
        "native-code-" + kind.ToString().ToLowerInvariant();

    /// Opens it over `root` with `body` (the markup's) for `request`. Its Accepted is told the parts
    /// after it closes. Null when `body` lacks its parts.
    public static NativeCodeDialog? Open(SceneRoot root, Node? body, NativeCodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (body == null)
        {
            return null;
        }

        Label? what = body.FindElement("native-code-what") as Label;
        Button? add = body.FindElement("native-code-add") as Button;
        Button? cancel = body.FindElement("native-code-cancel") as Button;
        CheckBox[] boxes = new CheckBox[PluginPartKinds.Count];
        bool complete = (what != null) && (add != null);
        for (int i = 0; i < PluginPartKinds.Count; i++)
        {
            CheckBox? box = body.FindElement(BoxId((PluginPartKind)i)) as CheckBox;
            complete &= box != null;
            if (box != null)
            {
                boxes[i] = box;
            }
        }

        if (!complete)
        {
            return null;
        }

        NativeCodeDialog dialog = new NativeCodeDialog
        {
            m_what = what!,
            m_add = add!,
            m_request = request,
        };
        boxes.CopyTo(dialog.m_boxes, 0);

        Window window = new Window
        {
            Title = (request.Existing.Count == 0)
                ? "Add Native Code"
                : "Add Native Code Parts",
            Size = new Float2(Width, Height),
        };
        dialog.m_window = window;
        window.AddClass("add-native-code-window");
        window.Content.AddChild(body);
        for (int i = 0; i < PluginPartKinds.Count; i++)
        {
            PluginPartKind kind = (PluginPartKind)i;
            bool there = request.Existing.Contains(kind);
            boxes[i].Checked = there
                || ((request.Existing.Count == 0) && (kind == PluginPartKind.Engine));
            boxes[i].Enabled = !there;
            boxes[i].SetOnToggled(on => dialog.Check());
        }

        add!.SetOnClick(dialog.Commit);
        cancel?.SetOnClick(window.Close);
        dialog.Check();
        window.OpenModal(root);
        return dialog;
    }

    /// Open as it goes, it closes. What the Beef's destructor did.
    public void CloseIfOpen()
    {
        if ((m_window != null) && m_window.IsOpen)
        {
            m_window.Close();
        }
    }

    /// The parts checked that the package lacks, in load order, appended.
    public void Chosen(List<PluginPartKind> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);
        for (int i = 0; i < PluginPartKinds.Count; i++)
        {
            PluginPartKind kind = (PluginPartKind)i;
            if (m_boxes[i].Checked && !m_request.Existing.Contains(kind))
            {
                outParts.Add(kind);
            }
        }
    }

    /// Add waits while no part the package lacks is checked; the line under the boxes says what it
    /// makes.
    private void Check()
    {
        List<PluginPartKind> parts = [];
        Chosen(parts);
        m_add.Enabled = parts.Count > 0;
        if (parts.Count == 0)
        {
            m_what.Text = "Check a part the package does not have yet.";
            return;
        }

        StringBuilder names = new StringBuilder();
        foreach (PluginPartKind kind in parts)
        {
            if (names.Length > 0)
            {
                _ = names.Append(", ");
            }

            _ = names.Append(kind.ToString());
        }

        string plural = (parts.Count == 1) ? string.Empty : "s";
        m_what.Text = (m_request.Existing.Count == 0)
            ? string.Create(CultureInfo.InvariantCulture,
                $"Makes {m_request.Path} with its {names} part{plural}, and enables it.")
            : string.Create(CultureInfo.InvariantCulture,
                $"Adds the {names} part{plural} to {m_request.Path}.");
    }

    /// Add: nothing while no part is chosen; else it closes, then the request is told the parts.
    private void Commit()
    {
        List<PluginPartKind> parts = [];
        Chosen(parts);
        if (parts.Count == 0)
        {
            return;
        }

        NativeCodeRequest.ChosenParts? accepted = m_request.Accepted;
        m_request.Accepted = null;
        m_window.Close();
        accepted?.Invoke(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(parts));
    }
}
