// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if WINDOWS
namespace HyperCodecs.Tests;

/// <summary>What the fake transform does when it is asked for a picture: it answers with a result and, when the result is a success, fills the sample.</summary>
/// <param name="Result">The HRESULT of the call.</param>
/// <param name="Picture">The NV12 bytes put in the sample when the result is a success.</param>
/// <param name="Time">The time put on the sample, in 100 nanosecond units.</param>
/// <param name="StripBuffers">Whether the sample is emptied of its buffers instead of filled, so the picture cannot be read.</param>
internal sealed record FakeOutputStep(int Result, byte[] Picture, long Time, bool StripBuffers = false)
{
    /// <summary>Makes a step that succeeds but leaves the sample without a buffer.</summary>
    /// <returns>The step.</returns>
    internal static FakeOutputStep Strip() => new(0, [], 0, true);

    /// <summary>Makes a step that fails or reports a state, with no picture.</summary>
    /// <param name="result">The HRESULT.</param>
    /// <returns>The step.</returns>
    internal static FakeOutputStep Answer(int result) => new(result, [], 0);

    /// <summary>Makes a step that gives a picture.</summary>
    /// <param name="picture">The NV12 bytes.</param>
    /// <param name="time">The time of the picture, in 100 nanosecond units.</param>
    /// <returns>The step.</returns>
    internal static FakeOutputStep Give(byte[] picture, long time) => new(0, picture, time);
}
#endif
