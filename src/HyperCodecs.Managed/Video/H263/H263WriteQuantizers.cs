// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The requested quantizers and optional recording of coded quantizers during picture writing.</summary>
/// <param name="requested">The caller's quantizers in raster order, or an empty span for a fixed quantizer.</param>
/// <param name="deblocking">The quantizers and skip flags consumed by the optional in-loop filter.</param>
internal readonly ref struct H263WriteQuantizers(ReadOnlySpan<byte> requested, H263DeblockingMap deblocking)
{
    /// <summary>The caller's requested macroblock quantizers.</summary>
    private readonly ReadOnlySpan<byte> _requested = requested;

    /// <summary>Gets the quantizers consumed by the optional in-loop filter.</summary>
    internal H263DeblockingMap Deblocking { get; } = deblocking;

    /// <summary>Selects a macroblock quantizer from the caller's map or the current picture quantizer.</summary>
    /// <param name="index">The macroblock address in raster order.</param>
    /// <param name="current">The quantizer currently in effect.</param>
    /// <returns>The selected luma quantizer.</returns>
    internal int At(int index, int current) => _requested.IsEmpty ? current : _requested[index];
}
