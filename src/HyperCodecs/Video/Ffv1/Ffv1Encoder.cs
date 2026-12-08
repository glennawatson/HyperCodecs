// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Video.Ffv1;

/// <summary>Writes FFV1 version 3 configuration data and independent lossless frame packets.</summary>
public static class Ffv1Encoder
{
    /// <summary>The byte capacity for batching writes of a range-coded block.</summary>
    internal const int RangeWriteBatch = 512;

    /// <summary>The specification version with a separate Configuration Record.</summary>
    private const int Version = 3;

    /// <summary>The first stable micro-version of the version 3 bitstream.</summary>
    private const int MicroVersion = 4;

    /// <summary>The code for the default probability transition table.</summary>
    private const int DefaultRangeCoder = 1;

    /// <summary>The code for the grayscale or YCbCr color space.</summary>
    private const int LumaChromaColorSpace = 0;

    /// <summary>The number of one-run tables needed to select context zero for every difference.</summary>
    private const int Quantizers = 5;

    /// <summary>The length of a constant run covering one independent half of a quantizer.</summary>
    private const int QuantizerHalfEntries = 128;

    /// <summary>Appends the Configuration Record required by a container, not a standalone file header.</summary>
    /// <param name="format">The same format to use for every frame in this stream.</param>
    /// <param name="destination">The writer receiving only the Configuration Record bytes.</param>
    /// <param name="cancellationToken">Cancels before writing.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The format is outside the supported dimensions or plane layouts.</exception>
    public static void WriteConfiguration(Ffv1Format format, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        Ffv1SliceGrid.ValidateFormat(format);
        cancellationToken.ThrowIfCancellationRequested();
        Span<byte> buffer = stackalloc byte[RangeWriteBatch];
        var coder = new Ffv1RangeWriter(destination, buffer);
        WriteParameters(ref coder, format);
        coder.Finish();

        // RFC 9043 section 4.3: the Configuration Record ends with a zero-remainder CRC word.
        BinaryPrimitives.WriteUInt32BigEndian(destination.GetSpan(sizeof(uint)), coder.Parity);
        destination.Advance(sizeof(uint));
    }

    /// <summary>Appends one grayscale keyframe to a container packet writer.</summary>
    /// <param name="format">The stream format previously written by <see cref="WriteConfiguration"/>.</param>
    /// <param name="y">Exactly width times height grayscale bytes, in top-down row order.</param>
    /// <param name="destination">The writer receiving one coded packet without container framing.</param>
    /// <param name="cancellationToken">Cancels encoding; the writer may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The format is not Gray8, dimensions are unsupported, or the plane length is wrong.</exception>
    public static void Encode(Ffv1Format format, ReadOnlySpan<byte> y, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual((int)format.PixelFormat, (int)Ffv1PixelFormat.Gray8, nameof(format));
        EncodeFrame(format, new(y, default, default), default, destination, cancellationToken);
    }

    /// <summary>Appends one YCbCr keyframe without changing the range, matrix, or precision of its samples.</summary>
    /// <param name="format">The stream format previously written by <see cref="WriteConfiguration"/>.</param>
    /// <param name="y">The luma plane, in top-down row order.</param>
    /// <param name="chromaBlue">The blue-difference plane, with the same dimensions as the luma plane.</param>
    /// <param name="chromaRed">The red-difference plane, with the same dimensions as the luma plane.</param>
    /// <param name="destination">The writer receiving one coded packet without container framing.</param>
    /// <param name="cancellationToken">Cancels encoding; the writer may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The format is not YCbCr444, dimensions are unsupported, or a plane length is wrong.</exception>
    public static void Encode(
        Ffv1Format format,
        ReadOnlySpan<byte> y,
        ReadOnlySpan<byte> chromaBlue,
        ReadOnlySpan<byte> chromaRed,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual((int)format.PixelFormat, (int)Ffv1PixelFormat.LumaChroma444, nameof(format));
        ArgumentOutOfRangeException.ThrowIfNotEqual(format.BitsPerSample, VideoFrame.ByteSampleBits, nameof(format));
        EncodeFrame(format, new(y, chromaBlue, chromaRed), default, destination, cancellationToken);
    }

    /// <summary>Appends one high-precision grayscale keyframe without scaling or truncating its samples.</summary>
    /// <param name="format">The stream format previously written by <see cref="WriteConfiguration"/>.</param>
    /// <param name="y">Exactly width times height grayscale samples, in top-down row order.</param>
    /// <param name="destination">The writer receiving one coded packet without container framing.</param>
    /// <param name="cancellationToken">Cancels encoding; the writer may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The format is not Gray16, or the plane has the wrong length or precision.</exception>
    public static void EncodeHighPrecision(Ffv1Format format, ReadOnlySpan<ushort> y, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual((int)format.PixelFormat, (int)Ffv1PixelFormat.Gray16, nameof(format));
        EncodeFrame(format, default, new(y, default, default), destination, cancellationToken);
    }

