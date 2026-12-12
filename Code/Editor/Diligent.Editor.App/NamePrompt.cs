using System;
using System.Text;
using Diligent.GUI;
using Diligent.Core;

namespace Diligent.Editor.App;

// The name prompt: a small window over its markup (Data/Editor/NamePrompt.xml) that asks for one
// name, for whatever is about to be made where the user already is (a new group in the Assets panel
// or the group picker, a new asset in the Assets panel). It makes nothing itself: its request says
// how a name is refused and what accepting makes, and gets the accepted name. The name is checked as
// it is typed; while it is refused the accept button does nothing and the line under the field says
// why, and otherwise that line says what will be made. Enter accepts; Escape or Cancel closes.

/// What a name prompt asks for.
public sealed class NameRequest
{
    /// The window's title ("New Group in Models").
    public string Title = string.Empty;

    /// The name it starts with, selected so typing replaces it.
    public string Suggested = string.Empty;

    /// The accept button's text ("Create"); empty: the markup's.
    public string Accept = string.Empty;

    /// A secret (a keystore's password): the field shows bullets and lets nothing be copied out.
    public bool Secret;

    /// Why `name` is refused, appended to `outWhy` (nothing: accepted); null accepts any.
    public System.Action<string, StringBuilder>? Refusal { get; set; }

    /// What accepting `name` makes, appended to `outText` ("Makes the group Props in Models.");
    /// null says nothing.
    public System.Action<string, StringBuilder>? Describe { get; set; }

    /// Gets the accepted name, after the prompt has closed.
    public System.Action<string>? Accepted { get; set; }
}

public sealed class NamePrompt
{
    /// Its markup, under the data root.
    public const string MarkupPath = "Editor/NamePrompt.xml";

    public const float Width = 400.0f;

    public const float Height = 160.0f;

    // The body's: the window holds them.
    private TextField m_name = null!;
    private Label m_why = null!;
    private Button m_accept = null!;
    private Window m_window = null!;
    private NameRequest m_request = null!;

    private NamePrompt()
    {
    }

    /// Its window.
    public Window Window => m_window;

    public bool IsOpen => m_window.IsOpen;

    /// Opens it over `root` with `body` (the markup's) for `request`. Its Accepted is told the name
    /// after it closes. Null when `body` lacks its parts.
    public static NamePrompt? Open(SceneRoot root, Node? body, NameRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (body == null)
        {
            return null;
        }

        if ((body.FindElement("name-prompt-name") is not TextField name)
            || (body.FindElement("name-prompt-why") is not Label why)
            || (body.FindElement("name-prompt-accept") is not Button accept))
        {
            return null;
        }

        Button? cancel = body.FindElement("name-prompt-cancel") as Button;
        NamePrompt prompt = new NamePrompt
        {
            m_name = name,
            m_why = why,
            m_accept = accept,
            m_request = request,
        };

        Window window = new Window
        {
            Title = request.Title,
            Size = new Float2(Width, Height),
        };
        prompt.m_window = window;
        window.AddClass("name-prompt-window");
        window.Content.AddChild(body);
        if (request.Accept.Length > 0)
        {
            accept.Text = request.Accept;
        }

        name.SetOnTextChanging(text => prompt.Check());
        name.SetOnSubmit(text => prompt.Commit());
        accept.SetOnClick(prompt.Commit);
        cancel?.SetOnClick(window.Close);
        name.IsPassword = request.Secret;
        name.Text = request.Suggested;
        prompt.Check();
        window.OpenModal(root);
        _ = name.FocusElement();
        name.SelectAll();
        return prompt;
    }

    /// Closes it if it is open: the Beef's destructor did this as the prompt went.
    public void CloseIfOpen()
    {
        if ((m_window != null) && m_window.IsOpen)
        {
            m_window.Close();
        }
    }

    /// Why `name` is refused (empty: accepted).
    private string Refused(string name)
    {
        StringBuilder why = new StringBuilder();
        m_request.Refusal?.Invoke(name, why);
        return why.ToString();
    }

    /// The accept button waits while the name is refused, the line under the name saying why (red),
    /// else what it makes.
    private void Check()
    {
        string refused = Refused(m_name.Text);
        m_accept.Enabled = refused.Length == 0;
        if (refused.Length == 0)
        {
            m_why.RemoveClass("refused");
            StringBuilder makes = new StringBuilder();
            m_request.Describe?.Invoke(m_name.Text, makes);
            m_why.Text = makes.ToString();
        }
        else
        {
            m_why.AddClass("refused");
            m_why.Text = refused;
        }
    }

    /// Accept (or Enter in the name): a refused name waits, the line saying why; else it closes,
    /// then the request is told the name.
    private void Commit()
    {
        string chosen = m_name.Text;
        if (Refused(chosen).Length > 0)
        {
            // It waits; the line says why.
            return;
        }

        System.Action<string>? accepted = m_request.Accepted;
        m_request.Accepted = null;
        m_window.Close();
        accepted?.Invoke(chosen);
    }
}
