using System;
using System.Collections.Generic;
using Diligent.Engine.GUI;
using Diligent.GUI;
using Diligent.GUI.Resources;

namespace Dialogue;

/// How the stock box looks: its markup (a GUI document's) and its sheet.
public sealed class DialogueBoxLook
{
    public string Markup = string.Empty;
    public string Css = string.Empty;
}

/// The plugin's own dialogue box, which a project turns on in the plugin's settings (`StockBox`) so
/// a game has dialogue on screen before it builds a box of its own. It is a screen on the run's
/// screen stack that blocks nothing under it: a portrait, the speaker's name, the line typed out at
/// the settings' speed, and a choice's answers as buttons that the pad, the keys and the mouse all
/// reach. The advance action (the settings', Interact by default) or a press on the box first
/// finishes the typing, then advances; a press on an answer chooses it, and the advance action
/// chooses the focused answer. The box goes when the conversation ends. Its look is a sheet over
/// the box alone: the plugin's own, or the project's (`StockBoxSheet`) in its place, so a game
/// restyles it without building its own. The class names the sheets style: dialogue-screen,
/// dialogue-box (portrait-right with `PortraitOnRight`), dialogue-portrait, dialogue-words,
/// dialogue-name, dialogue-text, dialogue-answers and dialogue-answer.
///
/// NOTHING IS REFERENCE COUNTED HERE: the Beef took a reference on the screen and on each answer
/// button and released them by hand. The collector owns the widgets, so hiding the box drops its
/// references and the tree goes when the GUI lets go of it.
public sealed class DialogueStockBox
{
    /// The box's markup.
    public const string Markup = """
        <Screen class="dialogue-screen" blocks="false" back="none">
          <Panel id="dialogue-box" class="dialogue-box">
            <Image id="dialogue-portrait" class="dialogue-portrait"/>
            <Panel class="dialogue-words">
              <Label id="dialogue-name" class="dialogue-name" text=""/>
              <Label id="dialogue-text" class="dialogue-text" text=""/>
              <Panel id="dialogue-answers" class="dialogue-answers"/>
            </Panel>
          </Panel>
        </Screen>
        """;

    /// The plugin's sheet for it.
    public const string Sheet = """
        .dialogue-screen { flex-grow: 1; flex-direction: column; justify-content: end; align-items: center; padding: 24px; }
        .dialogue-box { flex-direction: row; align-items: start; gap: 18px; width: 100%; max-width: 920px; padding: 18px; background-color: rgba(14, 14, 20, 0.9); border: 2px solid #5A5468; border-radius: 14px; }
        .dialogue-box.portrait-right { flex-direction: row-reverse; }
        .dialogue-portrait { width: 120px; height: 120px; border-radius: 10px; }
        .dialogue-words { flex-direction: column; flex-grow: 1; flex-shrink: 1; min-width: 0px; gap: 8px; }
        .dialogue-name { font-size: 22px; color: #F2D9A6; }
        .dialogue-text { font-size: 21px; color: #F4F0E8; white-space: normal; }
        .dialogue-answers { flex-direction: column; gap: 6px; margin-top: 4px; }
        button.dialogue-answer { height: 40px; font-size: 19px; color: #F4F0E8; background-color: #24222E; border: 2px solid #4A4658; border-radius: 8px; justify-content: start; padding: 0px 14px; }
        button.dialogue-answer:hover { background-color: #302D3C; border: 2px solid #9A92B8; }
        button.dialogue-answer:focus-visible { border: 3px solid #E8D8A8; }
        """;

    /// BORROWED: the plugin's.
    private readonly DialogueSettings m_settings;

    private readonly List<Button> m_answers = [];

    /// The box's screen while it is shown.
    private Screen? m_screen;

    // Inside m_screen, BORROWED.
    private Label? m_name;
    private Label? m_text;
    private Image? m_portrait;
    private UIWidget? m_box;
    private UIWidget? m_answerList;

    /// The line's whole text.
    private string m_full = string.Empty;

    /// Its characters (code points).
    private int m_length;

    /// How many show.
    private float m_typed;

    private bool m_boxPressed;
    private int m_answerPressed = -1;

