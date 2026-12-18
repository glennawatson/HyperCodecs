// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Gif;

/// <summary>Reads GIF block framing without copying sub-block payloads.</summary>
internal ref struct GifBlocks
{
    /// <summary>The image descriptor introducer.</summary>
    private const byte Image = 0x2C;

    /// <summary>The extension introducer.</summary>
    private const byte Extension = 0x21;

    /// <summary>The stream trailer.</summary>
    private const byte Trailer = 0x3B;

    /// <summary>The graphics control extension label.</summary>
    private const byte GraphicsControl = 0xF9;

    /// <summary>The first control block label, immediately above the graphic-rendering labels.</summary>
    private const byte FirstControlLabel = 0x80;

    /// <summary>The length of the graphics control payload.</summary>
    private const int ControlLength = 4;

    /// <summary>The three disposal bits in the Graphic Control Extension packed byte.</summary>
    private const int DisposalMask = 0x07;

    /// <summary>The position of those disposal bits.</summary>
    private const int DisposalShift = 2;

    /// <summary>The length of the image descriptor after its introducer.</summary>
    private const int DescriptorLength = 9;

    /// <summary>The offset of the width inside the image descriptor.</summary>
    private const int WidthOffset = sizeof(uint);

    /// <summary>The offset of the height inside the image descriptor.</summary>
    private const int HeightOffset = WidthOffset + sizeof(ushort);

    /// <summary>The bit identifying that the current descriptor has a colour table.</summary>
    private const byte HasColourTable = 0x80;

    /// <summary>The mask for the encoded colour table size exponent.</summary>
    private const byte ColourTableSizeMask = 0x07;

    /// <summary>The bytes after the most recently consumed block.</summary>
    private ReadOnlySpan<byte> _remaining;

    /// <summary>Initializes a new instance of the <see cref="GifBlocks"/> struct.</summary>
    /// <param name="data">The bytes after the logical screen descriptor.</param>
    internal GifBlocks(ReadOnlySpan<byte> data) => _remaining = data;

    /// <summary>Reads a single byte.</summary>
    /// <returns>The byte read.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal byte ReadByte() => Take(1)[0];

    /// <summary>Reads a length-prefixed sub-block.</summary>
    /// <returns>The payload, or an empty span at the terminator.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<byte> ReadSubBlock() => Take(ReadByte());

    /// <summary>Reads an optional RGB colour table.</summary>
    /// <param name="flags">The packed logical screen or image descriptor flags.</param>
    /// <returns>The table, or an empty span if absent.</returns>
    internal ReadOnlySpan<byte> ReadPalette(byte flags) =>
        (flags & HasColourTable) == 0 ? [] : Take(GifColours.EntryBytes << ((flags & ColourTableSizeMask) + 1));

    /// <summary>Finds the first table-based image, reading extensions that affect it.</summary>
    /// <param name="screen">The logical screen dimensions.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The descriptor of the first table-based image.</returns>
    /// <exception cref="InvalidDataException">The stream ends or is malformed before its first image.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal GifFrame ReadFirstFrame(ImageSize screen, CancellationToken cancellationToken) =>
        ReadFirstFrame(screen, GifFirstImageReadMode.Strict, cancellationToken);

    /// <summary>Finds the first image with the chosen import validation.</summary>
    /// <param name="screen">The logical screen dimensions.</param>
    /// <param name="mode">The image import rules.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The descriptor of the first table-based image.</returns>
    /// <exception cref="InvalidDataException">The stream ends or is malformed before its first image.</exception>
    internal GifFrame ReadFirstFrame(ImageSize screen, GifFirstImageReadMode mode, CancellationToken cancellationToken) =>
        TryReadFrame(screen, mode, cancellationToken, out var frame)
            ? frame
            : throw new InvalidDataException("No GIF table-based image precedes the stream trailer.");

    /// <summary>Reads the next image descriptor and the control extension that applies to it.</summary>
    /// <param name="screen">The logical screen dimensions.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <param name="frame">The next image descriptor, when present.</param>
    /// <returns>Whether an image descriptor precedes the trailer.</returns>
    /// <exception cref="InvalidDataException">A GIF block is malformed or truncated.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryReadFrame(ImageSize screen, CancellationToken cancellationToken, out GifFrame frame) =>
        TryReadFrame(screen, GifFirstImageReadMode.Strict, cancellationToken, out frame);

    /// <summary>Counts remaining images and checks their framing and the trailer.</summary>
    /// <param name="screen">The logical screen dimensions.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The remaining image count.</returns>
    internal int CountFrames(ImageSize screen, CancellationToken cancellationToken)
    {
        var count = 0;
        while (TryReadFrame(screen, cancellationToken, out var frame))
        {
            SkipFrameData(frame, cancellationToken);
            count++;
        }

        return count;
    }

    /// <summary>Skips the optional local colour table and the image data sub-blocks.</summary>
    /// <param name="frame">The descriptor of the image to skip.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    internal void SkipFrameData(scoped in GifFrame frame, CancellationToken cancellationToken)
    {
        _ = ReadPalette(frame.Flags);
        _ = GifLzw.ReadMinimumWidth(ref this);
        SkipSubBlocks(cancellationToken);
    }

    /// <summary>Skips the remaining length-prefixed payloads and the zero-length terminator.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    internal void SkipSubBlocks(CancellationToken cancellationToken)
    {
        while (!ReadSubBlock().IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Reads an image descriptor and extensions under the selected import rules.</summary>
    /// <param name="screen">The logical screen dimensions.</param>
    /// <param name="mode">The image import rules.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <param name="frame">The next image descriptor, when present.</param>
    /// <returns>Whether an image descriptor precedes the trailer.</returns>
    /// <exception cref="InvalidDataException">The block is malformed or truncated.</exception>
    private bool TryReadFrame(ImageSize screen, GifFirstImageReadMode mode, CancellationToken cancellationToken, out GifFrame frame)
    {
        var control = GifControl.None;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (ReadByte())
            {
                case Image:
                {
                    frame = ReadDescriptor(screen, control, mode);
                    return true;
                }

                case Extension:
                {
                    control = mode == GifFirstImageReadMode.Strict
                        ? ReadExtension(control, cancellationToken)
                        : ReadImportExtension(control, cancellationToken);
                    break;
                }

                case Trailer:
                {
                    frame = default;
                    return false;
                }

                default:
                {
                    throw new InvalidDataException("Invalid GIF block introducer.");
                }
            }
        }
    }

    /// <summary>Reads and validates an image rectangle.</summary>
    /// <param name="screen">The logical screen dimensions.</param>
    /// <param name="control">The control extension values for this image.</param>
    /// <param name="mode">The image import rules.</param>
    /// <returns>The validated rectangle and flags.</returns>
    /// <exception cref="InvalidDataException">The image rectangle is outside the logical screen or has zero area.</exception>
    private GifFrame ReadDescriptor(ImageSize screen, GifControl control, GifFirstImageReadMode mode)
    {
        var data = Take(DescriptorLength);
        var left = BinaryPrimitives.ReadUInt16LittleEndian(data);
        var top = BinaryPrimitives.ReadUInt16LittleEndian(data[sizeof(ushort)..]);
        var width = BinaryPrimitives.ReadUInt16LittleEndian(data[WidthOffset..]);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(data[HeightOffset..]);
        if (mode == GifFirstImageReadMode.Strict && (width == 0 || height == 0 || left + width > screen.Width || top + height > screen.Height))
        {
            throw new InvalidDataException("Invalid GIF image rectangle.");
        }

        return new(left, top, width, height, data[^1], control);
    }

    /// <summary>Retains the last transparency declaration before the imported image.</summary>
    /// <param name="control">The pending control fields.</param>
    /// <param name="cancellationToken">Cancels traversal of extension data.</param>
    /// <returns>The updated transparency information.</returns>
    private GifControl ReadImportExtension(GifControl control, CancellationToken cancellationToken)
    {
        var label = ReadByte();
        var data = ReadSubBlock();
        while (!data.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (label == GraphicsControl && data.Length >= ControlLength)
            {
                var transparentIndex = (data[0] & 1) == 0 ? -1 : data[ControlLength - 1];
                control = control with { TransparentIndex = transparentIndex };
            }

            data = ReadSubBlock();
        }

        return control;
    }

    /// <summary>Reads an extension and tracks the control fields for the next rendering block.</summary>
    /// <param name="control">The pending control fields.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The control fields still in scope after this extension.</returns>
    /// <exception cref="InvalidDataException">The extension does not have the required block framing.</exception>
    private GifControl ReadExtension(GifControl control, CancellationToken cancellationToken)
    {
        var label = ReadByte();
        if (label != GraphicsControl)
        {
            SkipSubBlocks(cancellationToken);

            // GIF89a §12, Blocks, Extensions and Scope: rendering blocks consume pending control fields.
            return label < FirstControlLabel && label != Trailer ? GifControl.None : control;
        }

        var data = ReadSubBlock();
        if (data.Length != ControlLength || ReadByte() != 0)
        {
            throw new InvalidDataException("Invalid GIF graphics control extension.");
        }

        var flags = data[0];
        return new((flags & 1) == 0 ? -1 : data[^1], BinaryPrimitives.ReadUInt16LittleEndian(data[1..]), (GifDisposal)((flags >> DisposalShift) & DisposalMask));
    }

    /// <summary>Consumes a checked number of bytes from the remaining data.</summary>
    /// <param name="length">The number of bytes.</param>
    /// <returns>The consumed bytes.</returns>
    /// <exception cref="InvalidDataException">The stream ends before the requested number of bytes.</exception>
    private ReadOnlySpan<byte> Take(int length)
    {
        if (_remaining.Length < length)
        {
            throw new InvalidDataException("Truncated GIF data block.");
        }

        var result = _remaining[..length];
        _remaining = _remaining[length..];
        return result;
    }
}
