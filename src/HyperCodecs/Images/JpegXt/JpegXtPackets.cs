// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.JpegXt;

/// <summary>Reads the APP11 packet fields defined in ISO/IEC 18477-3 Annex A.</summary>
internal static class JpegXtPackets
{
    /// <summary>The position of the box instance number.</summary>
    private const int InstanceOffset = sizeof(ushort);

    /// <summary>The position of the fragment sequence number.</summary>
    private const int SequenceOffset = InstanceOffset + sizeof(ushort);

    /// <summary>The position of the logical box length.</summary>
    private const int LengthOffset = SequenceOffset + sizeof(uint);

    /// <summary>The position of the logical box type.</summary>
    private const int TypeOffset = LengthOffset + sizeof(uint);

    /// <summary>The byte length of the fixed APP11 box header.</summary>
    private const int HeaderBytes = TypeOffset + sizeof(uint);

    /// <summary>Adds a recognized JPEG XT fragment to the collection.</summary>
    /// <param name="segment">The APP11 payload beginning with the JPEG common identifier.</param>
    /// <param name="sourceLength">The total length of the JPEG codestream.</param>
    /// <param name="extensions">The extensions collected so far.</param>
    /// <exception cref="InvalidDataException">The packet header is truncated or has a reserved identifier.</exception>
    internal static void Read(ReadOnlyMemory<byte> segment, int sourceLength, ref JpegXtExtensions? extensions)
    {
        var bytes = segment.Span;
        if (bytes.Length < HeaderBytes)
        {
            throw new InvalidDataException("Truncated JPEG APP11 box header.");
        }

        var type = (JpegXtBoxType)BinaryPrimitives.ReadUInt32BigEndian(bytes[TypeOffset..]);
        if (!IsImageBox(type))
        {
            return;
        }

        var instance = BinaryPrimitives.ReadUInt16BigEndian(bytes[InstanceOffset..]);
        var sequence = BinaryPrimitives.ReadUInt32BigEndian(bytes[SequenceOffset..]);
        if (instance == 0 || sequence == 0)
        {
            throw new InvalidDataException("Invalid JPEG XT packet identifier.");
        }

        (extensions ??= new()).Add(new(type, instance), ReadPacket(segment, sequence, sourceLength));
    }

    /// <summary>Reads a packet's length fields and bounds its payload by the available source.</summary>
    /// <param name="segment">The APP11 payload.</param>
    /// <param name="sequence">The validated packet sequence number.</param>
    /// <param name="sourceLength">The total length of the JPEG codestream.</param>
    /// <returns>The validated packet.</returns>
    /// <exception cref="InvalidDataException">A length field is truncated or invalid.</exception>
    private static JpegXtPacket ReadPacket(ReadOnlyMemory<byte> segment, uint sequence, int sourceLength)
    {
        var bytes = segment.Span;
        var length = BinaryPrimitives.ReadUInt32BigEndian(bytes[LengthOffset..]);
        var usesExtendedLength = length == 1;
        var headerLength = usesExtendedLength ? HeaderBytes + sizeof(ulong) : HeaderBytes;
        if (bytes.Length < headerLength)
        {
            throw new InvalidDataException("Invalid JPEG XT packet header.");
        }

        var boxLength = usesExtendedLength ? BinaryPrimitives.ReadUInt64BigEndian(bytes[HeaderBytes..]) : length;
        var overhead = (ulong)(headerLength - LengthOffset);
        var payload = segment[headerLength..];
        if (boxLength < overhead || boxLength - overhead > (uint)sourceLength || (ulong)payload.Length > boxLength - overhead)
        {
            throw new InvalidDataException("Invalid JPEG XT box length.");
        }

        return new(sequence, (int)(boxLength - overhead), usesExtendedLength, payload);
    }

    /// <summary>Tests whether a box affects JPEG XT image or profile decoding.</summary>
    /// <param name="type">The four-byte box type.</param>
    /// <returns>Whether to collect the payload.</returns>
    private static bool IsImageBox(JpegXtBoxType type) => IsConfigurationBox(type) || IsCodestreamBox(type);

    /// <summary>Tests for the file type, merging parameters, and point transforms.</summary>
    /// <param name="type">The four-byte box type.</param>
    /// <returns>Whether the box contains configuration for decoding.</returns>
    private static bool IsConfigurationBox(JpegXtBoxType type) => type is JpegXtBoxType.FileType or JpegXtBoxType.ColorSpecification
        or JpegXtBoxType.AlphaSpecification or JpegXtBoxType.Tone or JpegXtBoxType.Curve;

    /// <summary>Tests for alpha, residual, and refinement codestream data.</summary>
    /// <param name="type">The four-byte box type.</param>
    /// <returns>Whether the box contains coded image data.</returns>
    private static bool IsCodestreamBox(JpegXtBoxType type) => type is JpegXtBoxType.Alpha or JpegXtBoxType.Residual
        or JpegXtBoxType.Refinement or JpegXtBoxType.ResidualRefinement or JpegXtBoxType.AlphaResidual
        or JpegXtBoxType.AlphaRefinement or JpegXtBoxType.AlphaResidualRefinement;
}
