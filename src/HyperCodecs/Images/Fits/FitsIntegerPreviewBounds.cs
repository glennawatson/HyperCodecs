// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Fits;

/// <summary>Finds bounds for unscaled signed integer previews without converting every sample to double.</summary>
internal static class FitsIntegerPreviewBounds
{
    /// <summary>Finds the storage extrema, then converts only the two endpoints into display values.</summary>
    /// <param name="source">The nonempty big-endian FITS plane.</param>
    /// <param name="type">A signed integer sample type.</param>
    /// <param name="token">Cancels scanning.</param>
    /// <returns>The display interval of the integer plane.</returns>
    internal static FitsPreviewWindow Find(ReadOnlySpan<byte> source, FitsSampleType type, CancellationToken token) => type switch
    {
        FitsSampleType.Int16 => FindTyped<short>(source, token),
        FitsSampleType.Int32 => FindTyped<int>(source, token),
        _ => FindTyped<long>(source, token),
    };

    /// <summary>Scans native-order batches in their original integer representation.</summary>
    /// <typeparam name="T">The exact signed integer storage type.</typeparam>
    /// <param name="source">The big-endian plane.</param>
    /// <param name="token">Cancels between batches.</param>
    /// <returns>The smallest and largest stored sample values.</returns>
    private static FitsPreviewWindow FindTyped<T>(ReadOnlySpan<byte> source, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        const int BatchCount = 1024;
        var min = T.MaxValue;
        var max = T.MinValue;
        var width = Unsafe.SizeOf<T>();
        Span<T> scratch = stackalloc T[BatchCount];
        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var count = Math.Min(source.Length / width, BatchCount);
            var bytes = source[..(count * width)];
            if (BitConverter.IsLittleEndian)
            {
                var native = scratch[..count];
                FitsSampleStorage.Copy(bytes, MemoryMarshal.AsBytes(native), width);
                SpanIntegerExtrema.Include(native, ref min, ref max);
            }
            else
            {
                SpanIntegerExtrema.Include(MemoryMarshal.Cast<byte, T>(bytes), ref min, ref max);
            }

            source = source[bytes.Length..];
        }

        return new(double.CreateChecked(min), double.CreateChecked(max));
    }
}
