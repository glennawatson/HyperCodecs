// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Supplies one dequantized coefficient row at a time in native subband coordinates.</summary>
/// <typeparam name="T">Integer 5/3 or floating-point 9/7 coefficients.</typeparam>
internal interface IJpeg2000WaveletRowSource<T>
    where T : unmanaged
{
    /// <summary>Writes a subband row across its full width.</summary>
    /// <param name="resolution">The resolution index, zero at the coarsest band.</param>
    /// <param name="band">The subband orientation.</param>
    /// <param name="row">The absolute vertical subband coordinate.</param>
    /// <param name="destination">The row's coefficients. An empty span requests no samples.</param>
    /// <param name="token">Cancels the read.</param>
    void CopyBandRow(int resolution, Jpeg2000Tile.BandKind band, uint row, scoped Span<T> destination, CancellationToken token);
}
