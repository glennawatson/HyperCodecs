// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Netpbm;

namespace HyperCodecs.Tests;

/// <summary>Checks which pixel layouts the direct byte raster decoder accepts.</summary>
public sealed class NetpbmByteRasterTests
{
    /// <summary>The width of the test raster.</summary>
    private const int Width = 2;

    /// <summary>Decodes only the tuples whose depth matches, and declines the rest.</summary>
    /// <param name="tuple">The tuple type.</param>
    /// <param name="depth">The declared samples per pixel.</param>
    /// <param name="accepted">Whether the raster is decoded directly.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(2, 1, true)]
    [Arguments(4, 3, true)]
    [Arguments(5, 4, true)]
    [Arguments(2, 2, false)]
    [Arguments(4, 4, false)]
    [Arguments(5, 3, false)]
    [Arguments(3, 2, false)]
    [Arguments(6, 1, false)]
    public async Task TryDecode_Tuple_AcceptsMatchingDepthOnly(int tuple, int depth, bool accepted, CancellationToken token)
    {
        NetpbmLayout layout = new(new(Width, 1), depth, byte.MaxValue, NetpbmRasterKind.RawSamples, (NetpbmTuple)tuple);
        var source = new byte[Width * depth];
        var destination = new byte[Width * ImageSize.PixelBytes];
        await Assert.That(NetpbmByteRaster.TryDecode(source, destination, layout, token)).IsEqualTo(accepted);
    }
}
