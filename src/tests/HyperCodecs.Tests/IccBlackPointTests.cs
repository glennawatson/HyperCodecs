// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Checks source black selection for the profile types used by PDF images.</summary>
public sealed class IccBlackPointTests
{
    /// <summary>The rounding tolerance of the lookup and endpoint paths.</summary>
    private const double Tolerance = 0.000006;

    /// <summary>Uses the reverse perceptual tag to choose the cyan-magenta-yellow-black recipe, then uses the requested forward rendering intent.</summary>
    /// <param name="modern">Whether the reverse tag uses modern stages.</param>
    /// <param name="token">Cancels parsing or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BlackPointCompensation_Printer_SimulatesPerceptualBlackRecipe(bool modern, CancellationToken token)
    {
        const float ModernCyan = 17F / byte.MaxValue;
        const float LegacyCyan = 16F / byte.MaxValue;
        const float ModernBlack = 129F / byte.MaxValue;
        const float LegacyBlack = 128F / byte.MaxValue;
        var bytes = IccOutputTestProfile.Create(modern, wide: true, lab: true, IccDeviceSpace.InkChannels);
        var profile = IccProfile.Read(bytes, token);
        var input = IccLookupTransform.Read(profile, token);
        var black = input.ToXyz([modern ? ModernCyan * ModernCyan : LegacyCyan, 0, 0, modern ? ModernBlack : LegacyBlack], token);
        var mapping = IccProfileConnectionSpaceAdjustment.BlackPointCompensation(profile, IccLookupIntent.RelativeColorimetric, 0, token);
        await Assert.That(Math.Abs(mapping.Apply(black).Y) < Tolerance).IsTrue();
    }

    /// <summary>Falls back to device vertices for an ICC profile with no reverse cyan-magenta-yellow-black transformation.</summary>
    /// <param name="token">Cancels parsing or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Source_WithoutOutputTag_SelectsDarkestDeviceVertex(CancellationToken token)
    {
        var bytes = IccLookupTestInput.Create(wide: true, lab: true);
        var profile = IccProfile.Read(bytes, token);
        var input = IccLookupTransform.Read(profile, token);
        var expected = input.ToXyz([0, 0, 0, 0], token).Y;
        var actual = IccBlackPoint.Source(profile, IccLookupIntent.RelativeColorimetric, token);
        await Assert.That(Math.Abs(actual - expected) < Tolerance).IsTrue();
    }

    /// <summary>Chooses the brighter device code as black when all three transfer curves are inverted.</summary>
    /// <param name="token">Cancels profile writing or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Source_InverseMatrixTones_SelectsHighDeviceCodes(CancellationToken token)
    {
        const ushort Black = 0x2000;
        ushort[] curve = [ushort.MaxValue, Black];
        IccRedGreenBlueDisplayProfile description = new(
            "Inverse test",
            string.Empty,
            DateTimeOffset.UnixEpoch,
            new(IccLookupProfileConnectionSpace.WhiteX, 1, IccLookupProfileConnectionSpace.WhiteZ),
            new(new(IccLookupProfileConnectionSpace.WhiteX, 0, 0), curve),
            new(new(0, 1, 0), curve),
            new(new(0, 0, IccLookupProfileConnectionSpace.WhiteZ), curve));
        var writer = new ArrayBufferWriter<byte>();
        IccProfileEncoder.Encode(description, writer, token);
        var profile = IccProfile.Read(writer.WrittenSpan, token);
        var captured = IccBlackPoint.Source(profile, IccLookupIntent.RelativeColorimetric, token);
        await Assert.That(Math.Abs(captured - (Black / (double)ushort.MaxValue)) < Tolerance).IsTrue();
    }

    /// <summary>Disables compensation before attempting to estimate black for absolute colorimetry.</summary>
    /// <param name="token">Cancels evaluation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BlackPointCompensation_AbsoluteColorimetry_DoesNotEstimate(CancellationToken token)
    {
        var adjustment = IccProfileConnectionSpaceAdjustment.BlackPointCompensation(default, IccLookupIntent.AbsoluteColorimetric, 0, token);
        await Assert.That(adjustment.IsIdentity).IsTrue();
    }

    /// <summary>Supplies a neutral lab black in the encoded input domain instead of zeroing all three codes.</summary>
    /// <param name="token">Cancels parsing or evaluation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Source_LabDevice_UsesNeutralBlack(CancellationToken token)
    {
        const int ColorSpace = 16;
        var bytes = IccOutputTestProfile.CreateBOnly(lab: true);
        "Lab "u8.CopyTo(bytes.AsSpan(ColorSpace));
        "A2B0"u8.CopyTo(bytes.AsSpan(IccTagTable.EntriesOffset));
        "mAB "u8.CopyTo(bytes.AsSpan(IccLookupTestInput.TagOffset + IccTagTable.EntryBytes));
        var profile = IccProfile.Read(bytes, token);
        await Assert.That(IccBlackPoint.Source(profile, IccLookupIntent.RelativeColorimetric, token)).IsEqualTo(0.0);
    }
}
