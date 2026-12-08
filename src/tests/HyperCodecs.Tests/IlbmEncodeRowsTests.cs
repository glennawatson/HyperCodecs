// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.IffIlbm;

namespace HyperCodecs.Tests;

/// <summary>Checks that the plane kernels agree when the bitmap has no mask plane.</summary>
public sealed class IlbmEncodeRowsTests
{
    /// <summary>The number of pixels in the test row, which fills two blocks and a tail.</summary>
    private const int Width = 19;

    /// <summary>The seed of the pixel generator.</summary>
    private const int Seed = 0x1B3D;

    /// <summary>Writes the same colour planes with the vector kernel and the scalar kernel.</summary>
    /// <param name="cancellationToken">Cancels the writes.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Write_OpaqueRow_VectorMatchesScalar(CancellationToken cancellationToken)
    {
        var pixels = new byte[Width * ImageSize.PixelBytes];
        new SeededRandom(Seed).NextBytes(pixels);
        var header = new IlbmHeader(new(Width, 1), IlbmEncoder.ColorPlanes, IlbmMask.None, IlbmHeader.Uncompressed, 0);
        var length = header.PlaneBytes * header.StoredPlanes;
        var scalar = new byte[length];
        var vector = new byte[length];
        IlbmEncodeRows.Write(pixels, scalar, header, vectorize: false, cancellationToken);
        IlbmEncodeRows.Write(pixels, vector, header, vectorize: true, cancellationToken);
        await Assert.That(vector.AsSpan().SequenceEqual(scalar)).IsTrue();
    }
}
