using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

/// What a dialog's button does, beyond its answer: the sheet styles each by a class of its name.
public enum DialogRole : byte
{
    Normal,

    /// The default: focused when the dialog opens.
    Primary,

    /// What `back` (Escape) and the close button answer.
    Cancel,

    /// Destroys something: never the default on its own.
    Destructive,
}

/// DialogRole's own two members, which it carried itself in the Beef: a Beef enum may declare
/// methods and a C# enum may not, so they sit beside it. Name is an extension, so that
/// `role.Name()` still reads about the way the Beef's `role.Name` did.
///
/// It is the only one of the module's 66 enums that is more than its cases.
public static class DialogRoles
{
    /// Its class name: "primary", "cancel", "destructive" or "normal".
    public static string Name(this DialogRole role) => role switch
    {
        DialogRole.Primary => "primary",
        DialogRole.Cancel => "cancel",
        DialogRole.Destructive => "destructive",
        _ => "normal",
    };

    /// The role of that name; Normal for any other.
    public static DialogRole Named(ReadOnlySpan<char> name)
    {
        if (name.Equals("primary", StringComparison.Ordinal))
        {
            return DialogRole.Primary;
        }

        if (name.Equals("cancel", StringComparison.Ordinal))
        {
            return DialogRole.Cancel;
        }

        if (name.Equals("destructive", StringComparison.Ordinal))
        {
            return DialogRole.Destructive;
        }

        return DialogRole.Normal;
    }
}

[GuiReflect(true)]
public partial class MessageBox : Window
{
    public enum Buttons
    {
        Ok,
        OkCancel,
        YesNo,
    }

    public enum Result
    {
        Ok,
        Cancel,
        Yes,
        No,
    }

    private const float Pad = 16.0f;
    private const float Gap = 14.0f;
    private const float BoxWidth = 380.0f;
    private const float ButtonWidth = 84.0f;
    private const float ButtonHeight = 30.0f;
    private const float ButtonGap = 10.0f;

    private readonly Label m_message;
    private readonly Panel m_buttonRow;
    private readonly List<Button> m_buttons = [];

    /// Each button's result name, in order.
    private readonly List<string> m_results = [];

    /// And its role.
    private readonly List<DialogRole> m_roles = [];

    private System.Action<Result>? m_onResult;
    private string m_resultName = string.Empty;

    // The page it was shown from, while it is open.
    private Node? m_home;

    private int m_homeIndex;

    public MessageBox()
    {
        Tag = "messagebox";

        // What a screen reader takes it for.
        AccessRoleName = "dialog";

        // The content flows: the message (wrapping) above a row of buttons at the right.
        UIWidget content = (UIWidget)Content;
        using (new StyleWriteScope(content))
        {
            content.EditLayoutStyle(st =>
            {
                st.Direction = FlexDirection.Column;
                st.AlignItems = Align.Stretch;
                st.RowGap = Gap;
            });

            content.Padding = new Thickness(Pad);
        }

        m_message = new Label();

        // White-space inherits under a sheet: the theme wraps it, keeping its lines.
        m_message.AddClass("dialogmessage");

        // Its own values, which a sheet returns to.
        using (new StyleWriteScope(m_message))
        {
            // A message wraps, and keeps the lines it is written in (a list).
            m_message.WhiteSpace = TextWhiteSpace.PreWrap;
            m_message.SetTextAlignment(TextHAlign.Start, TextVAlign.Top);
            m_message.EditLayoutStyle(st => st.Grow = 1.0f);
        }

        content.AddChild(m_message);
        m_buttonRow = new Panel
        {
            Tag = "dialogbuttons",
        };

        using (new StyleWriteScope(m_buttonRow))
        {
            m_buttonRow.EditLayoutStyle(st =>
            {
                st.Direction = FlexDirection.Row;
                st.JustifyContent = Justify.End;
                st.ColumnGap = ButtonGap;
                st.Shrink = 0.0f;
            });
        }

        content.AddChild(m_buttonRow);

        // Its own values, which a sheet returns to.
        using (new StyleWriteScope(this))
        {
            Resizable = false;
            Size = new Float2(BoxWidth, 180.0f);
            LayoutContent();
        }

        // Open, the default button takes focus (else the cancel one: never a destructive one
        // alone).
        _ = AddEventListener(EventType.Toggle, e =>
        {
            if (!ReferenceEquals(e.Target, this) || !((ToggleEvent)e).Open)
            {
                return;
            }

            Button? focus = DefaultButton;
            if (focus != null)
            {
                focus.RequestFocus();
            }
            else
            {
                ButtonAt(CancelIndex)?.RequestFocus();
            }
        });
    }

