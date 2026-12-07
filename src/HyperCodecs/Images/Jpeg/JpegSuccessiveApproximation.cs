// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>The successive-approximation positions in a JPEG scan (T.81 B.2.3).</summary>
/// <param name="High">The previous approximation bit, or zero for the initial scan.</param>
/// <param name="Low">The approximation bit carried by this scan.</param>
internal readonly record struct JpegSuccessiveApproximation(int High, int Low)
{
    /// <summary>Gets the packed Ah and Al scan-header fields.</summary>
    internal byte Packed => (byte)((High << JpegHeader.NibbleBits) | Low);

    /// <summary>Returns the initial truncation or the next single-bit refinement.</summary>
    /// <param name="bits">The number of bits deferred by the initial scan.</param>
    /// <param name="pass">Zero for the initial scan, otherwise the refinement pass.</param>
    /// <returns>The approximation positions for the scan.</returns>
    internal static JpegSuccessiveApproximation AtPass(int bits, int pass)
    {
        var low = bits - pass;
        return new(pass == 0 ? 0 : low + 1, low);
    }
}
