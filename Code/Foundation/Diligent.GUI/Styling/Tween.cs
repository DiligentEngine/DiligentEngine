namespace Diligent.GUI;

public partial class Tween
{
    public enum Route : byte
    {
        Unbound,
        Style,
        Reflected,
        /// A data model's value.
        Data,
    }
}
