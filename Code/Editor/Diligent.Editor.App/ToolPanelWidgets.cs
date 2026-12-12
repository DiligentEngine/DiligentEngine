using System;
using System.Collections.Generic;
using System.Text;
using Diligent.GUI;

namespace Diligent.Editor.App;

// What every viewport tool's panel is made of, so every panel reads the same (not three mode-picker
// styles, nor two ways to build a check row): a segmented row of exclusive choices (a mode, a layer,
// by word or by picture), a named slider with its number, a named check and a line of help. The body
// asks each control's value of the tool again when Sync runs (the host runs it each frame), since a
// tool's keys change it too (1 to 4 its mode, Shift + wheel its radius).

/// One choice of a segmented row: its word, or its picture (asked again until it has one, as a
/// thumbnail arrives later) with `Icon` meanwhile; what it does, its tooltip.
public sealed class ToolPanelChoice
{
    public string Label = string.Empty;

    public string Tooltip = string.Empty;

    /// A picture's stand-in (an asset type's icon).
    public string Icon = string.Empty;

    /// Null: its word. A picture's, borrowed (the image takes a reference of its own).
    public Func<Drawable?>? Picture { get; set; }
}

[GuiReflect]
public partial class ToolPanelBody : UIWidget
{
    private readonly List<ChoiceRow> m_choices = [];
    private readonly List<SliderRow> m_slides = [];
    private readonly List<CheckRow> m_checks = [];
    private readonly List<NoteRow> m_notes = [];

    /// AddPicture's: shown, not chosen.
    private readonly List<ChoicePicture> m_pictures = [];

    public ToolPanelBody() => AddClass("tool-panel-body");

    /// A row of exclusive choices under `name` (empty: no heading): `get` the chosen one's index,
    /// `set` choosing. The choices stay the caller's.
    public void AddChoices(string name, ReadOnlySpan<ToolPanelChoice> choices, Func<int>? get,
        System.Action<int>? set)
    {
        if (name.Length > 0)
        {
            AddHeading(name);
        }

        Panel row = new Panel();
        row.AddClass("segmented");
        ChoiceRow group = new ChoiceRow
        {
            Get = get,
            Set = set,
        };
        int index = m_choices.Count;
        for (int i = 0; i < choices.Length; i++)
        {
            ToolPanelChoice choice = choices[i];
            Button button = new Button
            {
                IsToggle = true,
                Tooltip = choice.Tooltip,
            };
            button.AddClass("segment");
            ChoicePicture picture = new ChoicePicture();
            if (choice.Picture != null)
            {
                // A row of them wraps.
                row.AddClass("pictures");
                button.AddClass("picture");
                GUI.Image image = new GUI.Image
                {
                    Source = choice.Icon,
                    HitTestVisible = false,
                };
                image.AddClass("segment-picture");
                button.AddChild(image);
                picture.Image = image;
                picture.Ask = choice.Picture;
            }
            else
            {
                button.Text = choice.Label;
            }

            int at = i;
            button.SetOnClick(() =>
            {
                m_choices[index].Set?.Invoke(at);
                Sync();
            });
            group.Buttons.Add(button);
            group.Pictures.Add(picture);
            row.AddChild(button);
        }

        m_choices.Add(group);
        AddChild(row);
    }

    /// A picture shown, not chosen, under `name` (a terrain's base layer, which erasing reveals):
    /// `shown`'s picture once it has one, its icon meanwhile, its tooltip. The choice stays the
    /// caller's.
    public void AddPicture(string name, ToolPanelChoice shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        if (name.Length > 0)
        {
            AddHeading(name);
        }

        Panel row = new Panel();
        row.AddClass("segmented");
        row.AddClass("pictures");
        Panel frame = new Panel
        {
            Tooltip = shown.Tooltip,
        };
        frame.AddClass("segment");
        frame.AddClass("picture");

        // Not a button: nothing to choose.
        frame.AddClass("shown");
        GUI.Image image = new GUI.Image
        {
            Source = shown.Icon,
            HitTestVisible = false,
        };
        image.AddClass("segment-picture");
        frame.AddChild(image);
        row.AddChild(frame);
        m_pictures.Add(new ChoicePicture
        {
            Image = image,
            Ask = shown.Picture,
        });
        AddChild(row);
    }

    /// A slider named `name` with its number beside it, between `min` and `max` by `step`.
    public void AddSlider(string name, double min, double max, double step, Func<double>? get,
        System.Action<double>? set)
    {
        Panel row = new Panel();
        row.AddClass("hud-row");
        Label label = new Label { Text = name };
        label.AddClass("hud-name");
        row.AddChild(label);
        Panel field = new Panel();
        field.AddClass("slider-field");
        Slider slider = new Slider
        {
            Min = min,
            Max = max,
            Step = step,
        };
        NumberField number = new NumberField
        {
            Min = min,
            Max = max,
            Step = step,
        };
        SliderRow slide = new SliderRow
        {
            Slider = slider,
            Number = number,
            Get = get,
            Set = set,
        };
        int index = m_slides.Count;
        slider.SetOnValueChanging(value => Take(index, value));
        slider.SetOnValueChanged(value => Take(index, value));
        number.SetOnValueChanged(value => Take(index, value));
        field.AddChild(slider);
        field.AddChild(number);
        row.AddChild(field);
        m_slides.Add(slide);
        AddChild(row);
    }

