// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks that the shared decoder entry point recognises and decodes EPS files.</summary>
public sealed class LegacyRasterEpsTests
{
    /// <summary>The side of the drawing's bounding box.</summary>
    private const int Side = 8;

    /// <summary>Reads the size and decodes a small EPS drawing through the shared entry points.</summary>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task GetSizeAndDecode_Eps_ReturnTheBoundingBoxSize(CancellationToken token)
    {
        var source =
            """
            %!PS-Adobe-3.0 EPSF-3.0
            %%BoundingBox: 0 0 8 8
            1 setlinewidth
            1 1 moveto
            0 6 rlineto 6 0 rlineto 0 -6 rlineto closepath
            stroke
            """u8.ToArray();
        var size = ImageDecoders.GetSize(source, token);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(source, output, token)).IsEqualTo(size);
        await Assert.That(size).IsEqualTo(new(Side, Side));
    }
}
