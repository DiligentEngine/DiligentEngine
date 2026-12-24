using System;
using Diligent.Core.Reflection;

namespace Diligent.Core;

/// Read by everyone, written by no generic writer: a script gets a getter and no setter, so an
/// assignment fails to compile, and a tool that writes reflected fields for someone else (an
/// agent's component_set) refuses it.
///
/// For a public field its owner writes itself (a Serialize, a system) that nobody else may, where
/// a `readonly` field would lock the owner out too: a network identity's authority is
/// replication's to set and a behaviour's to read. A CONTRACT, not a hint each consumer
/// re-checks.
///
/// It shares its name with `System.ComponentModel.ReadOnlyAttribute`, as the whole set here
/// shares names with that namespace's. The set is the engine's own on purpose: it has to be
/// uniform, and two of its members (Range's step, References) have nothing there to be.
[NeedsAccessors]
[AttributeUsage(
    AttributeTargets.Field | AttributeTargets.Property,
    Inherited = false,
    AllowMultiple = false)]
public sealed class ReadOnlyAttribute : Attribute
{
}