    /// A check named `name`.
    public void AddCheck(string name, Func<bool>? get, System.Action<bool>? set)
    {
        CheckBox check = new CheckBox { Text = name };
        int index = m_checks.Count;
        check.SetOnToggled(on =>
        {
            m_checks[index].Set?.Invoke(on);
            Sync();
        });
        m_checks.Add(new CheckRow
        {
            Box = check,
            Get = get,
            Set = set,
        });
        AddChild(check);
    }

    /// A line of help (how the keys work it).
    public void AddHelp(string text) => AddNote(outText => _ = outText.Append(text));

    /// A note `text` asks again each Sync, hidden while it says nothing.
    public void AddNote(System.Action<StringBuilder>? text)
    {
        Label label = new Label();
        label.AddClass("hud-help");
        m_notes.Add(new NoteRow
        {
            Label = label,
            Text = text,
        });
        AddChild(label);
    }

    /// Each control as the tool has it now.
    public void Sync()
    {
        foreach (ChoiceRow group in m_choices)
        {
            int chosen = (group.Get != null) ? group.Get() : -1;
            for (int i = 0; i < group.Buttons.Count; i++)
            {
                bool on = i == chosen;
                if (group.Buttons[i].Checked != on)
                {
                    group.Buttons[i].Checked = on;
                }

                ShowPicture(group.Pictures[i]);
            }
        }

        foreach (ChoicePicture picture in m_pictures)
        {
            ShowPicture(picture);
        }

        foreach (SliderRow slide in m_slides)
        {
            if (slide.Get == null)
            {
                continue;
            }

            double value = slide.Get();
            if (slide.Slider!.Value != value)
            {
                slide.Slider.Value = value;
            }

            if (!slide.Number!.IsEditing && (slide.Number.Value != value))
            {
                slide.Number.Value = value;
            }
        }

        foreach (CheckRow check in m_checks)
        {
            if ((check.Get != null) && (check.Box!.Checked != check.Get()))
            {
                check.Box.Checked = check.Get();
            }
        }

        StringBuilder text = new StringBuilder();
        foreach (NoteRow note in m_notes)
        {
            _ = text.Clear();
            note.Text?.Invoke(text);
            string said = text.ToString();
            if (note.Label!.Text != said)
            {
                note.Label.Text = said;
            }

            note.Label.Displayed = said.Length > 0;
        }
    }

    public Button? ChoiceAt(int group, int index) =>
        ((group < m_choices.Count) && (index < m_choices[group].Buttons.Count))
            ? m_choices[group].Buttons[index]
            : null;

    public int ChoiceCount(int group) =>
        (group < m_choices.Count) ? m_choices[group].Buttons.Count : 0;

    public NumberField? NumberAt(int index) =>
        (index < m_slides.Count) ? m_slides[index].Number : null;

    public Slider? SliderAt(int index) =>
        (index < m_slides.Count) ? m_slides[index].Slider : null;

    public CheckBox? CheckAt(int index) =>
        (index < m_checks.Count) ? m_checks[index].Box : null;

    /// The `index`th shown picture's image (AddPicture's); null: none.
    public GUI.Image? PictureAt(int index) =>
        (index < m_pictures.Count) ? m_pictures[index].Image : null;

    private static void ShowPicture(ChoicePicture picture)
    {
        if ((picture.Ask == null) || picture.Shown)
        {
            return;
        }

        Drawable? drawable = picture.Ask();
        if (drawable != null)
        {
            picture.Image!.SetDrawable(drawable);
            picture.Shown = true;
        }
    }

    private void AddHeading(string name)
    {
        Label heading = new Label { Text = name };
        heading.AddClass("hud-heading");
        AddChild(heading);
    }

    private void Take(int index, double value)
    {
        m_slides[index].Set?.Invoke(value);
        Sync();
    }

    private sealed class ChoicePicture
    {
        /// The button's, which keeps it.
        public GUI.Image? Image;

        public Func<Drawable?>? Ask;

        public bool Shown;
    }

    private sealed class ChoiceRow
    {
        public Func<int>? Get;

        public System.Action<int>? Set;

        /// The row's, which keeps them.
        public List<Button> Buttons { get; } = [];

        public List<ChoicePicture> Pictures { get; } = [];
    }

    private sealed class SliderRow
    {
        /// The row's, which keeps them.
        public Slider? Slider;

        public NumberField? Number;

        public Func<double>? Get;

        public System.Action<double>? Set;
    }

    private sealed class CheckRow
    {
        /// The body's, which keeps it.
        public CheckBox? Box;

        public Func<bool>? Get;

        public System.Action<bool>? Set;
    }

    private sealed class NoteRow
    {
        /// The body's, which keeps it.
        public Label? Label;

        public System.Action<StringBuilder>? Text;
    }
}
