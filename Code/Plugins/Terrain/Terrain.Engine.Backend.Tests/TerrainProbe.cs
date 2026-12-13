namespace Terrain.Tests;

/// What one rendered frame measured.
///
/// STRUCTURAL sums rather than a stored image: halves, channel halves, and per band centres,
/// so every assertion names a property and nothing drifts between drivers.
///
/// The per band means are arrays of the band count where the Beef wrote fixed sized array
/// fields: this is a reference type either way, so nothing copies them.
internal sealed class TerrainProbe
{
    /// The vertical bands the stripe fixtures are read out in.
    public const int Bands = 6;

    public bool Valid;

    /// Brighter than the black background.
    public int Filled;

    /// The middle sixteenth of the frame, which is what a cut at the grid's centre opens.
    public double CenterLuma;

    public double LeftLuma;
    public double RightLuma;
    public double TopLuma;
    public double BottomLuma;
    public double Total;

    /// The flat ground either side of a central ridge, measured WELL CLEAR of the bright
    /// ridge stripe itself so a shadow on the ground is what moves them.
    public double LeftGround;
    public double RightGround;

    public double LeftR;
    public double LeftG;
    public double LeftB;
    public double RightR;
    public double RightG;
    public double RightB;

    /// Band CENTRE channel means: the middle half in y and the middle half of each band in x,
    /// which keeps the readout clear of the boundaries where bands blend and of the terrain's
    /// own rim.
    public double[] BandR { get; } = new double[Bands];

    public double[] BandG { get; } = new double[Bands];

    public double[] BandB { get; } = new double[Bands];
}
