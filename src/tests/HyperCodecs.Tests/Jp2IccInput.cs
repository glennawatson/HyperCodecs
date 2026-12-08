// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Builds JP2 colour metadata using independently authored ICC profile fixtures.</summary>
internal static class Jp2IccInput
{
    /// <summary>The released CC0 grayscale ICC v4 profile.</summary>
    internal const string GrayProfile = "image-icc-sgrey-v4.icc";

    /// <summary>The released CC0 sRGB ICC v2 profile.</summary>
    internal const string RedGreenBlueProfile = "image-icc-srgb-v2-magic.icc";

    /// <summary>The released JPEG 2000 codestream containing grayscale samples.</summary>
    internal const string Gray = "image-jpeg2000.j2k";

    /// <summary>The released JP2 container with three eight-bit RGB components.</summary>
    internal const string RedGreenBlue = "image-jpeg2000-color.jp2";

    /// <summary>The first ICC tag directory entry.</summary>
    private const int FirstTag = 132;

    /// <summary>The number of bytes in an ICC tag directory entry.</summary>
    private const int TagBytes = sizeof(uint) * 3;

    /// <summary>The kTRC tag signature in ICC.</summary>
    private const uint GrayCurve = 0x6B545243;

    /// <summary>Wraps a codestream or existing opaque JP2 with a restricted ICC colour specification.</summary>
    /// <param name="source">The released image.</param>
    /// <param name="profile">The profile to embed in COLR.</param>
    /// <param name="token">Cancels reading the original container.</param>
    /// <returns>The new JP2 file.</returns>
    internal static byte[] Embed(ReadOnlySpan<byte> source, ReadOnlySpan<byte> profile, CancellationToken token)
    {
        var raw = Jp2Boxes.GetCodestream(source, token);
        return Jp2PaletteInput.WrapColor(raw, ColorSpecification(profile), [], [], []);
    }

    /// <summary>Creates the COLR payload for a restricted ICC profile.</summary>
    /// <param name="profile">The original profile.</param>
    /// <returns>The JP2 method bytes followed by the profile.</returns>
    internal static byte[] ColorSpecification(ReadOnlySpan<byte> profile) => [0x02, 0, 0, .. profile];

    /// <summary>Replaces the fixture's gray transfer function with a unit gamma ICC function type zero.</summary>
    /// <param name="profile">The fixture ICC profile, changed in place.</param>
    internal static void UseLinearGray(Span<byte> profile)
    {
        const int ElementBytes = sizeof(uint) * 4;
        var directory = profile[FindTag(profile, GrayCurve)..];
        var offset = (int)BinaryPrimitives.ReadUInt32BigEndian(directory[sizeof(uint)..]);
        BinaryPrimitives.WriteUInt32BigEndian(directory[(TagBytes - sizeof(uint))..], ElementBytes);
        ReadOnlySpan<byte> unitGamma = [.. "para"u8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0];
        unitGamma.CopyTo(profile[offset..]);
    }

    /// <summary>Swaps red and blue colorants without changing the shared sRGB response curve.</summary>
    /// <param name="profile">The fixture ICC profile, changed in place.</param>
    internal static void SwapColorants(Span<byte> profile)
    {
        const uint Red = 0x7258595A;
        const uint Blue = 0x6258595A;
        var red = FindTag(profile, Red);
        var blue = FindTag(profile, Blue);
        BinaryPrimitives.WriteUInt32BigEndian(profile[red..], Blue);
        BinaryPrimitives.WriteUInt32BigEndian(profile[blue..], Red);
    }

    /// <summary>Finds a known tag entry in an independently verified ICC fixture.</summary>
    /// <param name="profile">The known fixture profile.</param>
    /// <param name="signature">The tag identifier as a big-endian word.</param>
    /// <returns>The directory entry offset.</returns>
    /// <exception cref="InvalidDataException">The fixture has changed and lacks the expected tag.</exception>
    private static int FindTag(ReadOnlySpan<byte> profile, uint signature)
    {
        var count = BinaryPrimitives.ReadUInt32BigEndian(profile[(FirstTag - sizeof(uint))..]);
        for (var index = 0; index < count; index++)
        {
            var offset = FirstTag + (index * TagBytes);
            if (BinaryPrimitives.ReadUInt32BigEndian(profile[offset..]) == signature)
            {
                return offset;
            }
        }

        throw new InvalidDataException("The ICC fixture is missing its expected tag.");
    }
}
