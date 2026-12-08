// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.JpegXt;

/// <summary>The recognized JPEG XT boxes for one JPEG codestream.</summary>
internal sealed class JpegXtExtensions
{
    /// <summary>The fixed number of bytes preceding the compatibility brands.</summary>
    private const int BrandPrefixBytes = sizeof(uint) + sizeof(uint);

    /// <summary>The major JPEG XT file type brand.</summary>
    private const uint MajorBrand = 0x6A707874;

    /// <summary>The Part 7 Profile D compatibility brand.</summary>
    private const uint HighDynamicRangeProfileDBrand = 0x78727266;

    /// <summary>The Part 9 base alpha compatibility brand.</summary>
    private const uint BaseAlphaBrand = 0x61636270;

    /// <summary>The Part 6 integer-range compatibility brand.</summary>
    private const uint IntegerRangeBrand = 0x69726670;

    /// <summary>The boxes indexed by type and instance.</summary>
    private readonly Dictionary<JpegXtBoxKey, JpegXtBox> _boxes = [];

    /// <summary>Gets a value indicating whether the file uses Part 7 Profile D.</summary>
    internal bool HasHighDynamicRangeProfileD { get; private set; }

    /// <summary>Gets a value indicating whether the file declares Part 9 base alpha.</summary>
    internal bool HasBaseAlpha { get; private set; }

    /// <summary>Gets or sets a value indicating whether an older JPEG-HDR marker is present.</summary>
    internal bool HasLegacyHighDynamicRange { get; set; }

    /// <summary>Gets a value indicating whether an unsupported profile was declared.</summary>
    internal bool HasUnsupportedProfile { get; private set; }

    /// <summary>Adds a fragment under its logical box identifier.</summary>
    /// <param name="key">The box type and instance.</param>
    /// <param name="packet">The fragment to add.</param>
    internal void Add(JpegXtBoxKey key, in JpegXtPacket packet)
    {
        if (_boxes.TryGetValue(key, out var box))
        {
            box.Append(packet);
        }
        else
        {
            _boxes.Add(key, new(packet));
        }
    }

    /// <summary>Checks all fragment sequences and reads the file type.</summary>
    /// <param name="cancellationToken">Cancels validation between boxes.</param>
    internal void Complete(CancellationToken cancellationToken)
    {
        foreach (var box in _boxes.Values)
        {
            cancellationToken.ThrowIfCancellationRequested();
            box.Complete();
        }

        var fileType = GetSingle(JpegXtBoxType.FileType, cancellationToken);
        if (!fileType.IsEmpty || Contains(JpegXtBoxType.FileType))
        {
            ReadFileType(fileType.Span, cancellationToken);
        }
    }

    /// <summary>Reads a box whose type can occur at most once.</summary>
    /// <param name="type">The box type to retrieve.</param>
    /// <param name="cancellationToken">Cancels joining split fragments.</param>
    /// <returns>The box data, or empty memory when it is not present.</returns>
    /// <exception cref="InvalidDataException">The box type occurs more than once.</exception>
    internal ReadOnlyMemory<byte> GetSingle(JpegXtBoxType type, CancellationToken cancellationToken)
    {
        JpegXtBox? result = null;
        foreach (var (key, box) in _boxes)
        {
            if (key.Type != type)
            {
                continue;
            }

            if (result is not null)
            {
                throw new InvalidDataException("Repeated JPEG XT box type.");
            }

            result = box;
        }

        return result?.GetPayload(cancellationToken) ?? default;
    }

    /// <summary>Tests whether a type is present without joining its payload.</summary>
    /// <param name="type">The box type.</param>
    /// <returns>Whether the file contains the box.</returns>
    internal bool Contains(JpegXtBoxType type)
    {
        foreach (var key in _boxes.Keys)
        {
            if (key.Type == type)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Fills the fixed map of TONE box destinations for high dynamic range lookup.</summary>
    /// <param name="tables">The receiving table map.</param>
    /// <param name="cancellationToken">Cancels fragment joining.</param>
    /// <exception cref="InvalidDataException">A tone table is missing or repeated.</exception>
    internal void ReadToneTables(Span<ReadOnlyMemory<byte>> tables, CancellationToken cancellationToken)
    {
        const int IndexShift = 4;
        foreach (var (key, box) in _boxes)
        {
            if (key.Type != JpegXtBoxType.Tone)
            {
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var payload = box.GetPayload(cancellationToken);
            if (payload.IsEmpty)
            {
                throw new InvalidDataException("Missing JPEG XT tone table.");
            }

            var index = payload.Span[0] >> IndexShift;
            if (!tables[index].IsEmpty)
            {
                throw new InvalidDataException("Repeated JPEG XT tone table destination.");
            }

            tables[index] = payload;
        }
    }

    /// <summary>Reads the main brand and declared profiles.</summary>
    /// <param name="bytes">The file type box payload.</param>
    /// <param name="cancellationToken">Cancels profile parsing.</param>
    /// <exception cref="InvalidDataException">The file type box length is invalid.</exception>
    private void ReadFileType(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        if (bytes.Length < BrandPrefixBytes || bytes.Length % sizeof(uint) != 0)
        {
            throw new InvalidDataException("Invalid JPEG XT file type length.");
        }

        if (BinaryPrimitives.ReadUInt32BigEndian(bytes) != MajorBrand)
        {
            HasUnsupportedProfile = true;
            return;
        }

        for (var offset = BrandPrefixBytes; offset < bytes.Length; offset += sizeof(uint))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var brand = BinaryPrimitives.ReadUInt32BigEndian(bytes[offset..]);
            HasHighDynamicRangeProfileD |= brand == HighDynamicRangeProfileDBrand;
            HasBaseAlpha |= brand == BaseAlphaBrand;
            HasUnsupportedProfile |= brand is not (MajorBrand or HighDynamicRangeProfileDBrand or BaseAlphaBrand or IntegerRangeBrand);
        }
    }
}
