// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Tests;

/// <summary>Tests how the surfaces that the decoder reconstructs into are reused.</summary>
public sealed class MpegVideoCodedFramesTests
{
    /// <summary>The side of the sequences.</summary>
    private const int Side = 32;

    /// <summary>The frames a second.</summary>
    private const int Rate = 25;

    /// <summary>Checks that a returned surface is reused for a sequence with the same size and chroma, and not for one that differs in any of them.</summary>
    /// <param name="returnedChroma">The chroma format of the returned surface.</param>
    /// <param name="returnedSide">The side of the returned surface.</param>
    /// <param name="requestedChroma">The chroma format that is asked for.</param>
    /// <param name="reused">Whether the surface is reused.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ChromaSampling.Yuv420, Side, ChromaSampling.Yuv420, true)]
    [Arguments(ChromaSampling.Yuv420, Side / 2, ChromaSampling.Yuv420, false)]
    [Arguments(ChromaSampling.Yuv444, Side, ChromaSampling.Yuv420, false)]
    [Arguments(ChromaSampling.Yuv422, Side, ChromaSampling.Yuv420, false)]
    public async Task Rent_ReturnedSurface_IsReusedOnlyForTheSameLayout(int returnedChroma, int returnedSide, int requestedChroma, bool reused)
    {
        var frames = new MpegVideoCodedFrames();
        var returned = frames.Rent(Sequence(returnedChroma, returnedSide));
        frames.Return(returned);
        var rented = frames.Rent(Sequence(requestedChroma, Side));
        await Assert.That(ReferenceEquals(rented, returned)).IsEqualTo(reused);
    }

    /// <summary>Makes a progressive sequence.</summary>
    /// <param name="chroma">The chroma format.</param>
    /// <param name="side">The side in pixels.</param>
    /// <returns>The sequence.</returns>
    private static MpegVideoSequence Sequence(int chroma, int side) => new(side, side, chroma, true, true, false, new(default, Rate, 1));
}
