// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Supplies coordinates and optional zero pixels for generic arithmetic decoding.</summary>
/// <param name="offsets">The adaptive context coordinates in bit order.</param>
/// <param name="skip">The packed mask of pixels not present in the bitstream.</param>
internal readonly ref struct GenericRegionsArithmeticTemplate(ReadOnlySpan<short> offsets, ReadOnlySpan<byte> skip)
{
    /// <summary>Gets the coordinate pairs in context order.</summary>
    internal ReadOnlySpan<short> Offsets { get; } = offsets;

    /// <summary>Gets the packed mask, or an empty span when all pixels are coded.</summary>
    internal ReadOnlySpan<byte> Skip { get; } = skip;
}