    /// <summary>Appends one high-precision YCbCr keyframe without scaling or truncating its samples.</summary>
    /// <param name="format">The stream format previously written by <see cref="WriteConfiguration"/>.</param>
    /// <param name="y">The luma plane, in top-down row order.</param>
    /// <param name="chromaBlue">The blue-difference plane, with the same dimensions as the luma plane.</param>
    /// <param name="chromaRed">The red-difference plane, with the same dimensions as the luma plane.</param>
    /// <param name="destination">The writer receiving one coded packet without container framing.</param>
    /// <param name="cancellationToken">Cancels encoding; the writer may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The format is not high-precision YCbCr444, or a plane has the wrong length or precision.</exception>
    public static void EncodeHighPrecision(
        Ffv1Format format,
        ReadOnlySpan<ushort> y,
        ReadOnlySpan<ushort> chromaBlue,
        ReadOnlySpan<ushort> chromaRed,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual((int)format.PixelFormat, (int)Ffv1PixelFormat.LumaChroma444, nameof(format));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(format.BitsPerSample, VideoFrame.ByteSampleBits, nameof(format));
        EncodeFrame(format, default, new(y, chromaBlue, chromaRed), destination, cancellationToken);
    }

    /// <summary>Validates the input before visiting each independently coded slice.</summary>
    /// <param name="format">The stream format.</param>
    /// <param name="planes">The byte planes, empty for a high-precision frame.</param>
    /// <param name="wide">The high-precision planes, empty for a byte frame.</param>
    /// <param name="destination">The receiver of the frame bytes.</param>
    /// <param name="cancellationToken">Cancels the frame write.</param>
    private static void EncodeFrame(Ffv1Format format, scoped Ffv1Planes<byte> planes, scoped Ffv1Planes<ushort> wide, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        Ffv1SliceGrid.ValidateFormat(format);
        var planeSamples = format.Width * format.Height;
        var chromaSamples = format.PixelFormat == Ffv1PixelFormat.LumaChroma444 ? planeSamples : 0;
        var highPrecision = format.BitsPerSample > VideoFrame.ByteSampleBits;
        ArgumentOutOfRangeException.ThrowIfNotEqual(highPrecision ? wide.Y.Length : planes.Y.Length, planeSamples, nameof(planes.Y));
        ArgumentOutOfRangeException.ThrowIfNotEqual(highPrecision ? wide.ChromaBlue.Length : planes.ChromaBlue.Length, chromaSamples, nameof(planes.ChromaBlue));
        ArgumentOutOfRangeException.ThrowIfNotEqual(highPrecision ? wide.ChromaRed.Length : planes.ChromaRed.Length, chromaSamples, nameof(planes.ChromaRed));
        cancellationToken.ThrowIfCancellationRequested();
        Ffv1WideEncoder.ValidatePrecision(wide, format.BitsPerSample);

        var grid = Ffv1SliceGrid.Create(format);
        for (var row = 0; row < grid.Rows; row++)
        {
            for (var column = 0; column < grid.Columns; column++)
            {
                var slice = grid.GetSlice(format, column, row);
                if (highPrecision)
                {
                    Ffv1SliceWriter.WriteWide(wide, format, slice, destination, cancellationToken);
                }
                else
                {
                    Ffv1SliceWriter.Write(planes, format, slice, destination, cancellationToken);
                }
            }
        }
    }

    /// <summary>Serializes the stable FFV1 version 3 parameters in section 4.2.</summary>
    /// <param name="coder">The current Configuration Record's range coder.</param>
    /// <param name="format">The validated frame layout.</param>
    private static void WriteParameters(scoped ref Ffv1RangeWriter coder, Ffv1Format format)
    {
        Span<byte> states = stackalloc byte[Ffv1RangeStates.SymbolContexts];
        states.Fill(Ffv1RangeStates.Initial);
        coder.WriteInteger(states, Version, signed: false);
        coder.WriteInteger(states, MicroVersion, signed: false);
        coder.WriteInteger(states, format.Coding == Ffv1Coding.GolombRice ? 0 : DefaultRangeCoder, signed: false);
        coder.WriteInteger(states, LumaChromaColorSpace, signed: false);
        coder.WriteInteger(states, format.BitsPerSample, signed: false);
        coder.WriteBit(ref states[0], format.PixelFormat == Ffv1PixelFormat.LumaChroma444);
        coder.WriteInteger(states, 0, signed: false); // Horizontal subsampling exponent.
        coder.WriteInteger(states, 0, signed: false); // Vertical subsampling exponent.
        coder.WriteBit(ref states[0], false); // No extra plane.

        var grid = Ffv1SliceGrid.Create(format);
        coder.WriteInteger(states, grid.Columns - 1, signed: false);
        coder.WriteInteger(states, grid.Rows - 1, signed: false);
        coder.WriteInteger(states, 1, signed: false); // One quantization table set.
        WriteQuantizationTables(ref coder);
        coder.WriteBit(ref states[0], false); // Default initial probability states.
        coder.WriteInteger(states, 1, signed: false); // CRCs protect the configuration and every slice.
        coder.WriteInteger(states, 1, signed: false); // Every frame is a keyframe.
    }

    /// <summary>Writes five constant quantizers, selecting a single context without per-pixel gradient lookups.</summary>
    /// <param name="coder">The arithmetic writer for this Configuration Record.</param>
    private static void WriteQuantizationTables(scoped ref Ffv1RangeWriter coder)
    {
        Span<byte> states = stackalloc byte[Ffv1RangeStates.SymbolContexts];
        for (var table = 0; table < Quantizers; table++)
        {
            states.Fill(Ffv1RangeStates.Initial);
            coder.WriteInteger(states, QuantizerHalfEntries - 1, signed: false);
        }
    }
}
