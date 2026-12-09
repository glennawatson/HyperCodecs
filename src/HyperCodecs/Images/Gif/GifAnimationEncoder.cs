// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Gif;

/// <summary>Writes GIF89a animations with exact per-frame colour tables and binary transparency.</summary>
public static class GifAnimationEncoder
{
    /// <summary>The time unit of an on-wire frame delay.</summary>
    private const long TicksPerCentisecond = 10 * TimeSpan.TicksPerMillisecond;

    /// <summary>The largest delay a GIF frame can store.</summary>
    private const long MaximumDelayTicks = ushort.MaxValue * TicksPerCentisecond;

    /// <summary>The maximum value of a packed red, green and blue background colour.</summary>
    private const uint MaximumRedGreenBlue = 0xFF_FFFF;

    /// <summary>The largest reusable one-byte-per-pixel index buffer; larger frames use direct palette lookups.</summary>
    private const int IndexLimit = 65_536;

    /// <summary>The maximum palette index storage for a stack-only animation.</summary>
    private const int StackIndices = 256;

    /// <summary>The words available to the dictionary and indices without renting storage.</summary>
    private const int StackWords = GifLzwEncoder.StackSlots + (StackIndices / sizeof(uint));

    /// <summary>Writes a GIF animation without a global background or repeat extension.</summary>
    /// <param name="frames">The images in display order. Each needs at most 256 colours including transparency.</param>
    /// <param name="size">The logical screen size.</param>
    /// <param name="destination">The writer that receives the GIF.</param>
    /// <param name="cancellationToken">Cancels encoding, which may leave incomplete output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Encode(ReadOnlySpan<GifAnimationFrame> frames, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(frames, size, null, null, destination, cancellationToken);

    /// <summary>Writes an animation with optional repeating playback and a global background.</summary>
    /// <param name="frames">The images in display order. Delays are rounded to the nearest centisecond, up at ties.</param>
    /// <param name="size">The logical screen size.</param>
    /// <param name="repeatCount">Additional plays, zero to repeat forever, or null to omit the repeat extension.</param>
    /// <param name="backgroundRedGreenBlue">A packed 0xRRGGBB logical screen background, or null for no global colour table.</param>
    /// <param name="destination">The writer that receives the GIF.</param>
    /// <param name="cancellationToken">Cancels encoding, which may leave incomplete output.</param>
    public static void Encode(
        ReadOnlySpan<GifAnimationFrame> frames,
        ImageSize size,
        ushort? repeatCount,
        uint? backgroundRedGreenBlue,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        GifEncoder.Validate(size, destination, cancellationToken);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((long)size.Width * size.Height, int.MaxValue / ImageSize.PixelBytes, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(backgroundRedGreenBlue.GetValueOrDefault(), MaximumRedGreenBlue, nameof(backgroundRedGreenBlue));
        var workspace = ValidateFrames(frames, size, cancellationToken);
        WriteScreen(size, backgroundRedGreenBlue, destination);
        if (repeatCount is { } repeats)
        {
            GifWriteHeaders.WriteRepeat(destination, repeats);
        }

        EncodeFrames(frames, workspace, destination, cancellationToken);
        GifWriteHeaders.WriteTrailer(destination);
    }

    /// <summary>Checks the descriptors before writing and finds the largest dictionary required.</summary>
    /// <param name="frames">The images in display order.</param>
    /// <param name="size">The logical screen size.</param>
    /// <param name="token">Cancels validation between frames.</param>
    /// <returns>The required reusable scratch space.</returns>
    private static Workspace ValidateFrames(ReadOnlySpan<GifAnimationFrame> frames, ImageSize size, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frames.Length, nameof(frames));
        var maximum = 0;
        var indexed = 0;
        foreach (ref readonly var frame in frames)
        {
            token.ThrowIfCancellationRequested();
            ValidateFrame(frame, size);
            var count = frame.Pixels.Length / ImageSize.PixelBytes;
            maximum = Math.Max(maximum, count);
            if (count <= IndexLimit)
            {
                indexed = Math.Max(indexed, count);
            }
        }

        return new(GifLzwEncoderDictionary.GetSlotCount(maximum), indexed);
    }

