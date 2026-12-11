using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Engine.Behavior;

/// A list of serializable OBJECTS, each describing itself.
///
/// `Serializing.SerializeList` is for value elements (`where T : struct`) and routes each through
/// the value dispatcher, which has no case for a class that serializes itself. The sequence module
/// writes the same loop by hand for its tracks; a behaviour's attached list and its overrides are
/// two more places that need it, so it is one helper here rather than three copies.
internal static class BehaviorSerialize
{
    public static void Objects<T>(ISerializer ar, List<T> list)
        where T : ISerializable, new()
    {
        bool reading = ar.Mode == SerializeMode.Read;
        uint count = reading ? 0 : (uint)list.Count;
        ar.BeginArray(ref count);
        if (reading)
        {
            list.Clear();
            if (!ar.IsPayloadOk)
            {
                // The read has failed: the count it read is not data.
                count = 0;
            }
        }

        for (uint i = 0; i < count; i++)
        {
            ar.BeginObject();
            T element = reading ? new T() : list[(int)i];
            element.Serialize(ar);
            ar.EndObject();
            if (reading)
            {
                if (!ar.IsPayloadOk)
                {
                    // Stop at the first failure; the rest would read past it.
                    break;
                }

                list.Add(element);
            }
        }

        ar.EndArray();
    }
}
