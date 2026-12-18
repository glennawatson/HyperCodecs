// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.JpegLs;

/// <summary>Identifies the frame components in output channel order.</summary>
/// <param name="Size">The image dimensions.</param>
/// <param name="Precision">The number of bits in a sample.</param>
/// <param name="Count">The number of frame components.</param>
/// <param name="ComponentIdentifiers">The packed component IDs, least significant byte first.</param>
internal readonly record struct JpegLsFrame(ImageSize Size, int Precision, int Count, uint ComponentIdentifiers)
{
    /// <summary>The maximum number of supported colour components.</summary>
    internal const int RedGreenBlueComponents = 3;

    /// <summary>The number of bits occupied by a component identifier.</summary>
    private const int IdentifierBits = 8;

    /// <summary>The height field offset in the frame payload.</summary>
    private const int HeightOffset = 1;

    /// <summary>The width field offset in the frame payload.</summary>
    private const int WidthOffset = HeightOffset + sizeof(ushort);

    /// <summary>The component count field offset in the frame payload.</summary>
    private const int CountOffset = WidthOffset + sizeof(ushort);

    /// <summary>The leading fields of the frame payload.</summary>
    private const int HeaderBytes = CountOffset + 1;

    /// <summary>The bytes occupied by each component descriptor.</summary>
    private const int ComponentBytes = 3;

    /// <summary>The sampling byte for an unsubsampled component.</summary>
    private const byte UnitSampling = 0x11;

    /// <summary>The minimum frame sample precision.</summary>
    private const int MinimumPrecision = 2;

    /// <summary>The maximum frame sample precision.</summary>
    private const int MaximumPrecision = 16;

    /// <summary>Reads the SOF55 payload.</summary>
    /// <param name="payload">The segment without marker and length.</param>
    /// <returns>The frame metadata.</returns>
    /// <exception cref="InvalidDataException">The frame header is malformed.</exception>
    internal static JpegLsFrame Read(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < HeaderBytes)
        {
            throw new InvalidDataException("The JPEG-LS frame header is truncated.");
        }

        var count = payload[CountOffset];
        var precision = payload[0];
        if (count == 0 || payload.Length != HeaderBytes + (count * ComponentBytes)
            || precision is < MinimumPrecision or > MaximumPrecision)
        {
            throw new InvalidDataException("The JPEG-LS frame header is invalid.");
        }

        var size = new ImageSize(
            BinaryPrimitives.ReadUInt16BigEndian(payload[WidthOffset..]),
            BinaryPrimitives.ReadUInt16BigEndian(payload[HeightOffset..]));
        return new(size, precision, count, ReadComponents(payload[HeaderBytes..], count));
    }

    /// <summary>Finds the output channel of a scan component.</summary>
    /// <param name="identifier">The component selector.</param>
    /// <returns>The zero-based frame component index.</returns>
    /// <exception cref="InvalidDataException">The scan uses an unknown component.</exception>
    internal int FindComponent(byte identifier)
    {
        for (var component = 0; component < Count; component++)
        {
            if ((byte)(ComponentIdentifiers >> (component * IdentifierBits)) == identifier)
            {
                return component;
            }
        }

        throw new InvalidDataException("A JPEG-LS scan names an unknown component.");
    }

    /// <summary>Checks that the components fit the package's grey or RGB output.</summary>
    /// <param name="payload">The frame component descriptors.</param>
    /// <param name="count">The frame component count.</param>
    /// <returns>The component selectors in frame order.</returns>
    /// <exception cref="NotSupportedException">The frame has subsampled components or a different number of colour channels.</exception>
    /// <exception cref="InvalidDataException">The frame has invalid or duplicate component descriptors.</exception>
    private static uint ReadComponents(ReadOnlySpan<byte> payload, int count)
    {
        if (count is not (1 or RedGreenBlueComponents))
        {
            throw new NotSupportedException("JPEG-LS output requires one grey or three RGB components.");
        }

        uint identifiers = 0;
        for (var component = 0; component < count; component++)
        {
            var entry = payload[(component * ComponentBytes)..];
            if (entry[1] != UnitSampling)
            {
                throw new NotSupportedException("Subsampled JPEG-LS components are not supported.");
            }

            if (entry[ComponentBytes - 1] != 0 || HasComponent(identifiers, component, entry[0]))
            {
                throw new InvalidDataException("A JPEG-LS frame component is invalid or duplicated.");
            }

            identifiers |= (uint)entry[0] << (component * IdentifierBits);
        }

        return identifiers;
    }

    /// <summary>Tests whether a previous descriptor claimed a component selector.</summary>
    /// <param name="identifiers">The packed selectors.</param>
    /// <param name="count">The number of selectors in use.</param>
    /// <param name="identifier">The selector to find.</param>
    /// <returns>Whether the selector is in use.</returns>
    private static bool HasComponent(uint identifiers, int count, byte identifier)
    {
        for (var index = 0; index < count; index++)
        {
            if ((byte)(identifiers >> (index * IdentifierBits)) == identifier)
            {
                return true;
            }
        }

        return false;
    }
}
