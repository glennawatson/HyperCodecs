// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Platform.Video;

/// <summary>Why an operating system decoder could not be set up: the step that failed and the code the system gave.</summary>
/// <param name="Step">What was being done.</param>
/// <param name="Result">The system's result code, or 0 when it gave none.</param>
[DebuggerDisplay("DecoderFailure: {Step} 0x{Result,h}")]
internal readonly record struct DecoderFailure(string Step, int Result)
{
    /// <summary>Gets the failure as a sentence.</summary>
    /// <returns>The sentence.</returns>
    public override string ToString() => $"{Step} (0x{Result:X8})";

    /// <summary>Gets the reason to report for an attempt to make a decoder.</summary>
    /// <param name="decoder">What the attempt made.</param>
    /// <returns>This failure as a sentence when there is no decoder, otherwise <see langword="null"/>.</returns>
    internal string? ReasonWhenMissing(VideoDecoder? decoder) => decoder is null ? ToString() : null;
}