    /// The button focused when it opens: the primary one, else the last that destroys nothing.
    /// Null with none (only destructive buttons).
    public Button? DefaultButton
    {
        get
        {
            for (int i = 0; i < m_roles.Count; i++)
            {
                if (m_roles[i] == DialogRole.Primary)
                {
                    return m_buttons[i];
                }
            }

            for (int i = m_roles.Count - 1; i >= 0; i--)
            {
                if (m_roles[i] != DialogRole.Destructive)
                {
                    return m_buttons[i];
                }
            }

            return null;
        }
    }

    /// The last answer: "ok", "cancel", "yes" or "no" (empty: none yet).
    [GuiProperty]
    public string ResultName => m_resultName;

    public string Message => m_message.Text;

    public int ButtonCount => m_buttons.Count;

    // Its close button and `back` (Escape, a pad's East) pick the cancel button's result: the one
    // whose role is cancel (Cancel, No), else the first.
    public override bool AnswersBack => true;

    // The button `back` answers with: the cancel one, else the first.
    private int CancelIndex
    {
        get
        {
            for (int i = 0; i < m_roles.Count; i++)
            {
                if (m_roles[i] == DialogRole.Cancel)
                {
                    return i;
                }
            }

            return 0;
        }
    }

    /// Sets the title, message, and which buttons to show.
    public void Configure(ReadOnlySpan<char> title, ReadOnlySpan<char> message, Buttons buttons)
    {
        Title = title.ToString();
        m_message.Text = message.ToString();
        BuildButtons(buttons);
        LayoutContent();
    }

    public void SetOnResult(System.Action<Result>? callback) => m_onResult = callback;

    /// Adds a button of its own after the standard ones: `text` its label (a verb: "Delete"),
    /// `resultName` what ResultName reads (and the change event reports) when it is pressed,
    /// `role` what else it does (the default, the cancel, a destructive one).
    public Button AddButton(ReadOnlySpan<char> text, ReadOnlySpan<char> resultName,
        DialogRole role = DialogRole.Normal)
    {
        Button button = MakeButton(resultName, role);
        button.Text = text.ToString();
        LayoutContent();
        return button;
    }

    /// Its buttons, none: for a dialog of the caller's own verbs (AddButton).
    public void ClearButtons()
    {
        foreach (Button b in m_buttons)
        {
            b.RemoveFromParent();
        }

        m_buttons.Clear();
        m_results.Clear();
        m_roles.Clear();
        LayoutContent();
    }

    public DialogRole GetButtonRole(int index) =>
        ((index >= 0) && (index < m_roles.Count)) ? m_roles[index] : DialogRole.Normal;

    public void SetMessageColor(Color color) => m_message.TextColor = color;

    public Button? ButtonAt(int index) => (index < m_buttons.Count) ? m_buttons[index] : null;

