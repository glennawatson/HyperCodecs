// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A decoder with no coding, which exposes how the base class hands out pictures.</summary>
/// <param name="width">The width of the pictures.</param>
/// <param name="height">The height of the pictures.</param>
internal sealed class RentingVideoDecoder(int width, int height) : VideoDecoder(width, height)
{
    /// <inheritdoc/>
    public override void Decode(MediaPacket packet, List<VideoFrame> output)
    {
    }

    /// <inheritdoc/>
    public override void Flush(List<VideoFrame> output)
    {
    }

    /// <inheritdoc/>
    public override void Reset()
    {
    }

    /// <summary>Gets a picture the way a decoder does.</summary>
    /// <param name="time">When the picture is shown.</param>
    /// <returns>The picture.</returns>
    internal VideoFrame Rent(double time) => RentFrame(Width, Height, time);

    /// <summary>Gets a picture with a precision.</summary>
    /// <param name="time">When the picture is shown.</param>
    /// <param name="bitsPerSample">The precision of the samples.</param>
    /// <returns>The picture.</returns>
    internal VideoFrame Rent(double time, int bitsPerSample) => RentFrame(Width, Height, time, 1, 1, bitsPerSample);

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
    }
}
