// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Icc;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks colour profile selection, device channel order and opacity in the public JPX decoder.</summary>
public sealed class JpxIccTests
{
    /// <summary>The device channels plus the image-wide opacity channel.</summary>
    private const int FileChannels = IccDeviceSpace.InkChannels + 1;

    /// <summary>Stores colour components out of profile order and recovers them before ICC conversion.</summary>
    /// <param name="staged">Whether to use a multi-stage lookup instead of a legacy lookup.</param>
    /// <param name="associated">Whether the device samples are associated with opacity.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The completed comparison with direct profile evaluation.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, true)]
    public async Task Decode_CyanMagentaYellowBlackProfile_AppliesChannelOrderAndOpacity(bool staged, bool associated, CancellationToken token)
    {
        var profile = staged ? IccAToBTestInput.Create(wide: true, matrix: false, lab: false) : IccLookupTestInput.Create(wide: true, lab: true);
        var file = WrapCyanMagentaYellowBlack(profile, associated, token);
        var actual = ImageDecoders.Load(file, token);
        var expected = new byte[actual.Size.RedGreenBlueAlphaByteCount];
        FillExpected(IccLookupTransform.Read(IccProfile.Read(profile, token), token), expected, associated, token);
        await Assert.That(actual.Pixels.Span.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Prefers the supported restriction with higher precedence over an enumerated fallback.</summary>
    /// <param name="token">Cancels wrapping the codestream and converting its colour.</param>
    /// <returns>The completed exact pixel comparison.</returns>
    [Test]
    public async Task Decode_RestrictedGrayWithHigherPrecedence_UsesProfile(CancellationToken token)
    {
        var profile = IccRenderingTestProfile.CreateGray(lab: false);
        var preferred = Jp2IccInput.ColorSpecification(profile);
        preferred[1] = 1;
        var source = JpxMetadataInput.Codestream([new(Jpeg2000SamplePrecision.ByteBits, false)], token);
        var defaults = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(defaults, "colr"u8, [1, 0, 1, 0, 0, 0, (byte)Jpeg2000ColorSpace.Grayscale]);
        Jp2OpacityInput.WriteBox(defaults, "colr"u8, preferred);
        var decoded = ImageDecoders.Load(JpxMetadataInput.Wrap(source, defaults.WrittenSpan, [], []), token);
        const byte LinearGray = 0xBC;
        await Assert.That(decoded.Pixels.Span.SequenceEqual([LinearGray, LinearGray, LinearGray, byte.MaxValue])).IsTrue();
    }

    /// <summary>Normalizes signed profile input against the positive maximum without shifting zero to mid-gray.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The exact output verification.</returns>
    [Test]
    public async Task Decode_SignedDeviceCodes_ClipsNegativeCodesToBlack(CancellationToken token)
    {
        const int Width = 4;
        const int PositiveMaximum = sbyte.MaxValue;
        const int DarkGray = 32;
        const byte ExpectedDarkGray = 0x89;
        var size = new ImageSize(Width, 1);
        var output = new ArrayBufferWriter<byte>();
        Span<Jpeg2000ComponentPlane> planes = [new(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, true))];
        Jpeg2000Encoder.EncodePlanarCodestream([sbyte.MinValue, 0, DarkGray, PositiveMaximum], size, planes, Jpeg2000EncodingOptions.Default, output, token);
        var defaults = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(defaults, "colr"u8, Jp2IccInput.ColorSpecification(IccRenderingTestProfile.CreateGray(lab: false)));
        var decoded = ImageDecoders.Load(JpxMetadataInput.Wrap(output.WrittenSpan, defaults.WrittenSpan, [], []), token);
        ReadOnlySpan<byte> expected = [
            0, 0, 0, byte.MaxValue,
            0, 0, 0, byte.MaxValue,
            ExpectedDarkGray, ExpectedDarkGray, ExpectedDarkGray, byte.MaxValue,
            byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue,
        ];
        await Assert.That(decoded.Pixels.Span.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Authors a five-channel stream whose CDEF reverses the four device components.</summary>
    /// <param name="profile">The CMYK lookup profile.</param>
    /// <param name="associated">Whether the alpha association is premultiplied.</param>
    /// <param name="token">Cancels encoding the samples.</param>
    /// <returns>The wrapped JPX bytes.</returns>
    private static byte[] WrapCyanMagentaYellowBlack(ReadOnlySpan<byte> profile, bool associated, CancellationToken token)
    {
        const int Width = 37;
        const byte Color = 0;
        var opacity = associated ? (byte)Jpeg2000ChannelKind.PremultipliedOpacity : (byte)Jpeg2000ChannelKind.Opacity;
        ReadOnlySpan<byte> definition = [
            0, FileChannels,
            0, 0, 0, Color, 0, 4,
            0, 1, 0, Color, 0, 3,
            0, 2, 0, Color, 0, 2,
            0, 3, 0, Color, 0, 1,
            0, 4, 0, opacity, 0, 0,
        ];
        var source = new byte[Width * FileChannels];
        Span<byte> pixel = stackalloc byte[FileChannels];
        for (var column = 0; column < Width; column++)
        {
            DevicePixel(column, pixel);
            var destination = source.AsSpan(column * FileChannels, FileChannels);
            pixel.CopyTo(destination);
            destination[..IccDeviceSpace.InkChannels].Reverse();
        }

        var codestream = new ArrayBufferWriter<byte>();
        var layout = new Jpeg2000PackedLayout(new(Width, 1), FileChannels, Jpeg2000SamplePrecision.ByteBits);
        Jpeg2000Encoder.EncodePackedCodestream(source, layout, Jpeg2000EncodingOptions.Default, codestream, token);
        var defaults = new ArrayBufferWriter<byte>();
        var specification = Jp2IccInput.ColorSpecification(profile);
        specification[0] = (byte)Jpeg2000ColorMethod.AnyIcc;
        Jp2OpacityInput.WriteBox(defaults, "colr"u8, specification);
        Jp2OpacityInput.WriteBox(defaults, "cdef"u8, definition);
        return JpxMetadataInput.Wrap(codestream.WrittenSpan, defaults.WrittenSpan, [], []);
    }

    /// <summary>Builds the expected colour from the profile without a JPEG 2000 channel map.</summary>
    /// <param name="lookup">The direct device lookup.</param>
    /// <param name="expected">The expected RGBA raster.</param>
    /// <param name="associated">Whether stored device samples include opacity.</param>
    /// <param name="token">Cancels profile evaluation.</param>
    private static void FillExpected(IccLookupTransform lookup, Span<byte> expected, bool associated, CancellationToken token)
    {
        Span<byte> pixel = stackalloc byte[FileChannels];
        Span<float> values = stackalloc float[IccDeviceSpace.InkChannels];
        for (var column = 0; column < expected.Length / ImageSize.PixelBytes; column++)
        {
            DevicePixel(column, pixel);
            var opacity = pixel[^1];
            if (associated && opacity == 0)
            {
                continue;
            }

            var divisor = associated ? opacity : byte.MaxValue;
            for (var channel = 0; channel < values.Length; channel++)
            {
                values[channel] = Math.Min(1, pixel[channel] / (float)divisor);
            }

            var destination = expected.Slice(column * ImageSize.PixelBytes, ImageSize.PixelBytes);
            IccSrgb.WriteRedGreenBlue(lookup.ToXyz(values, token), destination);
            destination[^1] = opacity;
        }
    }

    /// <summary>Produces separate device codes and a range of alpha values including zero.</summary>
    /// <param name="column">The image column.</param>
    /// <param name="pixel">The four device codes and opacity.</param>
    private static void DevicePixel(int column, Span<byte> pixel)
    {
        const int CyanStep = 3;
        const int MagentaStep = 7;
        const int YellowStep = 13;
        const int BlackStep = 19;
        const int OpacityStep = 17;
        pixel[0] = unchecked((byte)(column * CyanStep));
        pixel[1] = unchecked((byte)(column * MagentaStep));
        pixel[2] = unchecked((byte)(column * YellowStep));
        pixel[IccDeviceSpace.InkChannels - 1] = unchecked((byte)(column * BlackStep));
        pixel[^1] = unchecked((byte)(column * OpacityStep));
    }
}
