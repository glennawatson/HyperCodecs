// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Icc;

/// <summary>Serializes ICC v2.2 red-green-blue matrix profiles with a separate tone curve for each channel.</summary>
public static class IccProfileEncoder
{
    /// <summary>The tag count of an ICC v2 red-green-blue display matrix profile.</summary>
    private const int TagCount = 9;

    /// <summary>The three matrix columns and the media white point.</summary>
    private const int XyzTagCount = 4;

    /// <summary>The complete size of an XYZ tag.</summary>
    private const int XyzTagBytes = IccProfileTagWriter.ElementHeaderBytes + IccProfileWriteElements.XyzBytes;

    /// <summary>The header, directory and four fixed-size XYZ tags.</summary>
    private const int FixedProfileBytes = IccTagTable.EntriesOffset + (TagCount * IccTagTable.EntryBytes) + (XyzTagCount * XyzTagBytes);

    /// <summary>The version field and start of the contiguous device signatures.</summary>
    private const int VersionOffset = 8;

    /// <summary>The device class signature immediately follows the version field.</summary>
    private const int DeviceClassOffset = VersionOffset + sizeof(uint);

    /// <summary>The date and time after the device and connection space signatures.</summary>
    private const int DateOffset = 24;

    /// <summary>The year, month, day, hour, minute and second words.</summary>
    private const int DateBytes = 6 * sizeof(ushort);

    /// <summary>The magic signature after the creation time.</summary>
    private const int SignatureOffset = DateOffset + DateBytes;

    /// <summary>The offset of the default rendering intent.</summary>
    private const int IntentOffset = 64;

    /// <summary>The offset of the fixed D50 connection space illuminant.</summary>
    private const int IlluminantOffset = IntentOffset + sizeof(uint);

    /// <summary>The default relative colorimetric intent.</summary>
    private const uint RelativeColorimetric = 1;

    /// <summary>The 2.2.0 version field from ICC.1:1998-09 §6.1.3.</summary>
    private const uint Version = 0x02200000;

    /// <summary>The D50 illuminant from ICC.1:1998-09 Annex A.1.</summary>
    private static readonly IccXyz D50 = new(0.9642, 1, 0.8249);

    /// <summary>Calculates the serialized byte count from the metadata and curve lengths.</summary>
    /// <param name="profile">The display profile. This method does not validate text or curve contents.</param>
    /// <param name="cancellationToken">Cancels length calculation.</param>
    /// <returns>The length including tag padding.</returns>
    /// <exception cref="ArgumentException">The description is empty or the profile would not fit in a single buffer.</exception>
    public static int GetEncodedSize(IccRedGreenBlueDisplayProfile profile, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentException.ThrowIfNullOrEmpty(profile.Description);
        ArgumentNullException.ThrowIfNull(profile.Copyright);

        return ToBufferLength(
            FixedProfileBytes
            + MeasureTag(IccProfileWriteElements.DescriptionOverhead + (long)profile.Description.Length)
            + MeasureTag(IccProfileWriteElements.TerminatorBytes + (long)profile.Copyright.Length)
            + MeasureCurve(profile.Red.Curve.Length)
            + MeasureCurve(profile.Green.Curve.Length)
            + MeasureCurve(profile.Blue.Curve.Length));
    }

