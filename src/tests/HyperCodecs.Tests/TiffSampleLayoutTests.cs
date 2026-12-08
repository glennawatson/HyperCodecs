// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using static HyperCodecs.Tests.TiffTestPage;

namespace HyperCodecs.Tests;

/// <summary>Checks that the sample fields of a TIFF page are validated and that every layout the decoder accepts is read.</summary>
public sealed class TiffSampleLayoutTests
{
    /// <summary>A value larger than any sample count.</summary>
    private const uint TooManySamples = 65_536;

    /// <summary>The number of samples of a gray page with alpha.</summary>
    private const int TwoSamples = 2;

    /// <summary>The number of colour samples of a red, green, blue page.</summary>
    private const int ThreeSamples = 3;

    /// <summary>The number of samples of a separated page.</summary>
    private const int FourSamples = 4;

    /// <summary>A bit depth that no integer reader supports.</summary>
    private const uint TwelveBits = 12;

    /// <summary>The bit depth of a half-precision sample.</summary>
    private const uint SixteenBits = 16;

    /// <summary>The bit depth of a single-precision sample.</summary>
    private const uint ThirtyTwoBits = 32;

    /// <summary>The SampleFormat value of signed integers.</summary>
    private const uint Signed = 2;

    /// <summary>The SampleFormat value of floating point numbers.</summary>
    private const uint Floating = 3;

    /// <summary>The SampleFormat value that the standard leaves undefined.</summary>
    private const uint Undefined = 4;

    /// <summary>The ExtraSamples value of an unspecified sample.</summary>
    private const uint Unspecified = 0;

    /// <summary>The ExtraSamples value of associated alpha.</summary>
    private const uint AssociatedAlpha = 1;

    /// <summary>The ExtraSamples value of unassociated alpha.</summary>
    private const uint UnassociatedAlpha = 2;

    /// <summary>A planar configuration that the standard does not define.</summary>
    private const uint UnknownPlanes = 3;

    /// <summary>The PlanarConfiguration value of separate planes.</summary>
    private const uint SeparatePlanes = 2;

    /// <summary>The Predictor value of horizontal differencing.</summary>
    private const uint HorizontalDifferencing = 2;

    /// <summary>A photometric interpretation that is not defined.</summary>
    private const uint UnknownPhotometric = 99;

    /// <summary>An ink set that is not cyan, magenta, yellow and black.</summary>
    private const uint OtherInks = 2;

    /// <summary>Checks that fields that contradict each other or the standard are refused as invalid data.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ContradictorySampleFields_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[][] files =
        [
            With(Short(SamplesPerPixel, 0)),
            With(TiffTestEntry.Long(SamplesPerPixel, TooManySamples)),
            With(Short(SamplesPerPixel, ThreeSamples), Short(BitsPerSample, EightBits, EightBits)),
            With(Short(Photometric, RedGreenBlue)),
            Page(RedGreenBlue, FourSamples, Short(ExtraSamples, AssociatedAlpha, AssociatedAlpha)),
            Page(Mask, TwoSamples, Short(BitsPerSample, 1, 1)),
            Page(CieLab, TwoSamples),
            With(Short(Photometric, Palette), Short(BitsPerSample, ThirtyTwoBits)),
            With(Short(Photometric, Palette), Short(SampleFormat, Signed)),
            With(Short(Photometric, Mask), Short(BitsPerSample, EightBits)),
            With(Short(Photometric, Mask), Short(BitsPerSample, 1), Short(SampleFormat, Signed)),
            With(Short(Photometric, CieLab), Short(BitsPerSample, SixteenBits)),
            With(Short(Photometric, CieLab), Short(SampleFormat, Signed)),
        ];
        foreach (var file in files)
        {
            await Assert.That(() => TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that layouts that the decoder cannot read are refused as unsupported.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UnsupportedSampleLayout_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        byte[][] files =
        [
            With(Short(SamplesPerPixel, TwoSamples), Short(BitsPerSample, EightBits, SixteenBits)),
            Page(BlackIsZero, TwoSamples, Short(SampleFormat, 1, Signed)),
            With(Short(Photometric, UnknownPhotometric)),
            Page(Separated, FourSamples, Short(InkSet, OtherInks)),
            With(Short(PlanarConfiguration, UnknownPlanes)),
            With(Short(Predictor, UnknownPlanes)),
            With(Short(Predictor, HorizontalDifferencing), Short(BitsPerSample, 1)),
            With(Short(Predictor, HorizontalDifferencing), Short(BitsPerSample, ThirtyTwoBits), Short(SampleFormat, Floating)),
            With(Short(SampleFormat, Undefined)),
            With(Short(BitsPerSample, TwelveBits)),
            With(Short(BitsPerSample, SixteenBits), Short(SampleFormat, Floating)),
        ];
        foreach (var file in files)
        {
            await Assert.That(() => TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).Throws<NotSupportedException>();
        }
    }

    /// <summary>Checks that each way of declaring colour and alpha samples is read without error.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ColourAndAlphaDeclarations_AreAccepted(CancellationToken cancellationToken)
    {
        byte[][] files =
        [
            Page(RedGreenBlue, ThreeSamples),
            Page(RedGreenBlue, FourSamples),
            Page(RedGreenBlue, FourSamples, Short(ExtraSamples, AssociatedAlpha)),
            Page(RedGreenBlue, FourSamples, Short(ExtraSamples, UnassociatedAlpha)),
            Page(RedGreenBlue, FourSamples, Short(ExtraSamples, Unspecified)),
            Page(Separated, FourSamples),
            Page(CieLab, ThreeSamples),
            SeparatePlanesPage(),
            Page(RedGreenBlue, ThreeSamples, Short(Predictor, HorizontalDifferencing)),
            With(Short(BitsPerSample, SixteenBits), Short(Predictor, HorizontalDifferencing)),
            With(Short(BitsPerSample, ThirtyTwoBits), Short(Predictor, HorizontalDifferencing)),
            With(Short(BitsPerSample, ThirtyTwoBits), Short(SampleFormat, Floating)),
        ];
        foreach (var file in files)
        {
            await Assert.That(TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).IsEqualTo(new(Width, 1));
        }
    }

    /// <summary>Makes a red, green, blue page that stores each sample in its own strip.</summary>
    /// <returns>The file.</returns>
    private static byte[] SeparatePlanesPage() => Page(RedGreenBlue, ThreeSamples, PlaneEntries());

    /// <summary>Makes a page of eight-bit samples.</summary>
    /// <param name="photometric">The photometric interpretation.</param>
    /// <param name="samples">The number of samples per pixel.</param>
    /// <param name="others">The other entries to set.</param>
    /// <returns>The file.</returns>
    private static byte[] Page(uint photometric, int samples, params TiffTestEntry[] others)
    {
        var bits = new ulong[samples];
        Array.Fill(bits, EightBits);
        List<TiffTestEntry> changes = [Short(Photometric, photometric), Short(SamplesPerPixel, (uint)samples), Short(BitsPerSample, bits)];
        changes.AddRange(others);
        return With([.. changes]);
    }

    /// <summary>Makes a directory entry holding shorts.</summary>
    /// <param name="tag">The tag number.</param>
    /// <param name="values">The values.</param>
    /// <returns>The entry.</returns>
    private static TiffTestEntry Short(ushort tag, params ulong[] values) => TiffTestEntry.Short(tag, values);
}
