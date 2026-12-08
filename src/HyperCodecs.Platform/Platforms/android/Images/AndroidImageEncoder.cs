// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HyperCodecs.Images;

namespace HyperCodecs.Platform.Images;

/// <summary>Compresses straight RGBA8 using the Android NDK bitmap encoder.</summary>
internal static unsafe class AndroidImageEncoder
{
    /// <summary>The <c>ADATASPACE_SRGB</c> value for standard full-range RGBA input.</summary>
    private const int SrgbDataSpace = 0x08810000;

    /// <summary>The <c>ANDROID_BITMAP_COMPRESS_FORMAT_JPEG</c> value.</summary>
    private const int NativeJpeg = 0;

    /// <summary>The <c>ANDROID_BITMAP_COMPRESS_FORMAT_PNG</c> value.</summary>
    private const int NativePng = 1;

    /// <summary>The JPEG quality hint, ignored for PNG.</summary>
    private const int Quality = 90;

    /// <summary>The first allocation of compressed output, in bytes.</summary>
    private const int InitialCapacity = 4096;

    /// <summary>The growth factor for the native staging buffer.</summary>
    private const int GrowthFactor = 2;

    /// <summary>Appends one complete PNG or JPEG obtained through <c>AndroidBitmap_compress</c>.</summary>
    /// <param name="format">The requested output format.</param>
    /// <param name="pixels">Packed top-down straight RGBA8. JPEG discards alpha.</param>
    /// <param name="size">The positive input dimensions.</param>
    /// <param name="destination">The writer to advance only if compression succeeds.</param>
    /// <param name="reason">Receives why the Android encoder could not write the image.</param>
    /// <param name="cancellationToken">Cancels before compression or before publishing its result.</param>
    /// <returns>Whether a complete encoded image was written.</returns>
    internal static bool TryEncode(
        ImageFileFormat format,
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        IBufferWriter<byte> destination,
        out string? reason,
        CancellationToken cancellationToken)
    {
        if (format is not (ImageFileFormat.Jpeg or ImageFileFormat.Png))
        {
            reason = "The Android encoder writes PNG and JPEG only.";
            return false;
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, int.MaxValue / AndroidBitmapInfo.PixelBytes / size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));

        var output = default(CompressedOutput);
        try
        {
            var info = new AndroidBitmapInfo(
                (uint)size.Width,
                (uint)size.Height,
                (uint)(size.Width * AndroidBitmapInfo.PixelBytes),
                AndroidBitmapInfo.Rgba8888,
                AndroidBitmapInfo.AlphaUnpremultiplied);
            var nativeFormat = format == ImageFileFormat.Png ? NativePng : NativeJpeg;
            cancellationToken.ThrowIfCancellationRequested();
            if (!TryCompress(info, pixels, nativeFormat, ref output, out reason))
            {
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();
            destination.Write(new(output.Bytes, output.Length));
            return true;
        }
        finally
        {
            NativeMemory.Free(output.Bytes);
        }
    }

    /// <summary>Calls the encoder and rejects empty or incomplete native output.</summary>
    /// <param name="info">The native description of the packed source pixels.</param>
    /// <param name="pixels">The caller's immutable source pixels.</param>
    /// <param name="format">The Android NDK format code.</param>
    /// <param name="output">Callback storage for the compressed bytes.</param>
    /// <param name="reason">Receives an error when compression fails.</param>
    /// <returns>Whether Android produced compressed bytes successfully.</returns>
    private static bool TryCompress(
        in AndroidBitmapInfo info,
        ReadOnlySpan<byte> pixels,
        int format,
        ref CompressedOutput output,
        out string? reason)
    {
        try
        {
            fixed (byte* source = pixels)
            {
                fixed (CompressedOutput* context = &output)
                {
                    if (NativeMethods.Compress(in info, SrgbDataSpace, source, format, Quality, context, &Write) != NativeMethods.Success
                        || output.Length == 0)
                    {
                        reason = "Android could not compress the bitmap.";
                        return false;
                    }
                }
            }
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            reason = NativeMethods.Unavailable;
            return false;
        }

        reason = null;
        return true;
    }

    /// <summary>Appends data from Android's synchronous compression callback.</summary>
    /// <param name="context">The encoder invocation's live output buffer.</param>
    /// <param name="data">The compressed chunk, valid until the callback returns.</param>
    /// <param name="count">The chunk length in bytes.</param>
    /// <returns>A C <c>bool</c> reporting whether Android can continue writing.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte Write(void* context, byte* data, nuint count)
    {
        ref var output = ref *(CompressedOutput*)context;
        if (count == 0)
        {
            return 1;
        }

        if (count > (nuint)(int.MaxValue - output.Length))
        {
            return 0;
        }

        var bytes = (int)count;
        var length = output.Length + bytes;
        if (length > output.Capacity && !TryGrow(ref output, length))
        {
            return 0;
        }

        new ReadOnlySpan<byte>(data, bytes).CopyTo(new(output.Bytes + output.Length, bytes));
        output.Length = length;
        return 1;
    }

    /// <summary>Grows callback storage without letting an allocation exception cross the native boundary.</summary>
    /// <param name="output">The existing staging buffer.</param>
    /// <param name="required">The total bytes about to be stored.</param>
    /// <returns>Whether the allocation succeeded.</returns>
    private static bool TryGrow(ref CompressedOutput output, int required)
    {
        var capacity = output.Capacity <= int.MaxValue / GrowthFactor
            ? Math.Max(required, output.Capacity * GrowthFactor)
            : required;
        capacity = Math.Max(capacity, InitialCapacity);
        try
        {
            output.Bytes = (byte*)NativeMemory.Realloc(output.Bytes, (nuint)capacity);
            output.Capacity = capacity;
            return true;
        }
        catch (OutOfMemoryException)
        {
            return false;
        }
    }

    /// <summary>Per-compression staging storage passed by address to Android.</summary>
    private struct CompressedOutput
    {
        /// <summary>Gets or sets the native staging allocation.</summary>
        internal byte* Bytes { get; set; }

        /// <summary>Gets or sets the allocated capacity in bytes.</summary>
        internal int Capacity { get; set; }

        /// <summary>Gets or sets the number of encoded bytes in the allocation.</summary>
        internal int Length { get; set; }
    }
}
