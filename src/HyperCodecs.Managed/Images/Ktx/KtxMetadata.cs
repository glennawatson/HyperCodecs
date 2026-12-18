// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Ktx;

/// <summary>Reads the KTX 1 key/value fields and KTX 2 sections 3.11 and 5.2 through 5.4.</summary>
internal static class KtxMetadata
{
    /// <summary>The specified legacy axis bytes for this layout.</summary>
    private const int LegacyAxisBytes = 4;

    /// <summary>The specified depth axes for this layout.</summary>
    private const int DepthAxes = 3;

    /// <summary>The specified height axes for this layout.</summary>
    private const int HeightAxes = 2;

    /// <summary>Reads orientation and swizzle metadata and skips unknown entries.</summary>
    /// <param name="source">The bounded metadata section.</param>
    /// <param name="shape">The texture dimensions.</param>
    /// <param name="legacy">Whether the file uses KTX 1 syntax.</param>
    /// <param name="bigEndian">Whether key/value lengths are big-endian.</param>
    /// <param name="alphaMode">The association between color samples and opacity.</param>
    /// <param name="cancellationToken">Cancels metadata parsing.</param>
    /// <returns>The texture presentation transform.</returns>
    internal static KtxTransform Read(
        ReadOnlySpan<byte> source,
        KtxShape shape,
        bool legacy,
        bool bigEndian,
        KtxAlphaMode alphaMode,
        CancellationToken cancellationToken)
    {
        // KTX 1 without metadata uses the conventional OpenGL lower-left origin.
        var transform = new KtxTransform(false, legacy && shape.Height != 0, false, alphaMode, KtxTransform.RedGreenBlueAlpha);
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = KtxBounds.Index(ReadWord(KtxBounds.Slice(source, 0, sizeof(uint)), bigEndian));
            source = source[sizeof(uint)..];
            var entry = KtxBounds.Slice(source, 0, length);
            transform = ReadEntry(entry, shape, legacy, transform);
            var paddedLength = KtxBounds.Align(length, sizeof(uint));
            KtxBounds.ZeroPadding(source, length, paddedLength);
            source = source[paddedLength..];
        }

