// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The fields of a FLAC frame header, which a test sets directly so it can write codes that a real encoder never writes.</summary>
/// <param name="BlockCode">The block size code.</param>
/// <param name="RateCode">The sample rate code.</param>
/// <param name="Assignment">The channel assignment.</param>
/// <param name="SizeCode">The sample size code.</param>
/// <param name="Number">The frame number, or the sample number for a variable block size.</param>
public sealed record FlacHeaderFields(int BlockCode, int RateCode, int Assignment, int SizeCode, long Number)
{
    /// <summary>Gets the bytes that follow the number when the block size code says the size is coded there.</summary>
    public byte[] BlockExtra { get; init; } = [];

    /// <summary>Gets the bytes that follow the block size when the sample rate code says the rate is coded there.</summary>
    public byte[] RateExtra { get; init; } = [];

    /// <summary>Gets a value indicating whether the blocking strategy bit says the block size varies.</summary>
    public bool Variable { get; init; }

    /// <summary>Gets the reserved bit after the sample size code, which a valid header leaves zero.</summary>
    public int ReservedBit { get; init; }
}
