// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video;

namespace HyperCodecs.Tests;

/// <summary>Checks each way that NV12 memory can be too small for the picture it is read as.</summary>
public sealed partial class Nv12PlanesTests
{
    /// <summary>The precision of a picture that has more than byte samples.</summary>
    private const int WideBits = 10;

    /// <summary>Checks that one run of memory is refused when its stride, its rows or its length are short.</summary>
    /// <param name="stride">The stride.</param>
    /// <param name="lumaRows">The luma rows.</param>
    /// <param name="length">The length of the memory.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PictureSide - 1, PictureSide, PictureSide * PictureSide * 2)]
    [Arguments(PictureSide, PictureSide - 1, PictureSide * PictureSide * 2)]
    [Arguments(PictureSide, PictureSide, PictureSide * PictureSide)]
    public async Task Copy_OneRunOfMemoryTooSmall_ThrowsArgument(int stride, int lumaRows, int length)
    {
        var frame = new VideoFrame(PictureSide, PictureSide, 0);
        var source = new byte[length];
        await Assert.That(() => Nv12Planes.Copy(source, stride, lumaRows, frame)).ThrowsExactly<ArgumentException>();
    }

    /// <summary>Checks that two runs of memory are refused when a stride or a length is short.</summary>
    /// <param name="lumaStride">The luma stride.</param>
    /// <param name="colourStride">The colour stride.</param>
    /// <param name="lumaLength">The length of the luma memory.</param>
    /// <param name="colourLength">The length of the colour memory.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PictureSide - 1, PictureSide, PictureSide * PictureSide, PictureSide * PictureSide)]
    [Arguments(PictureSide, PictureSide - 1, PictureSide * PictureSide, PictureSide * PictureSide)]
    [Arguments(PictureSide, PictureSide, (PictureSide * PictureSide) - 1, PictureSide * PictureSide)]
    [Arguments(PictureSide, PictureSide, PictureSide * PictureSide, 0)]
    public async Task Copy_TwoRunsOfMemoryTooSmall_ThrowsArgument(int lumaStride, int colourStride, int lumaLength, int colourLength)
    {
        var frame = new VideoFrame(PictureSide, PictureSide, 0);
        var luma = new byte[lumaLength];
        var colour = new byte[colourLength];
        await Assert.That(() => Nv12Planes.Copy(luma, lumaStride, colour, colourStride, frame)).ThrowsExactly<ArgumentException>();
    }

    /// <summary>Checks that a picture with more than byte samples is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Copy_WideSamplePicture_ThrowsArgumentOutOfRange()
    {
        var frame = new VideoFrame(PictureSide, PictureSide, 0, 1, 1, WideBits);
        var luma = new byte[PictureSide * PictureSide];
        var colour = new byte[PictureSide * PictureSide];
        await Assert.That(() => Nv12Planes.Copy(luma, PictureSide, colour, PictureSide, frame)).ThrowsExactly<ArgumentOutOfRangeException>();
    }
}