        return transform;
    }

    /// <summary>Reads a word in the file's byte order.</summary>
    /// <param name="source">At least four file bytes.</param>
    /// <param name="bigEndian">Whether the word is big-endian.</param>
    /// <returns>The unsigned value.</returns>
    internal static uint ReadWord(ReadOnlySpan<byte> source, bool bigEndian) =>
        bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(source) : BinaryPrimitives.ReadUInt32LittleEndian(source);

    /// <summary>Writes a single, four-byte-aligned key/value pair.</summary>
    /// <param name="destination">The zero-initialized pair and padding.</param>
    /// <param name="entry">The key and value, including their NUL terminators.</param>
    internal static void WriteEntry(Span<byte> destination, ReadOnlySpan<byte> entry)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(destination, (uint)entry.Length);
        entry.CopyTo(destination[sizeof(uint)..]);
    }

    /// <summary>Applies one metadata entry to the transform.</summary>
    /// <param name="entry">The bounded key and value.</param>
    /// <param name="shape">The texture shape.</param>
    /// <param name="legacy">Whether to accept KTX 1 metadata syntax.</param>
    /// <param name="transform">The transform before the entry.</param>
    /// <returns>The updated transform.</returns>
    /// <exception cref="InvalidDataException">The metadata key is missing or unterminated.</exception>
    private static KtxTransform ReadEntry(ReadOnlySpan<byte> entry, KtxShape shape, bool legacy, KtxTransform transform)
    {
        var separator = entry.IndexOf((byte)0);
        if (separator <= 0)
        {
            throw new InvalidDataException("A KTX metadata key is missing or not NUL terminated.");
        }

        var key = entry[..separator];
        var value = entry[(separator + 1)..];
        if (key.SequenceEqual("KTXorientation"u8))
        {
            var text = ReadString(value, legacy);
            var orientation = ReadOrientation(text, shape, legacy);
            return transform with { FlipX = orientation.FlipX, FlipY = orientation.FlipY, FlipZ = orientation.FlipZ };
        }

        return !legacy && key.SequenceEqual("KTXswizzle"u8) ? transform with { Swizzle = ReadSwizzle(ReadString(value, false)) } : transform;
    }

    /// <summary>Reads the text of a registered metadata value.</summary>
    /// <param name="value">The stored value.</param>
    /// <param name="legacy">Whether the terminator is optional.</param>
    /// <returns>The unterminated text.</returns>
    /// <exception cref="InvalidDataException">A KTX 2 string lacks its null terminator.</exception>
    private static ReadOnlySpan<byte> ReadString(ReadOnlySpan<byte> value, bool legacy)
    {
        if (!value.IsEmpty && value[^1] == 0)
        {
            return value[..^1];
        }

        return legacy ? value : throw new InvalidDataException("A KTX metadata string is not NUL terminated.");
    }

    /// <summary>Parses the KTX 1 or KTX 2 form of KTXorientation.</summary>
    /// <param name="value">The unterminated orientation string.</param>
    /// <param name="shape">The texture shape.</param>
    /// <param name="legacy">Whether axis names and separators are present.</param>
    /// <returns>The three logical direction reversals.</returns>
    /// <exception cref="InvalidDataException">The orientation does not give a valid direction for each axis.</exception>
    private static KtxTransform ReadOrientation(ReadOnlySpan<byte> value, KtxShape shape, bool legacy)
    {
        var axes = shape.Height != 0 ? HeightAxes : 1;
        axes = shape.Depth != 0 ? DepthAxes : axes;
        Span<byte> directions = stackalloc byte[DepthAxes];
        if (legacy)
        {
            ReadLegacyAxes(value, directions[..axes]);
        }
        else
        {
            if (value.Length != axes)
            {
                throw new InvalidDataException("KTX orientation must specify one direction per texture axis.");
            }

            value.CopyTo(directions);
        }

        var flipX = IsReversed(directions[0], (byte)'r', (byte)'l');
        var flipY = axes >= HeightAxes && IsReversed(directions[1], (byte)'d', (byte)'u');
        var flipZ = axes == DepthAxes && IsReversed(directions[HeightAxes], (byte)'i', (byte)'o');
        return new(flipX, flipY, flipZ, KtxAlphaMode.Straight, KtxTransform.RedGreenBlueAlpha);
    }

    /// <summary>Reads the named, comma-separated KTX 1 axes.</summary>
    /// <param name="value">The orientation string.</param>
    /// <param name="directions">The output direction bytes, one per texture axis.</param>
    /// <exception cref="InvalidDataException">The KTX 1 orientation is not an ordered list of axis assignments.</exception>
    private static void ReadLegacyAxes(ReadOnlySpan<byte> value, Span<byte> directions)
    {
        if (value.Length != (LegacyAxisBytes * directions.Length) - 1)
        {
            throw new InvalidDataException("KTX orientation must specify one direction per texture axis.");
        }

        var names = "STR"u8;
        for (var axis = 0; axis < directions.Length; axis++)
        {
            var index = axis * LegacyAxisBytes;
            if (value[index] != names[axis] || value[index + 1] != (byte)'=' || (axis != 0 && value[index - 1] != (byte)','))
            {
                throw new InvalidDataException("Invalid KTX 1 orientation syntax.");
            }

            directions[axis] = value[index + sizeof(ushort)];
        }
    }

    /// <summary>Validates a stored axis direction.</summary>
    /// <param name="direction">The metadata byte.</param>
    /// <param name="forward">The forward direction.</param>
    /// <param name="reverse">The reverse direction.</param>
    /// <returns>Whether the axis needs reversing.</returns>
    /// <exception cref="InvalidDataException">The direction is not valid for this axis.</exception>
    private static bool IsReversed(byte direction, byte forward, byte reverse)
    {
        if (direction != forward && direction != reverse)
        {
            throw new InvalidDataException("Invalid KTX orientation direction.");
        }

        return direction == reverse;
    }

    /// <summary>Validates and packs the four KTXswizzle selectors.</summary>
    /// <param name="value">The unterminated swizzle string.</param>
    /// <returns>The selectors, packed red first.</returns>
    /// <exception cref="InvalidDataException">The value does not give four valid swizzle selectors.</exception>
    private static uint ReadSwizzle(ReadOnlySpan<byte> value)
    {
        if (value.Length != sizeof(uint))
        {
            throw new InvalidDataException("KTXswizzle must have exactly four selectors.");
        }

        foreach (var selector in value)
        {
            if (!"rgba01"u8.Contains(selector))
            {
                throw new InvalidDataException("Invalid KTXswizzle selector.");
            }
        }

        return BinaryPrimitives.ReadUInt32LittleEndian(value);
    }
}
