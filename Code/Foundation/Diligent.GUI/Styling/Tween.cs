namespace Diligent.GUI;

public partial class Tween
{
    private enum Route : byte
    {
        Unbound,
        Style,
        Reflected,
        /// A data model's value.
        Data,
    }
}
