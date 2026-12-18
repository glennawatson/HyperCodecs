// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The bounded codestream and header superboxes of a single JPEG 2000 image.</summary>
/// <param name="codestream">The raw Part 1 codestream.</param>
/// <param name="headers">The optional JP2 and JPX superbox payloads.</param>
/// <param name="jpx">Whether the wrapper uses JPX metadata rules.</param>
internal readonly ref struct Jpeg2000FileBoxes(ReadOnlySpan<byte> codestream, Jpeg2000FileBoxesHeaders headers, bool jpx)
{
    /// <summary>Gets the borrowed raw codestream, or an empty span when it must be assembled.</summary>
    internal ReadOnlySpan<byte> Codestream { get; init; } = codestream;

    /// <summary>Gets the validated fragment list when the codestream needs assembly.</summary>
    internal Jpeg2000FragmentList Fragments { get; init; }

    /// <summary>Gets the original JPX file for offsets stored in its cross-reference boxes.</summary>
    internal ReadOnlySpan<byte> Source { get; init; }

    /// <summary>Gets the default, codestream and compositing-layer headers.</summary>
    internal Jpeg2000FileBoxesHeaders HeaderBoxes { get; } = headers;

    /// <summary>Gets whether JPX metadata overrides apply.</summary>
    internal bool IsJpx { get; } = jpx;

    /// <summary>Gets whether the file identifies a JPH wrapper.</summary>
    internal bool IsJph { get; init; }
}
