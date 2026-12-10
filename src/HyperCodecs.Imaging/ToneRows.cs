// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Imaging;

/// <summary>Looks up each straight channel of a row in a tone table.</summary>
internal static class ToneRows
{
    /// <summary>The pixels converted at a time, 1 KB on the stack.</summary>
    private const int BlockPixels = 256;

    /// <summary>The index of blue.</summary>
    private const int BlueIndex = 2;

    /// <summary>Applies a table to a row: unpremultiply a block, look up each channel, premultiply it back.</summary>
    /// <param name="row">The premultiplied row, changed in place.</param>
    /// <param name="table">The table.</param>
    internal static void Apply(Span<byte> row, ImageToneTable table)
    {
        Span<byte> straight = stackalloc byte[BlockPixels * FramePixel.Bytes];
        ref var red = ref MemoryMarshal.GetReference(table.Red);
        ref var green = ref MemoryMarshal.GetReference(table.Green);
        ref var blue = ref MemoryMarshal.GetReference(table.Blue);
        for (var start = 0; start < row.Length; start += straight.Length)
        {
            var part = row.Slice(start, Math.Min(straight.Length, row.Length - start));
            var block = straight[..part.Length];
            PremultipliedAlpha.Unpremultiply(part, block);
            ref var pixel = ref MemoryMarshal.GetReference(block);
            for (var at = 0; at < block.Length; at += FramePixel.Bytes)
            {
                // Every index is a byte and every table holds 256 values, so the lookups cannot leave the tables.
                ref var r = ref Unsafe.Add(ref pixel, at);
                ref var g = ref Unsafe.Add(ref r, 1);
                ref var b = ref Unsafe.Add(ref r, BlueIndex);
                r = Unsafe.Add(ref red, r);
                g = Unsafe.Add(ref green, g);
                b = Unsafe.Add(ref blue, b);
            }

            PremultipliedAlpha.Premultiply(block, part);
        }
    }
}