    public DialogueStockBox(DialogueSettings settings) => m_settings = settings;

    public bool IsShown => m_screen != null;

    /// Whether its sheet took (it is set once the box is in the GUI).
    public bool IsStyled { get; private set; }

    public bool IsTyping => (m_screen != null) && (m_typed < m_length);

    public string ShownText => (m_text != null) ? m_text.Text : string.Empty;

    public string ShownName =>
        ((m_name != null) && m_name.Displayed) ? m_name.Text : string.Empty;

    public int AnswerCount => m_answers.Count;

    public Screen? ScreenNode => m_screen;

    /// Shows `notice` in the box on `stack`, built from `look`'s markup and styled by its sheet
    /// (`gui`'s style manager), typing it out from the start. `speaker` is BORROWED, for the call.
    public void ShowLine(GuiSubsystem gui, ScreenStack stack, DialogueBoxLook look,
        DialogueLineNotice notice, DialogueSpeaker? speaker)
    {
        ArgumentNullException.ThrowIfNull(notice);

        if (!Ensure(gui, stack, look))
        {
            return;
        }

        ClearAnswers();
        m_name!.Text = notice.ShownName;
        m_name.Displayed = (notice.ShownName.Length != 0) && ((speaker == null) || speaker.Plate);
        m_portrait!.Displayed = notice.Portrait != Guid.Empty;
        if (notice.Portrait != Guid.Empty)
        {
            m_portrait.Source = notice.Portrait.ToString();
        }

        m_full = notice.Text;
        m_length = CodePoints(m_full);
        m_typed = (m_settings.TypingSpeed > 0) ? 0.0f : m_length;
        m_boxPressed = false;
        ShowTyped();
    }

    /// Shows the choice's answers under the line shown last, the first focused.
    public void ShowChoice(GuiSubsystem gui, ScreenStack stack, DialogueBoxLook look,
        DialogueChoiceNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);

        if (!Ensure(gui, stack, look))
        {
            return;
        }

        ClearAnswers();

        // The line above it, whole.
        m_typed = m_length;
        ShowTyped();
        for (int i = 0; i < notice.Answers.Count; i++)
        {
            Button button = new Button();
            button.AddClass("dialogue-answer");
            button.Text = notice.Answers[i];
            int index = i;
            button.SetOnClick(() => m_answerPressed = index);
            m_answerList!.AddChild(button);
            m_answers.Add(button);
        }

