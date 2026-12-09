// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.TestImages;

namespace HyperCodecs.Tests;

/// <summary>Checks JPEG XT framing, compatible decoding and extension reconstruction.</summary>
public sealed class JpegXtImagesTests
{
    /// <summary>The dimensions shared by the generated fixtures.</summary>
    private static readonly ImageSize ExpectedSize = new(JpegXtTestImages.Side, JpegXtTestImages.Side);

    /// <summary>Reassembles alpha in sequence order and preserves the original RGB samples.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FragmentedAlpha_UsesSequenceAndAppliesOpacity(CancellationToken cancellationToken)
    {
        var source = JpegXtTestImages.Alpha(JpegXtTestImages.Side, cancellationToken);
        var pixels = new byte[JpegXtTestImages.SampleCount];
        var size = JpegXtImages.Decode(source, pixels, cancellationToken);
        await Assert.That(JpegXtImages.IsExtended(source, cancellationToken)).IsTrue();
        await Assert.That(size).IsEqualTo(ExpectedSize);
        await Assert.That(HasPixel(pixels, JpegXtTestImages.Gray, JpegXtTestImages.Gray, JpegXtTestImages.Gray, JpegXtTestImages.Opacity)).IsTrue();
    }

    /// <summary>Reverses a matte composite before writing straight-alpha pixels.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MatteAlpha_ReconstructsStraightColor(CancellationToken cancellationToken)
    {
        const byte MatteRemoval = 0x30;
        const byte MatteRed = 100;
        const byte MatteGreen = 120;
        const byte MatteBlue = 140;
        const byte Red = 212;
        const byte Green = 152;
        const byte Blue = 92;
        var source = JpegXtTestImages.Alpha(JpegXtTestImages.Side, MatteRemoval, MatteRed, MatteGreen, MatteBlue, cancellationToken);
        var pixels = new byte[JpegXtTestImages.SampleCount];
        _ = JpegXtImages.Decode(source, pixels, cancellationToken);
        await Assert.That(HasPixel(pixels, Red, Green, Blue, JpegXtTestImages.Opacity)).IsTrue();
    }

    /// <summary>Opting into the legacy layer leaves the base image opaque.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeBase_AlphaExtension_ReturnsOpaqueLegacyImage(CancellationToken cancellationToken)
    {
        var source = JpegXtTestImages.Alpha(JpegXtTestImages.Side, cancellationToken);
        var pixels = new byte[JpegXtTestImages.SampleCount];
        var size = JpegXtImages.DecodeBase(source, pixels, cancellationToken);
        await Assert.That(size).IsEqualTo(ExpectedSize);
        await Assert.That(HasPixel(pixels, JpegXtTestImages.Gray, JpegXtTestImages.Gray, JpegXtTestImages.Gray, byte.MaxValue)).IsTrue();
    }

    /// <summary>Produces half-float values above the SDR white point rather than clipping to eight bits.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeHighDynamicRange_ProfileD_ReconstructsHighDynamicRange(CancellationToken cancellationToken)
    {
        const float HighDynamicRangeValue = 4;
        var source = JpegXtTestImages.HighDynamicRange(JpegXtTestImages.Side, cancellationToken);
        var pixels = new Half[JpegXtTestImages.SampleCount];
        var size = JpegXtImages.DecodeHighDynamicRange(source, pixels, cancellationToken);
        await Assert.That(size).IsEqualTo(ExpectedSize);
        await Assert.That(HasPixel(pixels, (Half)HighDynamicRangeValue, (Half)HighDynamicRangeValue, (Half)HighDynamicRangeValue, (Half)1)).IsTrue();
    }

