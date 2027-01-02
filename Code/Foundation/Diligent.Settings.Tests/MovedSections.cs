// Two namespaces in one file, so these are BLOCK namespaces: C# cannot mix a file-scoped
// namespace with another in the same file, and the pair has to sit together because the whole
// point is that one type moved to where the other is.
namespace Diligent.Settings.Tests.Before
{
    using Diligent.Core.Serialization;

    [Serialized(1)]
    internal sealed partial class Recents
    {
        public int Count;
    }
}

namespace Diligent.Settings.Tests.After
{
    using Diligent.Core.Serialization;

    [Serialized(1)]
    internal sealed partial class Recents
    {
        public int Count;
    }
}

namespace Diligent.Settings.Tests.BeforeLate
{
    using Diligent.Core.Serialization;

    [Serialized(1)]
    internal sealed partial class Prefs
    {
        public int Count;
    }
}

namespace Diligent.Settings.Tests.AfterLate
{
    using Diligent.Core.Serialization;

    [Serialized(1)]
    internal sealed partial class Prefs
    {
        public int Count;
    }
}