    /// <summary>Validates one rectangle, delay and disposal method.</summary>
    /// <param name="frame">The frame descriptor and pixels.</param>
    /// <param name="size">The logical screen size.</param>
    private static void ValidateFrame(in GifAnimationFrame frame, ImageSize size)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frame.Size.Width, nameof(frame.Size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frame.Size.Height, nameof(frame.Size));
        ArgumentOutOfRangeException.ThrowIfNegative(frame.Left, nameof(frame.Left));
        ArgumentOutOfRangeException.ThrowIfNegative(frame.Top, nameof(frame.Top));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frame.Size.Width, size.Width - frame.Left, nameof(frame.Size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frame.Size.Height, size.Height - frame.Top, nameof(frame.Size));
        ArgumentOutOfRangeException.ThrowIfNotEqual(frame.Pixels.Length, frame.Size.RedGreenBlueAlphaByteCount, nameof(frame.Pixels));
        ArgumentOutOfRangeException.ThrowIfNegative(frame.Delay.Ticks, nameof(frame.Delay));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frame.Delay.Ticks, MaximumDelayTicks, nameof(frame.Delay));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)frame.Disposal, (uint)GifDisposal.RestorePrevious, nameof(frame.Disposal));
    }

    /// <summary>Writes the logical screen and, when requested, a background-only global colour table.</summary>
    /// <param name="size">The logical screen size.</param>
    /// <param name="background">The packed RGB colour or null.</param>
    /// <param name="destination">The GIF writer.</param>
    private static void WriteScreen(ImageSize size, uint? background, IBufferWriter<byte> destination)
    {
        const int GreenShift = 8;
        const int RedShift = 16;
        var redGreenBlue = background.GetValueOrDefault();
        Span<byte> entry = [(byte)(redGreenBlue >> RedShift), (byte)(redGreenBlue >> GreenShift), (byte)redGreenBlue];
        var palette = background.HasValue ? entry : Span<byte>.Empty;
        var width = GifWriteHeaders.PaletteWidth(palette);
        var length = GifWriteHeaders.ScreenLength + GifWriteHeaders.PaletteBytes(width);
        GifWriteHeaders.WriteScreen(destination.GetSpan(length)[..length], size, palette, width, 0);
        destination.Advance(length);
    }

    /// <summary>Reuses one palette and LZW workspace across all frames.</summary>
    /// <param name="frames">The images in display order.</param>
    /// <param name="workspace">The maximum sizes of the dictionary and index buffer.</param>
    /// <param name="destination">The GIF writer.</param>
    /// <param name="token">Cancels palette construction and compression.</param>
    [SkipLocalsInit]
    private static void EncodeFrames(ReadOnlySpan<GifAnimationFrame> frames, Workspace workspace, IBufferWriter<byte> destination, CancellationToken token)
    {
        var words = workspace.Dictionary + ((workspace.IndexBytes + sizeof(uint) - 1) / sizeof(uint));
        var rented = words <= StackWords ? null : ArrayPool<uint>.Shared.Rent(words);
        Span<uint> scratch = rented is null ? stackalloc uint[StackWords] : rented;
        try
        {
            Span<uint> colours = stackalloc uint[GifColours.MaximumColours];
            Span<ushort> lookup = stackalloc ushort[GifEncoderPalette.Slots];
            Span<byte> palette = stackalloc byte[GifColours.MaximumColours * GifColours.EntryBytes];
            var table = scratch[..workspace.Dictionary];
            var indices = MemoryMarshal.AsBytes(scratch[workspace.Dictionary..words])[..workspace.IndexBytes];
            var frameScratch = new FrameScratch(colours, lookup, palette, table, indices);
            foreach (ref readonly var frame in frames)
            {
                WriteFrame(frame, frameScratch, destination, token);
            }
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<uint>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Builds an exact table and writes a single table-based image.</summary>
    /// <param name="frame">The rectangle and its display settings.</param>
    /// <param name="scratch">The reused palette, dictionary and optional index storage.</param>
    /// <param name="destination">The GIF writer.</param>
    /// <param name="token">Cancels encoding.</param>
    private static void WriteFrame(
        in GifAnimationFrame frame,
        scoped in FrameScratch scratch,
        IBufferWriter<byte> destination,
        CancellationToken token)
    {
        var pixels = frame.Pixels.Span;
        var count = pixels.Length / ImageSize.PixelBytes;
        var indices = count <= scratch.Indices.Length ? scratch.Indices[..count] : default;
        var exact = new GifEncoderPalette(scratch.Colours, scratch.Lookup);
        exact.IndexPixels(pixels, frame.Size.Width, indices, token);
        var redGreenBlue = scratch.Palette[..(exact.Count * GifColours.EntryBytes)];
        exact.WriteRedGreenBlue(redGreenBlue);
        var minimum = WriteFrameHeader(frame, redGreenBlue, exact.TransparentIndex, destination);
        var table = scratch.Dictionary[..GifLzwEncoderDictionary.GetSlotCount(count)];
        var source = indices.IsEmpty ? new GifEncoderIndices(pixels, scratch.Colours, scratch.Lookup) : new(indices);
        GifLzwEncoder.EncodeCore(source, frame.Size, minimum, destination, table, token);
    }

    /// <summary>Writes a frame's graphic control, image descriptor and local colour table.</summary>
    /// <param name="frame">The rectangle and its display settings.</param>
    /// <param name="redGreenBlue">The unpadded local palette.</param>
    /// <param name="transparent">The transparent index, or -1.</param>
    /// <param name="destination">The GIF writer.</param>
    /// <returns>The frame's minimum LZW code width.</returns>
    private static int WriteFrameHeader(in GifAnimationFrame frame, ReadOnlySpan<byte> redGreenBlue, int transparent, IBufferWriter<byte> destination)
    {
        const int PaletteOffset = GifWriteHeaders.ControlLength + GifWriteHeaders.ImageLength;
        const int Half = 2;
        var width = GifWriteHeaders.PaletteWidth(redGreenBlue);
        var length = PaletteOffset + GifWriteHeaders.PaletteBytes(width) + 1;
        var bytes = destination.GetSpan(length)[..length];
        var delay = (ushort)((frame.Delay.Ticks + (TicksPerCentisecond / Half)) / TicksPerCentisecond);
        GifWriteHeaders.WriteControl(bytes, frame.Disposal, delay, transparent);
        GifWriteHeaders.WriteImage(bytes[GifWriteHeaders.ControlLength..], frame.Size, frame.Left, frame.Top, width);
        GifWriteHeaders.WritePalette(bytes[PaletteOffset..^1], redGreenBlue);
        var minimum = GifWriteHeaders.MinimumWidth(width);
        bytes[^1] = (byte)minimum;
        destination.Advance(length);
        return minimum;
    }

    /// <summary>The scratch requirements shared by all frames of an animation.</summary>
    /// <param name="Dictionary">The dictionary's word count.</param>
    /// <param name="IndexBytes">The index cache's byte count.</param>
    private readonly record struct Workspace(int Dictionary, int IndexBytes);

    /// <summary>Holds the palette, dictionary and index cache borrowed by one frame.</summary>
    /// <param name="colours">The canonical RGBA entries.</param>
    /// <param name="lookup">The packed-colour hash slots.</param>
    /// <param name="palette">The RGB table serialized to the GIF.</param>
    /// <param name="dictionary">The reusable LZW dictionary slots.</param>
    /// <param name="indices">The optional index cache.</param>
    private readonly ref struct FrameScratch(Span<uint> colours, Span<ushort> lookup, Span<byte> palette, Span<uint> dictionary, Span<byte> indices)
    {
        /// <summary>Gets the canonical RGBA entries.</summary>
        internal Span<uint> Colours { get; } = colours;

        /// <summary>Gets the packed-colour hash slots.</summary>
        internal Span<ushort> Lookup { get; } = lookup;

        /// <summary>Gets the RGB table bytes.</summary>
        internal Span<byte> Palette { get; } = palette;

        /// <summary>Gets the LZW dictionary slots.</summary>
        internal Span<uint> Dictionary { get; } = dictionary;

        /// <summary>Gets the optional index cache.</summary>
        internal Span<byte> Indices { get; } = indices;
    }
}
