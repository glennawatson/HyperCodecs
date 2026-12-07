// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Controls quantisation, restart intervals and scan layout for JPEG encoding.</summary>
/// <param name="Quality">The quality from 1 to 100, inclusive.</param>
/// <param name="RestartInterval">The number of minimum coded units per interval, from 1 to 65,535, or zero to disable restarts.</param>
[System.Diagnostics.DebuggerDisplay("JPEG quality {Quality}, restart interval {RestartInterval}, optimize Huffman {OptimizeHuffman}")]
public readonly record struct JpegEncodingOptions(int Quality, int RestartInterval)
{
    /// <summary>Gets a value indicating whether to build Huffman tables from the image's symbols.</summary>
    public bool OptimizeHuffman { get; init; }

    /// <summary>Gets a value indicating whether to write progressive scans instead of a baseline scan.</summary>
    public bool Progressive { get; init; }

    /// <summary>Gets the number of low coefficient bits deferred to refinement scans, from 0 to 13; a nonzero value requires progressive encoding.</summary>
    public int SuccessiveApproximationBits { get; init; }
}