    // `MessageBox id="confirm" title="Delete?" text="..." buttons="ok-cancel"` waits in its page,
    // unseen, until shown (Show, a script's show()); answered, it goes back there, its `result`
    // the answer, reported as `change`. `buttons` is ok, ok-cancel or yes-no, or the caller's own
    // verbs, each `Text:result:role` and bar separated
    // (`buttons="Cancel:cancel:cancel|Delete:delete:destructive"`); a missing result is the text
    // in lower case, a missing role normal.
    public override bool SetMarkupAttribute(ReadOnlySpan<char> name, ReadOnlySpan<char> value)
    {
        if (name.Equals("text", StringComparison.Ordinal))
        {
            m_message.Text = value.ToString();
            LayoutContent();
            return true;
        }

        if (name.Equals("buttons", StringComparison.Ordinal))
        {
            ReadOnlySpan<char> v = ParseUtil.Trim(value);
            if (v.Equals("ok-cancel", StringComparison.Ordinal)
                || v.Equals("yes-no", StringComparison.Ordinal)
                || v.Equals("ok", StringComparison.Ordinal)
                || (v.Length == 0))
            {
                BuildButtons(v.Equals("ok-cancel", StringComparison.Ordinal)
                    ? Buttons.OkCancel
                    : (v.Equals("yes-no", StringComparison.Ordinal)
                        ? Buttons.YesNo
                        : Buttons.Ok));
            }
            else
            {
                BuildVerbs(v);
            }

            LayoutContent();
            if (!IsOpen)
            {
                // Written in a page: unseen until shown.
                Displayed = false;
            }

            return true;
        }

        return base.SetMarkupAttribute(name, value);
    }

    /// Opens it, modal, in the GUI it is in (it comes back to where it was); false when it is in
    /// none (a box shows over a tree: one with no parent has nothing to show over).
    public bool Show()
    {
        if (IsOpen)
        {
            return true;
        }

        Node? root = RootNode;
        if ((root == null) || ReferenceEquals(root, this))
        {
            return false;
        }

        // Shown again while its exit plays, its page is still the one it came from.
        Node? home = Parent;
        if ((home != null) && (m_home == null))
        {
            m_home = home;
            m_homeIndex = home.GetChildIndex(this);
        }

        Displayed = true;
        OpenModal(root);
        return true;
    }

    public override void RequestClose()
    {
        if (m_results.Count == 0)
        {
            Close();
        }
        else
        {
            Finish(m_results[CancelIndex]);
        }
    }

    // Its title (the window's), message and buttons take its font.
    protected override void OnTextStyleChange()
    {
        base.OnTextStyleChange();
        if (m_message == null)
        {
            // May run mid-construction.
            return;
        }

        ShareTextStyle(m_message, false);
        foreach (Button b in m_buttons)
        {
            ShareTextStyle(b, false);
        }

        // The font sizes the message.
        LayoutContent();
    }

    // Refused as it opened (an unattended run): its cancel's answer, as if it was pressed.
    protected override void OnModalRefused()
    {
        if (m_results.Count == 0)
        {
            base.OnModalRefused();
            return;
        }

        m_resultName = m_results[CancelIndex];

        // A standard one also answers as its Result.
        for (int i = 0; i < 4; i++)
        {
            if (string.Equals(MessageBoxDetail.Names[i], m_resultName, StringComparison.Ordinal)
                && (m_onResult != null))
            {
                m_onResult((Result)i);
            }
        }

        SendEvent(new Event(EventType.Changed, this));
    }

    // Shown from a page: back there, unseen, once its exit has played.
    protected override void OnWindowGone()
    {
        if (m_home == null)
        {
            return;
        }

        Node home = m_home;
        m_home = null;
        Displayed = false;
        if (!ReferenceEquals(Parent, home))
        {
            _ = home.AddChildAt(this, Diligent.Core.Math.Min(m_homeIndex, home.ChildCount));
        }
    }

    private void BuildButtons(Buttons buttons)
    {
        ClearButtons();

        switch (buttons)
        {
            case Buttons.Ok:
                AddStandard(Result.Ok);
                break;

            case Buttons.OkCancel:
                AddStandard(Result.Cancel);

                // The primary one rightmost.
                AddStandard(Result.Ok);
                break;

            case Buttons.YesNo:
                AddStandard(Result.No);

                // The primary one rightmost.
                AddStandard(Result.Yes);
                break;

            default:
                break;
        }
    }

