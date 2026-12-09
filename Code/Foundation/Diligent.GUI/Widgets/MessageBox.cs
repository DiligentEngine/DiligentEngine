using System;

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

public partial class MessageBox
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
}

internal static partial class MessageBoxDetail
{
}
