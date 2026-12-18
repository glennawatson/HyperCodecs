// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Passes every call to the real hardware and keeps the last picture the C# decoder handed over, so tests can reuse its parameter sets.</summary>
/// <param name="inner">The hardware the calls go to.</param>
internal sealed class VaH265HardwareRecorder(IH265Hardware inner) : IH265Hardware
{
    /// <summary>Gets the last picture handed over, or <see langword="null"/> when none was.</summary>
    internal H265HardwarePicture? Last { get; private set; }

    /// <inheritdoc/>
    public uint RentSurface() => inner.RentSurface();

    /// <inheritdoc/>
    public void ReturnSurface(uint surface) => inner.ReturnSurface(surface);

    /// <inheritdoc/>
    public void Decode(H265HardwarePicture picture, VideoFrame frame)
    {
        Last = picture;
        inner.Decode(picture, frame);
    }
}