    // The caller's verbs from markup: `Text:result:role`, bar separated.
    private void BuildVerbs(ReadOnlySpan<char> list)
    {
        ClearButtons();
        foreach (Range entryRange in MessageBoxDetail.Split(list, '|'))
        {
            ReadOnlySpan<char> entry = list[entryRange];
            string[] fields = ["", "", ""];
            int field = 0;
            foreach (Range partRange in MessageBoxDetail.Split(entry, ':'))
            {
                if (field == 3)
                {
                    break;
                }

                fields[field++] = ParseUtil.Trim(entry[partRange]).ToString();
            }

            if (fields[0].Length == 0)
            {
                continue;
            }

            string result = fields[1];
            if (result.Length == 0)
            {
                result = fields[0].ToLowerInvariant();
            }

            _ = AddButton(fields[0], result, DialogRoles.Named(fields[2]));
        }
    }

    // A standard button: its label translated (gui.ok and the rest) where the GUI's tables have
    // it, else English. OK and Yes are the default; Cancel and No what `back` picks.
    private void AddStandard(Result result)
    {
        int i = (int)result;
        Button button = MakeButton(MessageBoxDetail.Names[i], MessageBoxDetail.Roles[i]);
        button.Text = MessageBoxDetail.English[i];
        _ = button.BindTranslation("text", MessageBoxDetail.Keys[i], null, null,
            default, MessageBoxDetail.English[i]);
    }

    private Button MakeButton(ReadOnlySpan<char> resultName, DialogRole role)
    {
        Button button = new Button();
        ShareTextStyle(button, false);
        button.AddClass("dialogbutton");
        if (role != DialogRole.Normal)
        {
            button.AddClass(role.Name());
        }

        string name = resultName.ToString();
        m_results.Add(name);
        m_roles.Add(role);
        button.SetOnClick(() => Finish(name));
        using (new StyleWriteScope(button))
        {
            button.EditLayoutStyle(st =>
            {
                st.MinWidth = LayoutLength.Px(ButtonWidth);
                st.Height = LayoutLength.Px(ButtonHeight);
            });
        }

        m_buttonRow.AddChild(button);
        m_buttons.Add(button);
        return button;
    }

    private void Finish(string resultName)
    {
        m_resultName = resultName;

        // A standard one also answers as its Result.
        for (int i = 0; i < 4; i++)
        {
            if (string.Equals(MessageBoxDetail.Names[i], resultName, StringComparison.Ordinal)
                && (m_onResult != null))
            {
                m_onResult((Result)i);
            }
        }

        Close();
        SendEvent(new Event(EventType.Changed, this));
    }

    // Its height fits its message, wrapped at its width, and its buttons (the flow places them).
    private void LayoutContent()
    {
        if (m_message == null)
        {
            // May run mid-construction.
            return;
        }

        float inner = Diligent.Core.Math.Max(0.0f, Size.X - (2.0f * Pad));
        float text = m_message.Measure(new LayoutConstraints(
            new Float2(inner, 0.0f),
            new Float2(inner, LayoutConstraints.Unbounded),
            new Float2(inner, -1.0f),
            true,
            false)).Y;

        float height = TitleBarHeight + Pad + text + Gap + ButtonHeight + Pad;
        if (MathF.Abs(height - Size.Y) > 0.5f)
        {
            using (new StyleWriteScope(this))
            {
                Size = new Float2(Size.X, height);
            }
        }
    }
}

/// What MessageBox.cs keeps out of the public surface: the standard buttons' names and labels, by
/// MessageBox.Result.
internal static partial class MessageBoxDetail
{
    public static readonly string[] Names = ["ok", "cancel", "yes", "no"];

    public static readonly string[] English = ["OK", "Cancel", "Yes", "No"];

    public static readonly string[] Keys = ["gui.ok", "gui.cancel", "gui.yes", "gui.no"];

    public static readonly DialogRole[] Roles =
    [
        DialogRole.Primary, DialogRole.Cancel, DialogRole.Primary, DialogRole.Cancel,
    ];

    /// `text` split on `separator`, as ranges into it: the Beef's StringView.Split, which C# has
    /// no span equivalent of.
    public static List<Range> Split(ReadOnlySpan<char> text, char separator)
    {
        List<Range> parts = [];
        int start = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            if ((i == text.Length) || (text[i] == separator))
            {
                parts.Add(new Range(start, i));
                start = i + 1;
            }
        }

        return parts;
    }
}
