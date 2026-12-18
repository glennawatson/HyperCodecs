// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Expands bundled VP8L color indices to full pixels.</summary>
internal static class WebpColorIndex
{
    /// <summary>Expands the indices in place from the end of the image.</summary>
    /// <param name="pixels">The compact coded pixels and space for the expanded image.</param>
    /// <param name="size">The expanded dimensions.</param>
    /// <param name="table">The decoded color table.</param>
    /// <param name="bits">The base-two exponent of the number of indices per coded pixel.</param>
    /// <param name="cancellationToken">Cancels expansion.</param>
    internal static void Undo(Span<uint> pixels, ImageSize size, ReadOnlySpan<uint> table, int bits, CancellationToken cancellationToken)
    {
        var codedWidth = WebpEntropy.Blocks(size.Width, bits);
        for (var y = size.Height - 1; y >= 0; y--)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var compact = pixels.Slice(y * codedWidth, codedWidth);
            var expanded = pixels.Slice(y * size.Width, size.Width);
            ExpandRow(compact, expanded, table, bits);
        }
    }

    /// <summary>Reads indices from the packed green channel and writes resolved colors.</summary>
    /// <param name="compact">The bundled input.</param>
    /// <param name="expanded">The expanded row.</param>
    /// <param name="table">The available colors.</param>
    /// <param name="bits">The pixel bundling exponent.</param>
    private static void ExpandRow(ReadOnlySpan<uint> compact, Span<uint> expanded, ReadOnlySpan<uint> table, int bits)
    {
        var indexBits = WebpAlphaRedGreenBlue.GreenShift >> bits;
        var indexMask = (1 << indexBits) - 1;
        var bundleMask = (1 << bits) - 1;
        for (var x = expanded.Length - 1; x >= 0; x--)
        {
            var bundle = compact[x >> bits] >> WebpAlphaRedGreenBlue.GreenShift;
            var index = (int)(bundle >> ((x & bundleMask) * indexBits)) & indexMask;
            expanded[x] = index < table.Length ? table[index] : 0;
        }
    }
}