        if (m_answers.Count != 0)
        {
            _ = m_answers[0].FocusElement();
        }
    }

    /// Takes the box off its stack.
    public void Hide()
    {
        ClearAnswers();
        if (m_screen != null)
        {
            ScreenStack? stack = m_screen.Stack;
            if ((stack != null) && (stack.Top == m_screen))
            {
                _ = stack.Pop();
            }
            else if (stack != null)
            {
                // Under a screen the game pushed since: out of sight until it is top.
                m_screen.Displayed = false;
            }
        }

        m_screen = null;
        IsStyled = false;
        m_box = null;
        m_portrait = null;
        m_name = null;
        m_text = null;
        m_answerList = null;
        m_full = string.Empty;
        m_length = 0;
        m_typed = 0.0f;
    }

    /// Types on by `deltaTime`; `advancePressed` is the advance action's press this frame. What the
    /// player asked for: an advance (the line typed out already), or an answer.
    public DialogueBoxRequest Update(float deltaTime, bool advancePressed)
    {
        DialogueBoxRequest request = new DialogueBoxRequest();
        bool pressed = advancePressed || m_boxPressed;
        m_boxPressed = false;
        if (m_screen == null)
        {
            m_answerPressed = -1;
            return request;
        }

        if (m_answers.Count != 0)
        {
            // A press on an answer chooses it; the advance action chooses the focused one (the
            // pad's or the keys' way through the answers), the first when none has the focus.
            request.Choose = m_answerPressed;
            if ((request.Choose < 0) && advancePressed)
            {
                request.Choose = 0;
                for (int i = 0; i < m_answers.Count; i++)
                {
                    if (m_answers[i].IsFocused)
                    {
                        request.Choose = i;
                    }
                }
            }

            m_answerPressed = -1;
            return request;
        }

        if (IsTyping)
        {
            m_typed = pressed ? m_length : (m_typed + (m_settings.TypingSpeed * deltaTime));
            ShowTyped();

            // A press finishes the typing; the next advances.
            return request;
        }

        request.Advance = pressed;
        return request;
    }

    // === For tests ===

    /// Answer `index`'s text; empty past the last.
    public string AnswerText(int index) =>
        (index < m_answers.Count) ? m_answers[index].Text : string.Empty;

    /// Presses answer `index`, as a click on it does.
    public void Press(int index)
    {
        if (index < m_answers.Count)
        {
            m_answerPressed = index;
        }
    }

    /// Focuses answer `index`, as the pad's or the keys' moves do.
    public void Focus(int index)
    {
        if (index < m_answers.Count)
        {
            _ = m_answers[index].FocusElement();
        }
    }

    /// Presses the box, as a click on it does.
    public void PressBox() => m_boxPressed = true;

    private static int CodePoints(string text)
    {
        int count = 0;
        foreach (char c in text)
        {
            if (!char.IsLowSurrogate(c))
            {
                count++;
            }
        }

        return count;
    }

    // The first `count` code points of `text`.
    //
    // THE BEEF COUNTED UTF-8 CONTINUATION BYTES; a C# string is UTF-16, so a code point is one
    // char or a surrogate pair, and the low surrogate is what does not start one.
    private static string Prefix(string text, int count)
    {
        int seen = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (!char.IsLowSurrogate(text[i]))
            {
                if (seen == count)
                {
                    return text[..i];
                }

                seen++;
            }
        }

        return text;
    }

    // Makes the box on `stack` when it is not there, built from `look`'s markup, styled by its
    // sheet.
    private bool Ensure(GuiSubsystem gui, ScreenStack stack, DialogueBoxLook look)
    {
        ArgumentNullException.ThrowIfNull(gui);
        ArgumentNullException.ThrowIfNull(stack);
        ArgumentNullException.ThrowIfNull(look);

        if ((m_screen != null) && (m_screen.Stack != null))
        {
            return true;
        }

        Hide();
        GuiDocument document = new GuiDocument
        {
            Markup = look.Markup,
        };

        if (gui.BuildDocument(document) is not Screen screen)
        {
            return false;
        }

        m_screen = screen;
        m_box = screen.FindElement("dialogue-box") as UIWidget;
        m_portrait = screen.FindElement("dialogue-portrait") as Image;
        m_name = screen.FindElement("dialogue-name") as Label;
        m_text = screen.FindElement("dialogue-text") as Label;
        m_answerList = screen.FindElement("dialogue-answers") as UIWidget;
        if ((m_box == null) || (m_portrait == null) || (m_name == null) || (m_text == null)
            || (m_answerList == null))
        {
            Hide();
            return false;
        }

        if (m_settings.PortraitOnRight)
        {
            m_box.AddClass("portrait-right");
        }

        _ = m_box.AddEventListener(EventType.MouseClick, _ => m_boxPressed = true);
        _ = stack.Push(screen);

        // Once it is in the GUI: a subtree's sheet is kept by the tree's element reference.
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(look.Css, sheet);
        IsStyled = gui.Styles.SetSubtreeSheet(screen, sheet);
        return true;
    }

    private void ClearAnswers()
    {
        foreach (Button answer in m_answers)
        {
            answer.RemoveFromParent();
        }

        m_answers.Clear();
        m_answerPressed = -1;
    }

    private void ShowTyped()
    {
        if (m_text == null)
        {
            return;
        }

        int shown = Math.Min(m_length, (int)m_typed);
        m_text.Text = Prefix(m_full, shown);
    }
}

/// What the player asked for in a frame.
///
/// A TOP LEVEL TYPE, where the Beef nested it in the box as `DialogueStockBox.Request`: a nested
/// public type here would be `DialogueStockBox.Request` to every caller and CA1034 asks for it
/// outside, so it carries the box's name instead.
public struct DialogueBoxRequest
{
    public bool Advance;
    public int Choose;

    public DialogueBoxRequest()
    {
        Advance = false;
        Choose = -1;
    }
}