    /// <summary>Writes one complete profile and advances the destination only after successful encoding.</summary>
    /// <param name="profile">The red-green-blue display, media white point, and transfer functions.</param>
    /// <param name="destination">Receives the standalone profile and must not share storage with the curve inputs.</param>
    /// <param name="cancellationToken">Cancels writing before the profile is committed.</param>
    /// <exception cref="ArgumentException">The profile is too large, contains invalid text, or has an invalid XYZ value or gamma.</exception>
    public static void Encode(IccRedGreenBlueDisplayProfile profile, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var length = GetEncodedSize(profile, cancellationToken);
        var output = destination.GetSpan(length)[..length];
        WriteHeader(output, profile.CreationTime);
        WriteTags(output, profile, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        destination.Advance(length);
    }

    /// <summary>Narrows a profile length to the size of a single buffer.</summary>
    /// <param name="length">The calculated profile length.</param>
    /// <returns>The length as an integer.</returns>
    /// <exception cref="ArgumentException">The profile would not fit in a single buffer.</exception>
    internal static int ToBufferLength(long length) =>
        length <= int.MaxValue ? (int)length : throw new ArgumentException("The ICC profile is too large to encode into a single buffer.", "profile");

    /// <summary>Measures an aligned tag including its type signature and reserved word.</summary>
    /// <param name="payloadLength">The unpadded length after the type header.</param>
    /// <returns>The number of bytes occupied in the profile.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long MeasureTag(long payloadLength) =>
        IccProfileTagWriter.Align(IccProfileTagWriter.ElementHeaderBytes + payloadLength);

    /// <summary>Measures a tone curve tag without reading its samples.</summary>
    /// <param name="count">The number of encoded entries.</param>
    /// <returns>The number of bytes occupied in the profile.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long MeasureCurve(int count) =>
        MeasureTag(IccProfileWriteElements.CurveCountBytes + (sizeof(ushort) * (long)count));

    /// <summary>Writes a standalone red-green-blue display profile header with a D50 XYZ connection space.</summary>
    /// <param name="output">The complete output buffer.</param>
    /// <param name="created">The creation timestamp fields.</param>
    private static void WriteHeader(Span<byte> output, DateTimeOffset created)
    {
        // ICC v2 has no profile ID: the entire area after the creator signature is reserved.
        output[..IccTagTable.CountOffset].Clear();
        BinaryPrimitives.WriteUInt32BigEndian(output, (uint)output.Length);
        BinaryPrimitives.WriteUInt32BigEndian(output[VersionOffset..], Version);
        "mntrRGB XYZ "u8.CopyTo(output[DeviceClassOffset..]);
        "acsp"u8.CopyTo(output[SignatureOffset..]);
        BinaryPrimitives.WriteUInt32BigEndian(output[IntentOffset..], RelativeColorimetric);
        IccProfileWriteElements.WriteXyz(output[IlluminantOffset..], D50);
        WriteDate(output.Slice(DateOffset, DateBytes), created.UtcDateTime);
    }

    /// <summary>Writes the six creation date and time words.</summary>
    /// <param name="output">The creation timestamp field.</param>
    /// <param name="created">The date and time at whole-second precision.</param>
    private static void WriteDate(Span<byte> output, DateTime created)
    {
        ReadOnlySpan<ushort> parts =
        [
            (ushort)created.Year,
            (ushort)created.Month,
            (ushort)created.Day,
            (ushort)created.Hour,
            (ushort)created.Minute,
            (ushort)created.Second,
        ];
        IccProfileWriteElements.WriteBigEndianWords(parts, MemoryMarshal.Cast<byte, ushort>(output));
    }

    /// <summary>Writes the nine required tags in ICC.1:1998-09 §6.3.2.2.</summary>
    /// <param name="output">The complete output buffer.</param>
    /// <param name="profile">The values for the required tags.</param>
    /// <param name="cancellationToken">Cancels description or curve writing.</param>
    private static void WriteTags(Span<byte> output, IccRedGreenBlueDisplayProfile profile, CancellationToken cancellationToken)
    {
        IccProfileTagWriter tags = new(output, TagCount);
        var description = tags.Append("desc"u8, "desc"u8, IccProfileWriteElements.DescriptionOverhead + profile.Description.Length);
        IccProfileWriteElements.WriteDescription(description, profile.Description, cancellationToken);
        var copyright = tags.Append("cprt"u8, "text"u8, IccProfileWriteElements.TerminatorBytes + profile.Copyright.Length);
        IccProfileWriteElements.WriteCopyright(copyright, profile.Copyright, cancellationToken);
        IccProfileWriteElements.WriteXyz(tags.Append("wtpt"u8, "XYZ "u8, IccProfileWriteElements.XyzBytes), profile.MediaWhitePoint);
        WriteChannel(ref tags, "rXYZ"u8, "rTRC"u8, profile.Red, cancellationToken);
        WriteChannel(ref tags, "gXYZ"u8, "gTRC"u8, profile.Green, cancellationToken);
        WriteChannel(ref tags, "bXYZ"u8, "bTRC"u8, profile.Blue, cancellationToken);
    }

    /// <summary>Writes one colorant tag and its matching device tone curve.</summary>
    /// <param name="tags">The output element position and directory.</param>
    /// <param name="colorantSignature">The channel's matrix column tag signature.</param>
    /// <param name="curveSignature">The channel's tone curve tag signature.</param>
    /// <param name="channel">The matrix column and its device curve.</param>
    /// <param name="cancellationToken">Cancels curve writing.</param>
    private static void WriteChannel(
        scoped ref IccProfileTagWriter tags,
        scoped ReadOnlySpan<byte> colorantSignature,
        scoped ReadOnlySpan<byte> curveSignature,
        in IccRedGreenBlueDisplayChannel channel,
        CancellationToken cancellationToken)
    {
        var (colorant, curve) = channel;
        IccProfileWriteElements.WriteXyz(tags.Append(colorantSignature, "XYZ "u8, IccProfileWriteElements.XyzBytes), colorant);
        var payload = tags.Append(curveSignature, "curv"u8, IccProfileWriteElements.CurveCountBytes + (curve.Length * sizeof(ushort)));
        IccProfileWriteElements.WriteCurve(payload, curve.Span, cancellationToken);
    }
}
