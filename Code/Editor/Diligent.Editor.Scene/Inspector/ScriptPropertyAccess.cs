using System;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// How a script property row reaches its value. THE BEEF'S `BehaviorPropertyValue` is this port's
/// `BehaviorValue`, the one form a behaviour value takes.
///
/// How a script property row reaches its value: the effective value (the override, else the class
/// default), and the undoable set and remove of the override. Held by the row's closures through
/// the view.
public sealed class ScriptPropertyAccess
{
    public Func<Diligent.Behavior.BehaviorValue>? Effective;

    public Action<Diligent.Behavior.BehaviorValue>? SetOverride;

    public Action? RemoveOverride;
}
