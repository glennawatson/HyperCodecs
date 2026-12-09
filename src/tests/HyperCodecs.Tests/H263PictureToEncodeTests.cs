// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Tests the pictures that an H.263 encoder is asked to write.</summary>
public sealed class H263PictureToEncodeTests
{
    /// <summary>The side of the pictures.</summary>
    private const int Side = 16;

    /// <summary>Checks that asking for a reference that the picture does not have is an error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RequiredReference_NoReference_ThrowsInvalidOperation() =>
        await Assert.That(static () => Make(null, null).RequiredReference).Throws<InvalidOperationException>();

    /// <summary>Checks that asking for a reconstruction that the picture does not have is an error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RequiredReconstruction_NoReconstruction_ThrowsInvalidOperation() =>
        await Assert.That(static () => Make(null, null).RequiredReconstruction).Throws<InvalidOperationException>();

    /// <summary>Checks that the reference and the reconstruction are given when the picture has them.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RequiredReferenceAndReconstruction_Present_AreReturned()
    {
        var reference = new VideoFrame(Side, Side, 0);
        var reconstruction = new VideoFrame(Side, Side, 0);
        var picture = Make(reconstruction, reference);
        await Assert.That(picture.RequiredReference).IsSameReferenceAs(reference);
        await Assert.That(picture.RequiredReconstruction).IsSameReferenceAs(reconstruction);
    }

    /// <summary>Checks that asking a decoded picture for a reference that it does not have is an error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RequiredReference_DecodedPictureWithoutReference_ThrowsInvalidOperation() =>
        await Assert.That(static () => new H263PictureReconstruction(default, new(Side, Side, 0), null, null).RequiredReference).Throws<InvalidOperationException>();

    /// <summary>Makes a picture to encode.</summary>
    /// <param name="reconstruction">The reconstruction, or null.</param>
    /// <param name="reference">The reference, or null.</param>
    /// <returns>The picture.</returns>
    private static H263PictureToEncode Make(VideoFrame? reconstruction, VideoFrame? reference) => new(new(Side, Side, 0), reconstruction, reference, default, default, 1, default);
}
