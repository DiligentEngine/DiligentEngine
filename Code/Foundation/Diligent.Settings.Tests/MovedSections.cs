using Diligent.Core.Serialization;

// Two namespaces in one file, so these are BLOCK namespaces: C# cannot mix a file-scoped
// namespace with another in the same file, and the pair has to sit together because the whole
// point is that one type moved to where the other is.
namespace Diligent.Settings.Tests.Before
{
    [Serialized(1)]
    internal sealed partial class Recents
    {
        public int Count;
    }
}

namespace Diligent.Settings.Tests.After
{
    [Serialized(1)]
    internal sealed partial class Recents
    {
        public int Count;
    }
}

namespace Diligent.Settings.Tests.BeforeLate
{
    [Serialized(1)]
    internal sealed partial class Prefs
    {
        public int Count;
    }
}

namespace Diligent.Settings.Tests.AfterLate
{
    [Serialized(1)]
    internal sealed partial class Prefs
    {
        public int Count;
    }
}
