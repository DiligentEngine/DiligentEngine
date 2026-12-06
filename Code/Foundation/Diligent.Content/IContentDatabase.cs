using System;
using Diligent.Core.Serialization;

namespace Diligent.Content;

/// The database surface a consumer sees, so a backend can be swapped underneath it.
public interface IContentDatabase
{
    Group RootGroup { get; }

    Instance? GetInstance(Guid id);

    Instance? GetInstanceByPath(string path);

    /// Reads an instance's primary object by identity.
    ISerializable? ReadObject(Guid id);
}
