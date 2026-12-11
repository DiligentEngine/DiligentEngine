using System;
using Diligent.Core;
using Diligent.Core.Serialization;

namespace Diligent.GUI;

// DockLayoutDocument: a dock layout as the engine's serializer reads and writes it.
//
// The layout itself stays a value (a drop's preview runs an operation on a copy); the document
// holds one and is what an application saves and restores. Docking reads and writes no files:
// where a layout is kept, when it is saved and where named presets live are the application's;
// hosting knows nothing of it. The payload is versioned: one written under another version is
// refused until a migration reads it. A restore reads into a document of its own and is adopted
// with DockLayout.Adopt, which checks it first, so a bad file leaves the current layout as it is.
public sealed class DockLayoutDocument : ISerializable
{
    public static readonly ulong TypeId =
        Diligent.Core.Serialization.TypeId.Of("Diligent.GUI.DockLayoutDocument");

    public const uint DataVersion = 1;

    public DockLayout Layout { get; } = new DockLayout();

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        VersionedPayload.Begin(ar, TypeId, DataVersion);
        bool reading = ar.Mode == SerializeMode.Read;
        DockLayout l = Layout;
        Serializing.SerializeValue(ar, "nextNode", ref l.NextNode);
        Serializing.SerializeValue(ar, "nextSurface", ref l.NextSurface);

        uint surfaceCount = (uint)l.SurfaceList.Count;
        ar.Key("surfaces");
        ar.BeginArray(ref surfaceCount);
        if (reading)
        {
            l.SurfaceList.Clear();
        }

        for (uint i = 0; i < surfaceCount; i++)
        {
            DockSurface surface = reading ? new DockSurface() : l.SurfaceList[(int)i];
            string kind = (surface.Kind == DockSurfaceKind.Main) ? "main" : "floating";

            // Bounds is one value here, where the Beef wrote through its fields in place: its
            // parts are read into a copy and the copy put back.
            Rectangle bounds = surface.Bounds;
            uint id = surface.Id;
            DockNodeId root = surface.Root;
            string screen = surface.Screen;
            float scale = surface.Scale;
            DockNodeId maximized = surface.Maximized;
            ar.BeginObject();
            Serializing.SerializeValue(ar, "id", ref id);
            Serializing.Serialize(ar, "kind", ref kind);
            Serializing.SerializeValue(ar, "root", ref root);
            Serializing.SerializeValue(ar, "x", ref bounds.X);
            Serializing.SerializeValue(ar, "y", ref bounds.Y);
            Serializing.SerializeValue(ar, "width", ref bounds.Width);
            Serializing.SerializeValue(ar, "height", ref bounds.Height);
            Serializing.Serialize(ar, "screen", ref screen);
            Serializing.SerializeValue(ar, "scale", ref scale);
            Serializing.SerializeValue(ar, "maximized", ref maximized);
            ar.EndObject();
            if (reading)
            {
                surface.Id = id;
                surface.Kind = string.Equals(kind, "main", StringComparison.Ordinal)
                    ? DockSurfaceKind.Main
                    : DockSurfaceKind.Floating;
                surface.Root = root;
                surface.Bounds = bounds;
                surface.Screen = screen;
                surface.Scale = scale;
                surface.Maximized = maximized;
                l.SurfaceList.Add(surface);
            }
        }

        ar.EndArray();

        uint nodeCount = (uint)l.NodeList.Count;
        ar.Key("nodes");
        ar.BeginArray(ref nodeCount);
        if (reading)
        {
            l.NodeList.Clear();
        }

        for (uint i = 0; i < nodeCount; i++)
        {
            DockNode node = reading ? new DockNode() : l.NodeList[(int)i];
            string kind = node.IsStack ? "stack" : "split";
            string axis = (node.Axis == DockAxis.Vertical) ? "vertical" : "horizontal";
            DockNodeId id = node.Id;
            DockNodeId parent = node.Parent;
            uint active = node.Active;
            uint flags = node.Flags;
            ar.BeginObject();
            Serializing.SerializeValue(ar, "id", ref id);
            Serializing.SerializeValue(ar, "parent", ref parent);
            Serializing.Serialize(ar, "kind", ref kind);
            Serializing.Serialize(ar, "axis", ref axis);
            ar.Key("children");
            Serializing.SerializeList(ar, node.Children);
            ar.Key("weights");
            Serializing.SerializeList(ar, node.Weights);
            ar.Key("panels");
            Serializing.SerializeList(ar, node.Panels);
            Serializing.SerializeValue(ar, "active", ref active);
            Serializing.SerializeValue(ar, "flags", ref flags);
            ar.EndObject();
            if (reading)
            {
                node.Id = id;
                node.Parent = parent;
                node.Active = active;
                node.Flags = flags;
                node.Kind = string.Equals(kind, "split", StringComparison.Ordinal)
                    ? DockNodeKind.Split
                    : DockNodeKind.Stack;
                node.Axis = string.Equals(axis, "vertical", StringComparison.Ordinal)
                    ? DockAxis.Vertical
                    : DockAxis.Horizontal;
                l.NodeList.Add(node);
            }
        }

        ar.EndArray();

        uint hiddenCount = (uint)l.HiddenList.Count;
        ar.Key("hidden");
        ar.BeginArray(ref hiddenCount);
        if (reading)
        {
            l.HiddenList.Clear();
        }

        for (uint i = 0; i < hiddenCount; i++)
        {
            DockHidden hidden = reading ? new DockHidden() : l.HiddenList[(int)i];
            string panel = hidden.Panel;
            DockSurfaceId surface = hidden.Last.Surface;
            DockNodeId stack = hidden.Last.Stack;
            uint index = hidden.Last.Index;
            ar.BeginObject();
            Serializing.Serialize(ar, "panel", ref panel);
            Serializing.SerializeValue(ar, "surface", ref surface);
            Serializing.SerializeValue(ar, "stack", ref stack);
            Serializing.SerializeValue(ar, "index", ref index);
            ar.Key("neighbours");
            Serializing.SerializeList(ar, hidden.Last.Neighbours);
            ar.EndObject();
            if (reading)
            {
                hidden.Panel = panel;
                hidden.Last.Surface = surface;
                hidden.Last.Stack = stack;
                hidden.Last.Index = index;
                l.HiddenList.Add(hidden);
            }
        }

        ar.EndArray();
        VersionedPayload.End(ar);
    }
}
