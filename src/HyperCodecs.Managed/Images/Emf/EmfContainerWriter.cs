// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Emf;

/// <summary>Writes the original EMF control records surrounding the drawing commands.</summary>
internal static class EmfContainerWriter
{
    /// <summary>The recording resolution in pixels per inch.</summary>
    internal const int ReferenceDotsPerInch = 100;

    /// <summary>The original EMR_HEADER and palette-free EMR_EOF lengths together.</summary>
    internal const int EnvelopeByteCount = HeaderByteCount + EndByteCount;

    /// <summary>The longest side whose physical frame fits a signed DWORD at the recording resolution.</summary>
    internal const int MaximumFrameDimension = (int)(((long)int.MaxValue * ReferenceDotsPerInch) / HundredthsOfMillimetrePerInch);

    /// <summary>The size of the original EMR_HEADER record.</summary>
    private const int HeaderByteCount = 88;

    /// <summary>The size of EMR_EOF without palette entries.</summary>
    private const int EndByteCount = 20;

    /// <summary>The next DWORD after the empty palette, containing SizeLast.</summary>
    private const int EndPaletteOffset = EndByteCount - sizeof(uint);

    /// <summary>The ENHMETA_SIGNATURE identifier.</summary>
    private const uint Signature = 0x464D4520;

    /// <summary>The interoperability version of an original EMF header.</summary>
    private const uint Version = 0x00010000;

    /// <summary>The pixel count on each side of the reference device.</summary>
    private const int ReferencePixels = 1_000;

    /// <summary>The physical side length of the reference device at 100 dots per inch.</summary>
    private const int ReferenceMillimetres = 254;

    /// <summary>The number of 0.01 mm frame units in an inch.</summary>
    private const int HundredthsOfMillimetrePerInch = 2_540;

    /// <summary>Writes the original EMR_HEADER record from MS-EMF section 2.3.4.2.1.</summary>
    /// <param name="size">The positive raster dimensions within the physical frame limit.</param>
    /// <param name="fileBytes">The total byte count including the header and EOF.</param>
    /// <param name="recordCount">The total record count including the header and EOF.</param>
    /// <param name="destination">The receiver of the header bytes.</param>
    internal static void WriteHeader(ImageSize size, uint fileBytes, uint recordCount, IBufferWriter<byte> destination)
    {
        ReadOnlySpan<uint> fields =
        [
            (uint)EmfCommand.Header, HeaderByteCount,
            0, 0, (uint)(size.Width - 1), (uint)(size.Height - 1), // Bounds are inclusive.
            0, 0, FrameEdge(size.Width), FrameEdge(size.Height), // Frame in 0.01 mm.
            Signature, Version, fileBytes, recordCount,
            1, // Slot zero is reserved; the drawing records allocate no EMF handles.
            0, 0, 0, // No description or palette.
            ReferencePixels, ReferencePixels, ReferenceMillimetres, ReferenceMillimetres,
        ];
        WriteWords(fields, destination);
    }

    /// <summary>Writes the palette-free EMR_EOF record from MS-EMF section 2.3.4.1.</summary>
    /// <param name="destination">The receiver of the final record.</param>
    internal static void WriteEnd(IBufferWriter<byte> destination)
    {
        ReadOnlySpan<uint> fields = [(uint)EmfCommand.End, EndByteCount, 0, EndPaletteOffset, EndByteCount];
        WriteWords(fields, destination);
    }

    /// <summary>Appends DWORD fields to a writer in little-endian wire order.</summary>
    /// <param name="fields">The fields in record order.</param>
    /// <param name="destination">The receiver of the record bytes.</param>
    internal static void WriteWords(ReadOnlySpan<uint> fields, IBufferWriter<byte> destination)
    {
        var length = fields.Length * sizeof(uint);
        var bytes = destination.GetSpan(length)[..length];
        for (var index = 0; index < fields.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes[(index * sizeof(uint))..], fields[index]);
        }

        destination.Advance(length);
    }

    /// <summary>Rounds an outer pixel edge up to a frame coordinate in 0.01 mm units.</summary>
    /// <param name="pixelCount">The positive image extent in pixels.</param>
    /// <returns>The reference-device frame coordinate.</returns>
    private static uint FrameEdge(int pixelCount) =>
        (uint)((((long)pixelCount * HundredthsOfMillimetrePerInch) + ReferenceDotsPerInch - 1) / ReferenceDotsPerInch);
}
