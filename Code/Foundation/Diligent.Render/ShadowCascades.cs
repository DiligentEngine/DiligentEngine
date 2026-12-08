using System.Runtime.CompilerServices;
using Diligent.Core;

namespace Diligent.Render;

/// The cascaded shadow maps for the directional caster, fitted per frame to the primary view's
/// frustum.
///
/// Shared by every view, because they are fitted to the primary camera: a second view of the same
/// scene reuses them rather than refitting, which would double the shadow rendering for a
/// difference nobody sees.
///
/// The four fixed arrays are [InlineArray] structs, which is how C# keeps them in the struct rather
/// than on the heap, as the Beef's `Float4x4[Count]` was.
public struct ShadowCascades
{
    public const int Count = 4;

    /// World into each cascade's light clip space.
    public MatrixArray ViewProjection;

    /// The view space depth each cascade ends at, which is what selects one.
    public FloatArray SplitFar;

    /// World units per shadow texel, which the normal offset bias is measured in: a fixed bias is
    /// either useless in the near cascade or peters out in the far one.
    public FloatArray TexelWorldSize;

    /// Whether anything the scene draws lies in each cascade's slice of the view. One without (a
    /// view turned to the sky, past the scene's edge) is cleared but draws no casters.
    public BoolArray HasReceivers;

    /// The furthest along the light a cascade carries a shadow from its caster: the deepest
    /// cascade's depth. A caster whose shadow cannot reach the view within it is not drawn.
    public float CasterReach = 0.0f;

    /// The caster light's own values (DirectionalShadow), carried to every renderer that samples
    /// the cascades.
    public float NormalBias = ShadowBiasDefaults.NormalBias;
    public float DepthBias = ShadowBiasDefaults.DepthBias;
    public float Strength = 1.0f;

    /// The scene's fade width at the reach (SceneShadowSettings.FadeDistance).
    public float FarFade = 40.0f;

    public bool Valid = false;

    public ShadowCascades()
    {
        for (int i = 0; i < Count; i++)
        {
            ViewProjection[i] = Float4x4.Identity();
            HasReceivers[i] = true;
        }
    }

    [InlineArray(Count)]
    public struct MatrixArray
    {
        private Float4x4 m_element;
    }

    [InlineArray(Count)]
    public struct FloatArray
    {
        private float m_element;
    }

    [InlineArray(Count)]
    public struct BoolArray
    {
        private bool m_element;
    }
}