    /// <summary>Requires an explicit high dynamic range or base-layer request rather than silently dropping high dynamic range data.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_HighDynamicRangeExtension_DoesNotDropIt(CancellationToken cancellationToken)
    {
        var source = JpegXtTestImages.HighDynamicRange(JpegXtTestImages.Side, cancellationToken);
        var pixels = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, pixels, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Does not confuse an unrelated JUMBF box with a JPEG XT image extension.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IsExtended_UnrelatedApplication11_ReturnsFalse(CancellationToken cancellationToken)
    {
        var source = JpegXtTestImages.GrayJpeg(JpegXtTestImages.Side, dark: false, cancellationToken);
        var jumbf = JpegXtTestImages.Packet("jumb"u8, "metadata"u8);
        await Assert.That(JpegXtImages.IsExtended(JpegXtTestImages.Insert(source, [jumbf]), cancellationToken)).IsFalse();
    }

    /// <summary>Recognizes image-affecting APP11 markers after entropy data, not just in the first header.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IsExtended_BoxAfterScan_ReturnsTrue(CancellationToken cancellationToken)
    {
        var source = JpegXtTestImages.GrayJpeg(JpegXtTestImages.Side, dark: false, cancellationToken);
        var box = JpegXtTestImages.Packet("RESI"u8, [1]);
        byte[] encoded = [.. source.AsSpan(0, source.Length - sizeof(ushort)), .. box, .. source.AsSpan(source.Length - sizeof(ushort))];
        var pixels = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(JpegXtImages.IsExtended(encoded, cancellationToken)).IsTrue();
        await Assert.That(() => JpegXtImages.Decode(encoded, pixels, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a box that gives two fragments the same order number.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IsExtended_ReusedSequence_RejectsBox(CancellationToken cancellationToken)
    {
        const int PayloadLength = 2;
        var source = JpegXtTestImages.GrayJpeg(JpegXtTestImages.Side, dark: false, cancellationToken);
        var first = JpegXtTestImages.Packet("ALFA"u8, [1], PayloadLength, 1);
        var second = JpegXtTestImages.Packet("ALFA"u8, [0], PayloadLength, 1);
        var encoded = JpegXtTestImages.Insert(source, [first, second]);
        await Assert.That(() => JpegXtImages.IsExtended(encoded, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an alpha layer which cannot be aligned with the base image.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MismatchedAlphaDimensions_RejectsImage(CancellationToken cancellationToken)
    {
        var source = JpegXtTestImages.GrayJpeg(JpegXtTestImages.Side, dark: false, cancellationToken);
        var alpha = JpegXtTestImages.GrayJpeg(JpegXtTestImages.Side + 1, dark: true, cancellationToken);
        var encoded = JpegXtTestImages.Insert(source, [JpegXtTestImages.Packet("ALFA"u8, alpha)]);
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(encoded, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the explicit cancellation path before reading untrusted markers.</summary>
    /// <param name="cancellationToken">Cancels fixture construction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IsExtended_AlreadyCanceled_Throws(CancellationToken cancellationToken)
    {
        var source = JpegXtTestImages.HighDynamicRange(JpegXtTestImages.Side, cancellationToken);
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        await Assert.That(() => JpegXtImages.IsExtended(source, cancel.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Checks parsing and decoding across a bounded deterministic mutation set.</summary>
    /// <param name="cancellationToken">Cancels the mutation pass.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MutatedFragments_ReturnsOrRejectsInvalidData(CancellationToken cancellationToken)
    {
        const int Seed = 18_477;
        const int Iterations = 128;
        const int AlphaHeaders = 60;
        const int BitsPerByte = 8;
        var source = JpegXtTestImages.Alpha(JpegXtTestImages.Side, cancellationToken);
        var random = new SeededRandom(Seed);
        var output = new byte[JpegXtTestImages.SampleCount];
        var rejected = 0;
        for (var iteration = 0; iteration < Iterations; iteration++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var data = source.AsSpan().ToArray();
            var offset = random.Next(JpegXtTestImages.StartMarkerBytes, AlphaHeaders);
            data[offset] ^= (byte)(1 << random.Next(BitsPerByte));
            try
            {
                _ = JpegXtImages.Decode(data, output, cancellationToken);
            }
            catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
            {
                rejected++;
            }
        }

        await Assert.That(rejected > 0).IsTrue();
    }

    /// <summary>Reports that data without a JPEG signature has no extensions.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task IsExtended_NotJpeg_ReturnsFalse(CancellationToken cancellationToken) =>
        await Assert.That(JpegXtImages.IsExtended("NOTJPEG"u8.ToArray(), cancellationToken)).IsFalse();

    /// <summary>Rejects base decoding of data without a JPEG signature.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task DecodeBase_NotJpeg_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.DecodeBase("NOTJPEG"u8.ToArray(), output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Decodes an ordinary JPEG without extensions.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_PlainJpeg_ReturnsTheImage(CancellationToken cancellationToken)
    {
        var source = JpegXtTestImages.GrayJpeg(JpegXtTestImages.Side, dark: false, cancellationToken);
        var output = new byte[JpegXtTestImages.SampleCount];
        var size = JpegXtImages.Decode(source, output, cancellationToken);
        await Assert.That(size.Width).IsEqualTo(JpegXtTestImages.Side);
    }

    /// <summary>Rejects high dynamic range decoding of an ordinary JPEG.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task DecodeHighDynamicRange_PlainJpeg_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var source = JpegXtTestImages.GrayJpeg(JpegXtTestImages.Side, dark: false, cancellationToken);
        var output = new Half[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.DecodeHighDynamicRange(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects high dynamic range decoding of a file that does not declare Profile D.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task DecodeHighDynamicRange_AlphaWithoutProfileD_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var source = JpegXtTestImages.Alpha(JpegXtTestImages.Side, cancellationToken);
        var output = new Half[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.DecodeHighDynamicRange(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Checks every pixel against the fixture's constant component values.</summary>
    /// <typeparam name="T">The component type.</typeparam>
    /// <param name="pixels">The packed output.</param>
    /// <param name="red">The expected red value.</param>
    /// <param name="green">The expected green value.</param>
    /// <param name="blue">The expected blue value.</param>
    /// <param name="alpha">The expected opacity.</param>
    /// <returns>Whether all pixels have the specified components.</returns>
    private static bool HasPixel<T>(ReadOnlySpan<T> pixels, T red, T green, T blue, T alpha)
        where T : IEquatable<T>
    {
        const int Blue = 2;
        const int Alpha = 3;
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            if (!pixels[offset].Equals(red) || !pixels[offset + 1].Equals(green) || !pixels[offset + Blue].Equals(blue) || !pixels[offset + Alpha].Equals(alpha))
            {
                return false;
            }
        }

        return true;
    }
}
