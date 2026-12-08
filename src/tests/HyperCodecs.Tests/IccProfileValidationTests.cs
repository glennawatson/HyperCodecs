// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using HyperCodecs.Images;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Checks ICC profile headers, tag tables, curves, output lookups and packed rows at their error edges.</summary>
public sealed class IccProfileValidationTests
{
    /// <summary>The size of the profile header.</summary>
    private const int HeaderLength = 128;

    /// <summary>The size of a tag directory entry.</summary>
    private const int EntryLength = 12;

    /// <summary>The number of tags that does not fit the stack buffer.</summary>
    private const int ManyTags = 40;

    /// <summary>The size of each tag element in the many-tag profile.</summary>
    private const int TagLength = 8;

    /// <summary>The offset of the profile version.</summary>
    private const int VersionOffset = 8;

    /// <summary>The offset of the device class.</summary>
    private const int ClassOffset = 12;

    /// <summary>The offset of the device space.</summary>
    private const int SpaceOffset = 16;

    /// <summary>The offset of the connection space.</summary>
    private const int ConnectionOffset = 20;

    /// <summary>The offset of the signature that marks a profile.</summary>
    private const int SignatureOffset = 36;

    /// <summary>The offset of the curve function number.</summary>
    private const int FunctionOffset = 8;

    /// <summary>The offset of the first curve coefficient.</summary>
    private const int CoefficientsOffset = 12;

    /// <summary>The fixed-point encoding of two.</summary>
    private const int FixedTwo = 0x20000;

    /// <summary>The fixed-point encoding of one.</summary>
    private const int FixedOne = 0x10000;

    /// <summary>The fixed-point encoding of one half.</summary>
    private const int FixedHalf = 0x8000;

    /// <summary>The fixed-point encoding of one quarter.</summary>
    private const int FixedQuarter = 0x4000;

    /// <summary>The number of device samples in a short packed row.</summary>
    private const int ShortRow = 5;

    /// <summary>The number of device samples in a row long enough for the compact paths.</summary>
    private const int LongRow = 300;

    /// <summary>The bytes of one blue-green-red-alpha pixel.</summary>
    private const int Pixel = ImageSize.PixelBytes;

    /// <summary>The device gray code used by the packed gray tests.</summary>
    private const byte GrayCode = 0x40;

    /// <summary>The profile edits that make it invalid data.</summary>
    private static readonly Dictionary<string, Action<byte[]>> InvalidProfiles = new(StringComparer.Ordinal)
    {
        ["short"] = static _ => { },
        ["signature"] = static profile => profile[SignatureOffset] = (byte)'x',
        ["declared-small"] = static profile => BinaryPrimitives.WriteUInt32BigEndian(profile, 0x04),
        ["declared-large"] = static profile => BinaryPrimitives.WriteUInt32BigEndian(profile, (uint)profile.Length + 0x04),
    };

    /// <summary>Gets the invalid profile names.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> InvalidProfileNames() => InvalidProfiles.Keys;

    /// <summary>Rejects a profile with a bad header.</summary>
    /// <param name="name">The edit name.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [MethodDataSource(nameof(InvalidProfileNames))]
    public async Task Read_InvalidHeader_Throws(string name)
    {
        var profile = IccAToBTestInput.CreateRedGreenBlue(false);
        InvalidProfiles[name](profile);
        var source = name == "short" ? profile[..SignatureOffset] : profile;
        await Assert.That(() => ReadProfile(source)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an unsupported major version.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Read_UnsupportedVersion_Throws()
    {
        var profile = IccAToBTestInput.CreateRedGreenBlue(false);
        profile[VersionOffset] = 0x03;
        await Assert.That(() => ReadProfile(profile)).Throws<NotSupportedException>();
    }

    /// <summary>Validates a directory with more tags than fit on the stack.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Read_ManyTags_UsesRentedStorage()
    {
        const int entriesEnd = HeaderLength + sizeof(uint) + (ManyTags * EntryLength);
        var profile = new byte[entriesEnd + (ManyTags * TagLength)];
        BinaryPrimitives.WriteUInt32BigEndian(profile, (uint)profile.Length);
        profile[VersionOffset] = 0x04;
        "acsp"u8.CopyTo(profile.AsSpan(SignatureOffset));
        BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(HeaderLength), ManyTags);
        for (var index = 0; index < ManyTags; index++)
        {
            var entry = profile.AsSpan(HeaderLength + sizeof(uint) + (index * EntryLength));
            BinaryPrimitives.WriteUInt32BigEndian(entry, 0x74670000U + (uint)index);
            BinaryPrimitives.WriteUInt32BigEndian(entry[sizeof(uint)..], (uint)(entriesEnd + (index * TagLength)));
            BinaryPrimitives.WriteUInt32BigEndian(entry[TagLength..], TagLength);
        }

        await Assert.That(() => ReadProfile(profile)).ThrowsNothing();
    }

    /// <summary>Rejects parametric and gamma curves that are undefined somewhere in the input range.</summary>
    /// <param name="function">The function number.</param>
    /// <param name="first">The second coefficient.</param>
    /// <param name="second">The third coefficient.</param>
    /// <param name="border">The fifth coefficient.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0, 0, 0, 0)]
    [Arguments(3, -FixedOne, FixedHalf, 0)]
    [Arguments(3, FixedOne, -FixedHalf, FixedQuarter)]
    public async Task Read_CurveOutsideItsDomain_Throws(int function, int first, int second, int border)
    {
        var count = function == 0 ? 1 : 0x05;
        var data = new byte[CoefficientsOffset + (count * sizeof(int))];
        "para"u8.CopyTo(data);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(FunctionOffset), (ushort)function);
        var coefficients = function == 0 ? new[] { 0 } : [FixedTwo, first, second, 0, border];
        for (var index = 0; index < count; index++)
        {
            BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(CoefficientsOffset + (index * sizeof(int))), coefficients[index]);
        }

