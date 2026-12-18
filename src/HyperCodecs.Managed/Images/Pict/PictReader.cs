// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Pict;

/// <summary>Reads bounded, big-endian QuickDraw fields.</summary>
internal ref struct PictReader
{
    /// <summary>The shift from a QuickDraw color word to one RGBA component.</summary>
    private const int ByteBits = 8;

    /// <summary>The region size when its bounds fully describe its coverage.</summary>
    private const int ClipRectangleSize = 10;

    /// <summary>The input for this record or picture.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The next unread offset in the input.</summary>
    private int _position;

    /// <summary>Initializes a new instance of the <see cref="PictReader"/> struct.</summary>
    /// <param name="source">The bounded input.</param>
    internal PictReader(ReadOnlySpan<byte> source) => _source = source;

    /// <summary>Advances by a byte count after checking the remaining input.</summary>
    /// <param name="count">The number of bytes to consume.</param>
    /// <returns>The consumed bytes.</returns>
    /// <exception cref="InvalidDataException">The byte count exceeds the remaining input.</exception>
    internal ReadOnlySpan<byte> Read(int count)
    {
        if ((uint)count > (uint)(_source.Length - _position))
        {
            throw new InvalidDataException("A PICT record extends past the picture data.");
        }

        var bytes = _source.Slice(_position, count);
        _position += count;
        return bytes;
    }

    /// <summary>Consumes an uninterpreted record.</summary>
    /// <param name="count">The payload length in bytes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Skip(int count) => _ = Read(count);

    /// <summary>Consumes an uninterpreted record prefixed with a 32-bit length.</summary>
    /// <exception cref="InvalidDataException">The payload exceeds the supported or available byte count.</exception>
    internal void SkipLongRecord()
    {
        var length = ReadLong();
        if (length > int.MaxValue)
        {
            throw new InvalidDataException("A PICT record is too large.");
        }

        Skip((int)length);
    }

    /// <summary>Reads one unsigned picture byte.</summary>
    /// <returns>The next byte.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal byte ReadByte() => Read(1)[0];

    /// <summary>Reads a big-endian QuickDraw word.</summary>
    /// <returns>The word as an unsigned integer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ushort ReadWord() => BinaryPrimitives.ReadUInt16BigEndian(Read(sizeof(ushort)));

    /// <summary>Reads a big-endian QuickDraw long.</summary>
    /// <returns>The long as an unsigned integer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal uint ReadLong() => BinaryPrimitives.ReadUInt32BigEndian(Read(sizeof(uint)));

    /// <summary>Reads the eight bytes of a monochrome pattern.</summary>
    /// <returns>The pattern, starting at its most significant bit.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ulong ReadPattern() => BinaryPrimitives.ReadUInt64BigEndian(Read(sizeof(ulong)));

    /// <summary>Reads the next operation code at the alignment required by its version.</summary>
    /// <param name="wordAligned">Whether the picture uses version 2 operation codes.</param>
    /// <returns>The operation code value.</returns>
    internal ushort ReadOperationCode(bool wordAligned)
    {
        if (!wordAligned)
        {
            return ReadByte();
        }

        Skip(_position & 1);
        return ReadWord();
    }

    /// <summary>Reads a rectangle with signed coordinates.</summary>
    /// <returns>The four QuickDraw edges.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal PictRectangle ReadRectangle() => new((short)ReadWord(), (short)ReadWord(), (short)ReadWord(), (short)ReadWord());

    /// <summary>Reads a point in QuickDraw's vertical, horizontal order.</summary>
    /// <returns>The signed coordinates.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal PictPoint ReadPoint() => new((short)ReadWord(), (short)ReadWord());

    /// <summary>Reads a region stored without a nonrectangular run list.</summary>
    /// <returns>The full rectangle covered by the region.</returns>
    /// <exception cref="InvalidDataException">The region length is invalid.</exception>
    /// <exception cref="NotSupportedException">The region contains nonrectangular runs.</exception>
    internal PictRectangle ReadRectangleRegion()
    {
        var size = ReadWord();
        if (size < ClipRectangleSize || (size & 1) != 0)
        {
            throw new InvalidDataException("Invalid PICT region length.");
        }

        var bounds = ReadRectangle();
        if (size != ClipRectangleSize)
        {
            Skip(size - ClipRectangleSize);
            throw new NotSupportedException("Nonrectangular PICT regions are not supported.");
        }

        return bounds;
    }

    /// <summary>Reduces three QuickDraw color words to opaque RGB.</summary>
    /// <returns>The color as a packed RGBA word.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal uint ReadRedGreenBlue() => PictColor.Pack((byte)(ReadWord() >> ByteBits), (byte)(ReadWord() >> ByteBits), (byte)(ReadWord() >> ByteBits));
}
