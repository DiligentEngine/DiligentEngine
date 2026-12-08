using System.Runtime.InteropServices;

namespace Diligent.Render;

/// The probe prefilter's constants, laid out exactly as the shader reads them.
[StructLayout(LayoutKind.Sequential)]
public struct ProbePrefilterPush
{
    public int FaceIndex = 0;
    public float Roughness = 0.0f;
    public float Pad0 = 0.0f;
    public float Pad1 = 0.0f;

    public ProbePrefilterPush()
    {
    }
}