        await Assert.That(() => IccCurveReader.Read(data, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects reverse lookups for unknown or unusable profile spaces.</summary>
    /// <param name="offset">The header offset to overwrite.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(SpaceOffset)]
    [Arguments(ConnectionOffset)]
    public async Task Read_UnusableSpace_Throws(int offset, CancellationToken token)
    {
        var profile = IccOutputTestProfile.Create(modern: false, wide: false, lab: false, IccDeviceSpace.InkChannels);
        "ZZZZ"u8.CopyTo(profile.AsSpan(offset));
        await Assert.That(() => ReadOutput(profile, token)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a profile that has only forward tables.</summary>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Read_ForwardOnlyProfile_Throws(CancellationToken token) =>
        await Assert.That(() => ReadOutput(IccLookupTestInput.Create(wide: false, lab: false), token)).Throws<NotSupportedException>();

    /// <summary>Rejects an uninitialized output lookup.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task TransformFromXyz_DefaultLookup_Throws() =>
        await Assert.That(static () => ConvertDefaultLookup()).Throws<InvalidOperationException>();

    /// <summary>Rejects overlapping input and output spans.</summary>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task TransformFromXyz_OverlappingSpans_Throws(CancellationToken token) =>
        await Assert.That(() => ConvertOverlapping(token)).Throws<ArgumentException>();

    /// <summary>Converts an empty row without touching the destination.</summary>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task TransformFromXyz_EmptyRow_WritesNothing(CancellationToken token)
    {
        var destination = new float[IccDeviceSpace.InkChannels];
        ConvertEmpty(destination, token);
        await Assert.That(destination.AsSpan().IndexOfAnyExcept(0F)).IsEqualTo(-1);
    }

    /// <summary>Applies a gray profile to premultiplied pixels with transparent, opaque and translucent alpha.</summary>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Apply_PremultipliedGray_HandlesEveryAlphaClass(CancellationToken token)
    {
        byte[] raster = [GrayCode, 0, 0, 0, GrayCode, 0, 0, byte.MaxValue, GrayCode, 0, 0, 0x80];
        byte[] straight = [GrayCode, 0, 0, byte.MaxValue];
        ApplyGray(raster, premultiplied: true, token);
        ApplyGray(straight, premultiplied: false, token);
        await Assert.That(raster.AsSpan(0, Pixel).SequenceEqual(new byte[Pixel])).IsTrue();
        await Assert.That(raster.AsSpan(Pixel, Pixel).SequenceEqual(straight)).IsTrue();
        await Assert.That(raster[(Pixel * 0x02) + Pixel - 1]).IsEqualTo((byte)0x80);
        await Assert.That(raster[Pixel * 0x02]).IsEqualTo(raster[(Pixel * 0x02) + 1]);
    }

    /// <summary>Converts lookup and matrix rows that carry no separate opacity.</summary>
    /// <param name="modern">Whether to use a multi-stage lookup.</param>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TransformToBlueGreenRedAlpha_LookupWithoutOpacity_IsOpaque(bool modern, CancellationToken token)
    {
        var output = new byte[ShortRow * Pixel];
        RenderLookup(IccRenderingTestProfile.CreateLookup(modern, lab: true, relative: true), output, token);
        await Assert.That(AlphaIsOpaque(output)).IsTrue();
    }

    /// <summary>Converts long matrix and gray rows with and without opacity through the compact paths.</summary>
    /// <param name="gray">Whether to use a gray profile.</param>
    /// <param name="withOpacity">Whether the row carries opacity.</param>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task TransformToBlueGreenRedAlpha_LongCompactRow_CarriesOpacity(bool gray, bool withOpacity, CancellationToken token)
    {
        var channels = gray ? 1 : IccLookupColorLookupTable.ProfileConnectionSpaceChannels;
        var source = new byte[LongRow * channels];
        var opacity = withOpacity ? new byte[LongRow] : [];
        for (var index = 0; index < source.Length; index++)
        {
            source[index] = (byte)(index % 0x10 * 0x11);
        }

        opacity.AsSpan().Fill(0x55);
        var output = new byte[LongRow * Pixel];
        var profile = gray ? IccRenderingTestProfile.CreateGray(lab: false) : IccRenderingTestProfile.CreateMatrix(token);
        RenderMatrix(profile, new(source, LongRow, 0x08, [], opacity), output, token);
        var alpha = withOpacity ? (byte)0x55 : byte.MaxValue;
        var matches = true;
        for (var index = Pixel - 1; index < output.Length; index += Pixel)
        {
            matches &= output[index] == alpha;
        }

        await Assert.That(matches).IsTrue();
    }

    /// <summary>Rejects profile lengths that do not fit in one buffer.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task ToBufferLength_TooLarge_Throws() =>
        await Assert.That(static () => IccProfileEncoder.ToBufferLength(long.MaxValue)).Throws<ArgumentException>();

    /// <summary>Reads a profile and discards it.</summary>
    /// <param name="source">The profile bytes.</param>
    private static void ReadProfile(byte[] source) => _ = IccProfile.Read(source, CancellationToken.None);

    /// <summary>Reads an output lookup and discards it.</summary>
    /// <param name="source">The profile bytes.</param>
    /// <param name="token">Cancels parsing.</param>
    private static void ReadOutput(byte[] source, CancellationToken token) => _ = IccOutputLookup.Read(IccProfile.Read(source, token), token);

    /// <summary>Converts with an uninitialized output lookup.</summary>
    private static void ConvertDefaultLookup() => default(IccOutputLookup).TransformFromXyz([], [], CancellationToken.None);

    /// <summary>Converts a colour whose source and destination share memory.</summary>
    /// <param name="token">Cancels conversion.</param>
    private static void ConvertOverlapping(CancellationToken token)
    {
        var lookup = IccOutputLookup.Read(IccProfile.Read(IccOutputTestProfile.Create(modern: false, wide: false, lab: false, IccDeviceSpace.InkChannels), token), token);
        var buffer = new float[IccDeviceSpace.InkChannels * 0x08];
        lookup.TransformFromXyz(MemoryMarshal.Cast<float, IccXyz>(buffer)[..1], buffer, token);
    }

    /// <summary>Converts an empty row into the destination.</summary>
    /// <param name="destination">The destination.</param>
    /// <param name="token">Cancels conversion.</param>
    private static void ConvertEmpty(float[] destination, CancellationToken token)
    {
        var lookup = IccOutputLookup.Read(IccProfile.Read(IccOutputTestProfile.Create(modern: false, wide: false, lab: false, IccDeviceSpace.InkChannels), token), token);
        lookup.TransformFromXyz([], destination, token);
    }

    /// <summary>Applies the gray profile to a raster.</summary>
    /// <param name="raster">The native-order pixels.</param>
    /// <param name="premultiplied">Whether the colour is premultiplied by alpha.</param>
    /// <param name="token">Cancels conversion.</param>
    private static void ApplyGray(byte[] raster, bool premultiplied, CancellationToken token)
    {
        var transform = IccMatrixTransform.Read(IccProfile.Read(IccRenderingTestProfile.CreateGray(lab: false), token), token);
        IccSrgb.Apply(transform, raster, raster.Length / Pixel, premultiplied, token);
    }

    /// <summary>Renders a short row through a lookup profile.</summary>
    /// <param name="profile">The profile bytes.</param>
    /// <param name="output">The blue-green-red-alpha output.</param>
    /// <param name="token">Cancels conversion.</param>
    private static void RenderLookup(byte[] profile, byte[] output, CancellationToken token)
    {
        var transform = IccLookupTransform.Read(IccProfile.Read(profile, token), token);
        var device = new byte[ShortRow * IccLookupTestInput.Channels];
        transform.TransformToBlueGreenRedAlpha(new(device, ShortRow, 0x08), output, token);
    }

    /// <summary>Renders a row through a matrix or gray profile.</summary>
    /// <param name="profile">The profile bytes.</param>
    /// <param name="row">The packed row.</param>
    /// <param name="output">The blue-green-red-alpha output.</param>
    /// <param name="token">Cancels conversion.</param>
    private static void RenderMatrix(byte[] profile, IccPackedRow row, byte[] output, CancellationToken token) =>
        IccMatrixTransform.Read(IccProfile.Read(profile, token), token).TransformToBlueGreenRedAlpha(row, output, token);

    /// <summary>Checks that every pixel's alpha is opaque.</summary>
    /// <param name="pixels">The blue-green-red-alpha pixels.</param>
    /// <returns>Whether every alpha byte is 255.</returns>
    private static bool AlphaIsOpaque(byte[] pixels)
    {
        for (var index = Pixel - 1; index < pixels.Length; index += Pixel)
        {
            if (pixels[index] != byte.MaxValue)
            {
                return false;
            }
        }

        return true;
    }
}
