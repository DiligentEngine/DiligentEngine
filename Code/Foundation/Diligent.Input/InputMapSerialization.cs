using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Input;

/// Reading and writing an input map, one bidirectional pass.
///
/// ONE supported layout: the current one. Nothing has been written in an older layout, so this
/// writes the current version and REFUSES any other rather than gating fields on a stored version
/// and guessing which are present.
public static class InputMapSerialization
{
    public const uint Version = 2;

    public static void SerializeBinding(ISerializer ar, ref Binding binding)
    {
        byte source = (byte)binding.Source;
        SerializeValue(ar, "source", ref source);
        binding.Source = (BindingSource)source;

        SerializeValue(ar, "code", ref binding.Code);
        SerializeValue(ar, "modifiers", ref binding.Modifiers);
        SerializeValue(ar, "device", ref binding.Device);
        SerializeValue(ar, "deadZone", ref binding.DeadZone);
        SerializeValue(ar, "scale", ref binding.Scale);
        SerializeValue(ar, "invert", ref binding.Invert);
        SerializeValue(ar, "normalize", ref binding.Normalize);
        SerializeValue(ar, "negX", ref binding.NegX);
        SerializeValue(ar, "posX", ref binding.PosX);
        SerializeValue(ar, "negY", ref binding.NegY);
        SerializeValue(ar, "posY", ref binding.PosY);
        SerializeValue(ar, "regionX", ref binding.RegionX);
        SerializeValue(ar, "regionY", ref binding.RegionY);
        SerializeValue(ar, "regionW", ref binding.RegionW);
        SerializeValue(ar, "regionH", ref binding.RegionH);
        SerializeValue(ar, "stickRadius", ref binding.StickRadius);
    }

    public static void SerializeInputMap(ISerializer ar, InputMap map)
    {
        ArgumentNullException.ThrowIfNull(ar);
        ArgumentNullException.ThrowIfNull(map);

        bool writing = ar.Mode == SerializeMode.Write;

        uint version = Version;
        SerializeValue(ar, "version", ref version);
        if (!writing && (version != Version))
        {
            // The field list differs between versions, so reading on would decode the wrong ones
            // into plausible looking bindings.
            ar.FailPayload(ErrorCode.NotSupported);
            return;
        }

        uint setCount = writing ? (uint)map.Sets.Count : 0;
        ar.Key("sets");
        ar.BeginArray(ref setCount);

        if (!writing)
        {
            map.Sets.Clear();
            for (uint i = 0; i < setCount; i++)
            {
                map.Sets.Add(new ActionSet());
            }
        }

        for (uint s = 0; s < setCount; s++)
        {
            ActionSet set = map.Sets[(int)s];

            string name = set.Name;
            Serialize(ar, "name", ref name);
            set.Name = name;

            int priority = set.Priority;
            SerializeValue(ar, "priority", ref priority);
            set.Priority = priority;

            uint actionCount = writing ? (uint)set.Actions.Count : 0;
            ar.Key("actions");
            ar.BeginArray(ref actionCount);

            if (!writing)
            {
                set.Actions.Clear();
                for (uint i = 0; i < actionCount; i++)
                {
                    set.Actions.Add(new InputAction());
                }
            }

            for (uint a = 0; a < actionCount; a++)
            {
                SerializeAction(ar, set.Actions[(int)a], writing);
            }

            ar.EndArray();
        }

        ar.EndArray();
    }

    private static void SerializeAction(ISerializer ar, InputAction action, bool writing)
    {
        string name = action.Name;
        Serialize(ar, "name", ref name);
        action.Name = name;

        byte kind = (byte)action.Kind;
        SerializeValue(ar, "kind", ref kind);
        action.Kind = (ActionKind)kind;

        // The processors and the interaction are STRUCTS behind properties, so each is read into a
        // local, moved field by field as the Beef did, and put back.
        ActionProcessors processors = action.Processors;
        SerializeValue(ar, "sensitivity", ref processors.Sensitivity);
        SerializeValue(ar, "gravity", ref processors.Gravity);
        SerializeValue(ar, "snap", ref processors.Snap);
        SerializeValue(ar, "responseExponent", ref processors.ResponseExponent);
        SerializeValue(ar, "timeScale", ref processors.TimeScale);
        action.Processors = processors;

        Interaction interaction = action.Interaction;
        byte interactionKind = (byte)interaction.Kind;
        SerializeValue(ar, "interaction", ref interactionKind);
        interaction.Kind = (InteractionKind)interactionKind;
        SerializeValue(ar, "interactionSeconds", ref interaction.Seconds);
        action.Interaction = interaction;

        uint bindingCount = writing ? (uint)action.Bindings.Count : 0;
        ar.Key("bindings");
        ar.BeginArray(ref bindingCount);

        if (!writing)
        {
            action.Bindings.Clear();
            for (uint i = 0; i < bindingCount; i++)
            {
                action.Bindings.Add(new Binding());
            }
        }

        for (uint b = 0; b < bindingCount; b++)
        {
            Binding binding = action.Bindings[(int)b];
            SerializeBinding(ar, ref binding);
            action.Bindings[(int)b] = binding;
        }

        ar.EndArray();
    }
}
