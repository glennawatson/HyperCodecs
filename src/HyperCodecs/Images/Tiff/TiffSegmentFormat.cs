// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>The framing and codec of one TIFF strip or tile.</summary>
/// <param name="Compression">The TIFF Compression field.</param>
/// <param name="Width">The stored number of pixels per row.</param>
/// <param name="Rows">The number of encoded rows.</param>
/// <param name="LeastSignificantBitFirst">Whether the encoded bytes have reversed bit order.</param>
/// <param name="T4Options">The TIFF T4Options field.</param>
/// <param name="T6Options">The TIFF T6Options field.</param>
internal readonly record struct TiffSegmentFormat(
    uint Compression,
    int Width,
    int Rows,
    bool LeastSignificantBitFirst,
    uint T4Options,
    uint T6Options);
