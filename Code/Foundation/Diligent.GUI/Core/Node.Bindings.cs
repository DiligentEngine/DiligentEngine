using System;
using System.Collections.Generic;
using System.Text;

namespace Diligent.GUI;

// A node's language and auto-translation, and the bindings it owns.
//
// IS AUTO TRANSLATING TRACKS EVERY NODE IT WALKS PAST, not only the one that answers. That is
// deliberate and easy to lose: the walk calls Track() on each ancestor's observable BEFORE
// reading it, so a binding that asked the question is re-run when any node ON THAT PATH changes
// its setting, not merely when the node that happened to decide it does. Turning auto-translate
// off halfway up the tree must reach the bindings below it.
//
// BINDING A PROPERTY TWICE REPLACES THE BINDING rather than leaving both running. Without that, a
// markup reload or a second `text="{...}"` would leave two effects writing the same property, and
// whichever ran last would win at random.

public partial class Node
{
    /// This node's bindings, from Bind and BindFor.
    private readonly List<Effect> m_bindings = [];

    /// Which binding is each property's.
    private readonly List<PropertyBinding> m_propertyBindings = [];

    /// What a translation binding bound; the inspector reads it.
    private readonly List<TranslatedProperty> m_translations = [];

    /// Its auto-translation changed, which its translated bindings follow.
    private readonly Observable m_translationChanged = new Observable();

    /// Its language; null or empty means inherited.
    private string? m_lang;

    public int BindingCount => m_bindings.Count;

    [GuiProperty("auto-translate")]
    public string AutoTranslateName
    {
        get => m_autoTranslate switch
        {
            AutoTranslate.Always => "always",
            AutoTranslate.Off => "off",
            _ => "inherit",
        };

        set => SetAutoTranslate(value switch
        {
            "always" => AutoTranslate.Always,
            "off" => AutoTranslate.Off,
            _ => AutoTranslate.Inherit,
        });
    }

    /// Whether its translated properties resolve now: the first ancestor not inheriting says, and
    /// the top of a tree does. Read by a translated binding, which follows a change above.
    public bool IsAutoTranslating
    {
        get
        {
            for (Node? n = this; n != null; n = n.Parent)
            {
                n.m_translationChanged.Track();
                if (n.m_autoTranslate != AutoTranslate.Inherit)
                {
                    return n.m_autoTranslate == AutoTranslate.Always;
                }
            }

            return true;
        }
    }

    /// The language it speaks, as markup's `lang` attribute. Inherited: empty takes what holds it
    /// speaks, and the top of a GUI takes its Localization's. `:lang()` matches it.
    [GuiProperty("lang")]
    public string Lang
    {
        get => m_lang ?? string.Empty;
        set
        {
            if (value == (m_lang ?? string.Empty))
            {
                return;
            }

            m_lang = value;

            // What :lang matches here and below may differ.
            MarkStyleDirty(true);
        }
    }

    public AutoTranslate GetAutoTranslate() => m_autoTranslate;

    public void SetAutoTranslate(AutoTranslate mode)
    {
        if (mode == m_autoTranslate)
        {
            return;
        }

        m_autoTranslate = mode;
        m_translationChanged.Notify();
    }

    /// The language it speaks, its own or inherited, appended to `outText`.
    public void Language(StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        for (Node? n = this; n != null; n = n.Parent)
        {
            if (!string.IsNullOrEmpty(n.m_lang))
            {
                outText.Append(n.m_lang);
                return;
            }

            if (n.Parent == null)
            {
                n.ContextLanguage(outText);
                return;
            }
        }
    }

    /// The key a translated property resolves, or null when it is not translated.
    public string? TranslationKey(ReadOnlySpan<char> property)
    {
        foreach (TranslatedProperty t in m_translations)
        {
            if (property.Equals(t.Property, StringComparison.Ordinal))
            {
                return t.Key;
            }
        }

        return null;
    }

    /// Runs `body` now, and again on this GUI's frame whenever something it read changed, which is
    /// at once outside a scene. The node owns it: it ends at ClearBindings.
    public Effect Bind(System.Action body)
    {
        ArgumentNullException.ThrowIfNull(body);

        Effect effect = new Effect(body, () => EffectScheduler);
        m_bindings.Add(effect);
        return effect;
    }

    public void ClearBindings()
    {
        foreach (Effect binding in m_bindings)
        {
            binding.Dispose();
        }

        m_bindings.Clear();
        m_propertyBindings.Clear();
    }

    /// Bind for one reflected property, `back` being the write-back from it: binding the property
    /// again replaces the binding, rather than leaving the old one running beside it.
    public Effect BindFor(GuiPropertyInfo property, bool back, System.Action body)
    {
        for (int i = 0; i < m_propertyBindings.Count; i++)
        {
            if ((m_propertyBindings[i].Property == property)
                && (m_propertyBindings[i].Back == back))
            {
                for (int b = 0; b < m_bindings.Count; b++)
                {
                    if (m_bindings[b] == m_propertyBindings[i].Bound)
                    {
                        m_bindings[b].Dispose();
                        m_bindings.RemoveAt(b);
                        break;
                    }
                }

                m_propertyBindings.RemoveAt(i);
                break;
            }
        }

        Effect bound = Bind(body);
        m_propertyBindings.Add(new PropertyBinding(property, back, bound));
        return bound;
    }

    /// Calls `visit(id, phase)` for each command it handles; the inspector lists them.
    public void ForEachCommandHandler(CommandHandlerVisitor visit)
    {
        ArgumentNullException.ThrowIfNull(visit);

        foreach (CommandHandlerEntry entry in m_commandHandlers)
        {
            visit(entry.Id, entry.Phase);
        }
    }

    /// Calls `visit(type, capture)` for each event listener on it; the inspector lists them.
    public void ForEachListener(ListenerVisitor visit)
    {
        ArgumentNullException.ThrowIfNull(visit);

        foreach (Listener listener in m_listeners)
        {
            if (!listener.Removed)
            {
                visit(listener.Type, listener.Capture);
            }
        }
    }

    /// The language of a tree with no `lang` on it, appended to `outText`: none, or a GUI root's
    /// Localization's.
    protected virtual void ContextLanguage(StringBuilder outText)
    {
    }
}

/// What ForEachCommandHandler is given for each handler.
public delegate void CommandHandlerVisitor(string id, CommandPhase phase);

/// What ForEachListener is given for each listener.
public delegate void ListenerVisitor(EventType type, bool capture);
