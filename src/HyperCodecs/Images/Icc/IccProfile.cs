// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Diagnostics;

namespace HyperCodecs.Images.Icc;

/// <summary>Exposes the header and tag data of an ICC.1 profile without copying its bytes.</summary>
[DebuggerDisplay("ICC v{Header.MajorVersion}, {TagCount} tags")]
public readonly ref struct IccProfile
{
    /// <summary>The offset of the major profile version.</summary>
    private const int VersionOffset = 8;

    /// <summary>The offset of the device class signature.</summary>
    private const int DeviceClassOffset = 12;

    /// <summary>The offset of the device color space signature.</summary>
    private const int ColorSpaceOffset = 16;

    /// <summary>The offset of the profile connection space signature.</summary>
    private const int ProfileConnectionSpaceOffset = 20;

    /// <summary>The offset of the file signature.</summary>
    private const int SignatureOffset = 36;

    /// <summary>The ICC v2 profile major version.</summary>
    private const int LegacyVersion = 2;

    /// <summary>The ICC v4 profile major version.</summary>
    private const int CurrentVersion = 4;

    /// <summary>The declared region of the caller's profile data.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>Initializes a new instance of the <see cref="IccProfile"/> struct from a validated tag directory.</summary>
    /// <param name="source">The declared region of the profile data.</param>
    /// <param name="header">The parsed profile header.</param>
    /// <param name="tagCount">The number of tag directory entries.</param>
    private IccProfile(ReadOnlySpan<byte> source, IccProfileHeader header, int tagCount)
    {
        _source = source;
        Header = header;
        TagCount = tagCount;
    }

    /// <summary>Gets the profile's device and connection space identifiers.</summary>
    public IccProfileHeader Header { get; }

    /// <summary>Gets the number of entries in the profile's tag directory.</summary>
    public int TagCount { get; }

    /// <summary>Reads the ICC v2 or v4 header and validates the bounds of each tag.</summary>
    /// <param name="source">The profile data, which must not change while the profile is in use.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The parsed profile, borrowing the supplied bytes.</returns>
    /// <exception cref="InvalidDataException">The header or tag directory is malformed.</exception>
    /// <exception cref="NotSupportedException">The major profile version is not supported.</exception>
    public static IccProfile Read(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var header = ReadHeader(source);
        var profile = source[..header.Length];
        var tagCount = IccTagTable.Validate(profile, header.MajorVersion == LegacyVersion, cancellationToken);
        return new(profile, header, tagCount);
    }

    /// <summary>Returns the four-character signature at a position in the tag directory.</summary>
    /// <param name="index">The zero-based directory index.</param>
    /// <returns>The signature as a big-endian integer.</returns>
    public uint GetTagSignature(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, TagCount);
        return IccTagTable.ReadEntry(_source, index).Signature;
    }

    /// <summary>Returns the entire tag element, including its type signature.</summary>
    /// <param name="signature">The four-character tag signature as a big-endian integer.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The tag data, or an empty span when the signature is absent.</returns>
    public ReadOnlySpan<byte> GetTag(uint signature, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        for (var index = 0; index < TagCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var tag = IccTagTable.ReadEntry(_source, index);
            if (tag.Signature != signature)
            {
                continue;
            }

            IccTagTable.ValidateRange(tag, _source.Length, TagCount);
            return _source.Slice((int)tag.Offset, (int)tag.Length);
        }

        return [];
    }

    /// <summary>Checks the profile signature and length and reads the fields needed by consumers.</summary>
    /// <param name="source">The supplied profile bytes.</param>
    /// <returns>The supported ICC header fields.</returns>
    /// <exception cref="InvalidDataException">The profile signature or declared length is invalid.</exception>
    /// <exception cref="NotSupportedException">The major profile version is not supported.</exception>
    private static IccProfileHeader ReadHeader(ReadOnlySpan<byte> source)
    {
        if (source.Length < IccTagTable.EntriesOffset || !source.Slice(SignatureOffset, sizeof(uint)).SequenceEqual("acsp"u8))
        {
            throw new InvalidDataException("The ICC profile header is missing or truncated.");
        }

        var length = BinaryPrimitives.ReadUInt32BigEndian(source);
        if (length < IccTagTable.EntriesOffset || length > source.Length)
        {
            throw new InvalidDataException("The declared ICC profile size is outside the supplied data.");
        }

        var version = source[VersionOffset];
        if (version is not (LegacyVersion or CurrentVersion))
        {
            throw new NotSupportedException("Only ICC v2 and v4 profiles are supported.");
        }

        return new(
            (int)length,
            version,
            BinaryPrimitives.ReadUInt32BigEndian(source[DeviceClassOffset..]),
            BinaryPrimitives.ReadUInt32BigEndian(source[ColorSpaceOffset..]),
            BinaryPrimitives.ReadUInt32BigEndian(source[ProfileConnectionSpaceOffset..]));
    }
}
