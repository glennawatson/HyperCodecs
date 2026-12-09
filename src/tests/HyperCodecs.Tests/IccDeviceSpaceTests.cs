// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Checks ICC colour space channel counts and uninitialised or unsupported transform use.</summary>
public sealed class IccDeviceSpaceTests
{
    /// <summary>The offset of the colour space signature in an ICC header.</summary>
    private const int ColorSpaceOffset = 16;

    /// <summary>The bit depth rejected by the packed row reader.</summary>
    private const int UnsupportedDepth = 3;

    /// <summary>Counts the channels of each signature family.</summary>
    /// <param name="signature">The four-character signature.</param>
    /// <param name="expected">The expected channel count.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments("GRAY", 1)]
    [Arguments("RGB ", 3)]
    [Arguments("XYZ ", 3)]
    [Arguments("Lab ", 3)]
    [Arguments("Luv ", 3)]
    [Arguments("YCbr", 3)]
    [Arguments("Yxy ", 3)]
    [Arguments("HSV ", 3)]
    [Arguments("HLS ", 3)]
    [Arguments("CMY ", 3)]
    [Arguments("CMYK", 4)]
    [Arguments("2CLR", 2)]
    [Arguments("9CLR", 9)]
    [Arguments("ACLR", 10)]
    [Arguments("FCLR", 15)]
    [Arguments("1CLR", 0)]
    [Arguments("GCLR", 0)]
    [Arguments("ABCD", 0)]
    public async Task Count_Signature_ReturnsTheChannels(string signature, int expected)
    {
        var value = (uint)((signature[0] << 24) | (signature[1] << 16) | (signature[2] << 8) | signature[3]);
        await Assert.That(IccDeviceSpace.Count(value)).IsEqualTo(expected);
    }

    /// <summary>Rejects a transform that was never initialised.</summary>
    /// <param name="token">Cancels the check.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Transform_Default_Throws(CancellationToken token) =>
        await Assert.That(() => default(IccMatrixTransform).Transform(new byte[ImageSize.PixelBytes], new IccXyz[1], token)).Throws<InvalidOperationException>();

    /// <summary>Rejects packed rows with a bit depth that ICC does not define.</summary>
    /// <param name="token">Cancels the check.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task TransformToBlueGreenRedAlpha_UnsupportedDepth_Throws(CancellationToken token)
    {
        var bytes = IccRenderingTestProfile.CreateMatrix(token);
        await Assert.That(() => RenderDepth(bytes, token)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects black point estimation for a colour space without a defined black.</summary>
    /// <param name="token">Cancels the check.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Source_UnsupportedSpace_Throws(CancellationToken token)
    {
        var bytes = IccLookupTestInput.Create(wide: true, lab: true);
        "HSV "u8.CopyTo(bytes.AsSpan(ColorSpaceOffset));
        await Assert.That(() => BlackOf(bytes, token)).Throws<NotSupportedException>();
    }

    /// <summary>Estimates the black of a three-channel profile built from a stage element.</summary>
    /// <param name="matrix">Whether the element has a matrix.</param>
    /// <param name="token">Cancels the check.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Source_RedGreenBlueStages_IsFinite(bool matrix, CancellationToken token) =>
        await Assert.That(double.IsFinite(BlackOf(IccAToBTestInput.CreateRedGreenBlue(matrix), token))).IsTrue();

    /// <summary>Estimates the black of a grayscale profile.</summary>
    /// <param name="token">Cancels the check.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Source_GrayProfile_IsFinite(CancellationToken token) =>
        await Assert.That(double.IsFinite(BlackOf(IccRenderingTestProfile.CreateGray(lab: false), token))).IsTrue();

    /// <summary>Estimates the black of a colour lookup profile in a three-channel device space.</summary>
    /// <param name="token">Cancels the check.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Source_RedGreenBlueLookup_IsFinite(CancellationToken token)
    {
        var bytes = IccRenderingTestProfile.CreateLookup(staged: false, lab: false, relative: true);
        await Assert.That(double.IsFinite(BlackOf(bytes, token))).IsTrue();
    }

    /// <summary>Rejects a packed sample reader with a bit depth that ICC does not define.</summary>
    /// <param name="bits">The bits per component.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(UnsupportedDepth)]
    [Arguments(0x20)]
    public async Task PackedSamples_UnsupportedDepth_Throws(int bits) =>
        await Assert.That(() => OpenSamples(bits)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Opens a packed sample reader over a single pixel.</summary>
    /// <param name="bits">The bits per component.</param>
    private static void OpenSamples(int bits)
    {
        var samples = new IccPackedSamples(new(new byte[UnsupportedDepth], 1, bits), 1, new byte[ImageSize.PixelBytes]);
        _ = samples.CodeCount;
    }

    /// <summary>Renders one pixel with a bit depth that is not defined.</summary>
    /// <param name="profileBytes">The matrix profile.</param>
    /// <param name="token">Cancels the work.</param>
    private static void RenderDepth(byte[] profileBytes, CancellationToken token)
    {
        var transform = IccMatrixTransform.Read(IccProfile.Read(profileBytes, token), token);
        transform.TransformToBlueGreenRedAlpha(new(new byte[UnsupportedDepth], 1, UnsupportedDepth), new byte[ImageSize.PixelBytes], token);
    }

    /// <summary>Estimates the source black of a profile.</summary>
    /// <param name="bytes">The profile bytes.</param>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The black luminance.</returns>
    private static double BlackOf(byte[] bytes, CancellationToken token) =>
        IccBlackPoint.Source(IccProfile.Read(bytes, token), IccLookupIntent.RelativeColorimetric, token);
}
