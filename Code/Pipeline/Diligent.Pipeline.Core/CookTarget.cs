namespace Diligent.Pipeline.Core;

/// The export target a cook is producing for.
///
/// The identifier is BOTH the per target cooked database's directory name AND the recipe's
/// platform salt, so a variant product re-cooks when the target changes.
///
/// The capability flags describe the compressed texture families the target's DEVICES support. A
/// variant builder maps them onto its encoder profile and never keys on the identifier or a
/// platform name: the rule is capability, never platform, because the same platform ships devices
/// that differ.
public struct CookTarget
{
    /// A string where the Beef held a BORROWED StringView over a literal that outlives the cook.
    public string Id = "host";

    /// BC1 through BC7: desktops and desktop browsers.
    public bool Bc = true;

    /// ASTC: mobile browsers, Android.
    public bool Astc = false;

    /// ETC2, which nothing encodes yet.
    public bool Etc2 = false;

    public CookTarget()
    {
    }

    public CookTarget(string id, bool bc, bool astc, bool etc2)
    {
        Id = id;
        Bc = bc;
        Astc = astc;
        Etc2 = etc2;
    }

    /// The always warm target the editor's development loop cooks against, which is a BC capable
    /// desktop.
    public static CookTarget Host => new CookTarget("host", true, false, false);

    /// The capability profile for a target identifier.
    ///
    /// A web export splits into two variants: desktop browsers, which have BC, and mobile
    /// browsers, which have ASTC instead; "android" is ASTC, as Android's GPUs read it and not
    /// BC. Everything else, including unknown identifiers, is BC capable desktop. New targets
    /// extend this, still keyed on capability.
    public static CookTarget For(string id) =>
        ((id == "web-astc") || (id == "android"))
            ? new CookTarget(id, false, true, false)
            : new CookTarget(id, true, false, false);
}
