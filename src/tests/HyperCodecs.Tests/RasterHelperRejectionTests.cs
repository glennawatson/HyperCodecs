// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks rejections in the PDF predictor, Exif field and format sniffing helpers.</summary>
public sealed class RasterHelperRejectionTests
{
    /// <summary>The length of a probe that matches no image signature.</summary>
    private const int ProbeBytes = 64;

    /// <summary>A PNG row tag that PNG does not define.</summary>
    private const byte UndefinedTag = 9;

    /// <summary>The columns used by the predictor fixtures.</summary>
    private const int Columns = 4;

    /// <summary>The row an unknown tag leaves unchanged.</summary>
    private static readonly byte[] CopiedRow = [1, 0x02, 0x03, 0x04];

    /// <summary>Rejects predictors that are not defined for PDF.</summary>
    /// <param name="predictor">The predictor value.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments((int)PdfImagePredictor.Unspecified)]
    [Arguments(0x05)]
    [Arguments(0x14)]
    public async Task Create_UnknownPredictor_Throws(int predictor) =>
        await Assert.That(() => PdfPredictorLayout.Create(new((PdfImagePredictor)predictor, Columns, 1, 0x08))).Throws<ArgumentOutOfRangeException>();

    /// <summary>Accepts every component depth that PDF defines and rejects the rest.</summary>
    /// <param name="bits">The bits per component.</param>
    /// <param name="valid">Whether the depth is allowed.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(1, true)]
    [Arguments(0x02, true)]
    [Arguments(0x04, true)]
    [Arguments(0x08, true)]
    [Arguments(0x10, true)]
    [Arguments(0x03, false)]
    [Arguments(0, false)]
    [Arguments(0x20, false)]
    public async Task Create_ComponentDepth_IsChecked(int bits, bool valid)
    {
        if (valid)
        {
            await Assert.That(PdfPredictorLayout.Create(new(PdfImagePredictor.PngUp, Columns, 1, bits)).RowBytes).IsGreaterThan(0);
        }
        else
        {
            await Assert.That(() => PdfPredictorLayout.Create(new(PdfImagePredictor.PngUp, Columns, 1, bits))).Throws<ArgumentOutOfRangeException>();
        }
    }

    /// <summary>Rejects an unknown PNG row tag when unknown tags are not allowed.</summary>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_UnknownRowTag_Throws(CancellationToken token) =>
        await Assert.That(() => PdfPngRowDecoder.Decode([UndefinedTag, 0, 0, 0, 0], new byte[Columns], new byte[Columns], 1, allowUnknownFilters: false, token))
            .Throws<InvalidDataException>();

    /// <summary>Treats an unknown PNG row tag as unfiltered when the caller allows it.</summary>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_UnknownRowTagAllowed_CopiesTheRow(CancellationToken token)
    {
        var target = new byte[Columns];
        PdfPngRowDecoder.Decode([UndefinedTag, 1, 0x02, 0x03, 0x04], target, new byte[Columns], 1, allowUnknownFilters: true, token);
        await Assert.That(target.AsSpan().SequenceEqual(CopiedRow)).IsTrue();
    }

    /// <summary>Rejects data that is none of the known image formats.</summary>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task GetSize_UnknownFormat_Throws(CancellationToken token)
    {
        await Assert.That(() => ImageDecoders.GetSize(new byte[ProbeBytes], token)).Throws<Exception>();
        await Assert.That(() => ImageDecoders.Decode(new byte[ProbeBytes], new byte[ProbeBytes], token)).Throws<Exception>();
    }

    /// <summary>Rejects reading a floating-point Exif field as an unsigned integer.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task GetUnsignedValue_RationalField_Throws()
    {
        var field = new ExifField(ExifFieldType.Rational, 1, new byte[sizeof(ulong)], true);
        await Assert.That(() => field.GetUnsignedValue(0)).Throws<InvalidOperationException>();
    }
}
