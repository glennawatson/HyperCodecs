// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using Scan = HyperCodecs.Tests.CcittDamagedPageInput.Scan;

namespace HyperCodecs.Tests;

/// <summary>Checks the PDF damaged-row budget, EOL resynchronization and replacement samples.</summary>
public sealed class CcittDamagedPageTests
{
    /// <summary>Verifies copying a good preceding row and using white after two consecutive errors.</summary>
    /// <param name="align">Whether row starts are aligned.</param>
    /// <param name="blackIsOne">The destination bit polarity.</param>
    /// <param name="token">Cancels fax decoding.</param>
    /// <returns>The row count, substitutions, and unused row assertions.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, true)]
    public async Task DecodePdf_ConsecutiveDamage_UsesPreviousGoodRowThenWhite(bool align, bool blackIsOne, CancellationToken token)
    {
        const int Width = 9;
        const int Capacity = 9;
        const int Damage = 3;
        const int Mixed = 2;
        const byte Untouched = 0xB7;
        Scan[] scans = [Scan.Black, Scan.DamagedAfterSample, Scan.ReferToBlack, Scan.Damaged, Scan.DamagedAfterSample, Scan.ReferToWhite];
        var options = new CcittPdfFaxOptions(new(Width, Capacity), Mixed, true, align, true, blackIsOne) { DamagedRowsBeforeError = Damage };
        var source = CcittDamagedPageInput.Encode(scans, options, token);
        var output = new byte[options.PackedByteCount];
        output.AsSpan().Fill(Untouched);
        var rows = CcittFax.DecodePdf(source, output, options, token);
        var expected = blackIsOne ? "FF80FF80FF80FF8000000000B7B7B7B7B7B7" : "0000000000000000FF80FF80B7B7B7B7B7B7";

        await Assert.That(rows).IsEqualTo(scans.Length);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(expected);
    }

    /// <summary>Checks the first damaged line and the first RTC code consumed recovering the final line.</summary>
    /// <param name="token">Cancels fax decoding.</param>
    /// <returns>The complete raster and its end marker assertions.</returns>
    [Test]
    public async Task DecodePdf_DamagedFirstAndLastRows_RecoversBeforeRtc(CancellationToken token)
    {
        const int Width = 8;
        const int Height = 3;
        const int Damage = 2;
        Scan[] scans = [Scan.Damaged, Scan.Black, Scan.Damaged];
        var options = new CcittPdfFaxOptions(new(Width, Height), 0, true, true, true, false) { DamagedRowsBeforeError = Damage };
        var source = CcittDamagedPageInput.Encode(scans, options, token);
        var output = new byte[options.PackedByteCount];
        var rows = CcittFax.DecodePdf(source, output, options, token);

        await Assert.That(rows).IsEqualTo(Height);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("FF0000");
    }

    /// <summary>Checks that recovery after a missing delimiter charges the same total error budget.</summary>
    /// <param name="token">Cancels fax decoding.</param>
    /// <returns>The budget exhaustion and output assertions.</returns>
    [Test]
    public async Task DecodePdf_SeparateErrors_BudgetIsTotalNotConsecutive(CancellationToken token)
    {
        const int Width = 8;
        const int Height = 4;
        const int Damage = 2;
        var strict = new CcittPdfFaxOptions(new(Width, Height), 0, true, false, true, true);
        var source = CcittDamagedPageInput.Encode([Scan.Black, Scan.MissingMarker, Scan.White, Scan.Damaged], strict, token);
        var output = new byte[Height];
        var one = strict with { DamagedRowsBeforeError = 1 };
        var two = strict with { DamagedRowsBeforeError = Damage };

        await Assert.That(() => CcittFax.DecodePdf(source, output, strict, token)).Throws<InvalidDataException>();
        await Assert.That(() => CcittFax.DecodePdf(source, output, one, token)).Throws<InvalidDataException>();
        await Assert.That(CcittFax.DecodePdf(source, output, two, token)).IsEqualTo(Height);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("FFFF0000");
    }

    /// <summary>Checks that recovery needs an applicable coding scheme and a complete next delimiter.</summary>
    /// <param name="token">Cancels fax decoding.</param>
    /// <returns>The invalid options and malformed stream assertions.</returns>
    [Test]
    public async Task DecodePdf_NoSynchronizationOpportunity_RejectsDamage(CancellationToken token)
    {
        const int Width = 8;
        var options = new CcittPdfFaxOptions(new(Width, 1), 0, true, false, false, false) { DamagedRowsBeforeError = 1 };
        var source = CcittDamagedPageInput.Encode([Scan.Damaged], options, token);
        var recoverable = CcittDamagedPageInput.Encode([Scan.Damaged, Scan.Black], options, token);
        byte[] badGroup4 = [0x00, 0x10, 0x00, 0x02];
        var output = new byte[1];
        await Assert.That(() => CcittFax.DecodePdf(source, output, options, token)).Throws<InvalidDataException>();
        await Assert.That(() => CcittFax.DecodePdf(source, output, options with { DamagedRowsBeforeError = -1 }, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => CcittFax.DecodePdf(badGroup4, output, options with { EncodingScheme = -1 }, token)).Throws<InvalidDataException>();
        await Assert.That(() => CcittFax.DecodePdf(recoverable, output, options with { EndOfLine = false }, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a damaged row is replaced by the previous row when the stream has no end-of-block marker.</summary>
    /// <param name="token">Cancels fax decoding.</param>
    /// <returns>The row count and raster assertions.</returns>
    [Test]
    public async Task DecodePdf_DamagedRowWithoutBlockEnd_RepeatsThePreviousRow(CancellationToken token)
    {
        const int Width = 8;
        const int Height = 3;
        const int Damage = 2;
        var options = new CcittPdfFaxOptions(new(Width, Height), 0, true, false, false, false) { DamagedRowsBeforeError = Damage };
        var source = CcittDamagedPageInput.Encode([Scan.Black, Scan.Damaged, Scan.White], options, token);
        var output = new byte[Height];
        var rows = CcittFax.DecodePdf(source, output, options, token);
        await Assert.That(rows).IsEqualTo(Height);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("0000FF");
    }

    /// <summary>Checks that compatible reading replaces a damaged row when another end-of-line code follows it.</summary>
    /// <param name="token">Cancels fax decoding.</param>
    /// <returns>The row count and raster assertions.</returns>
    [Test]
    public async Task DecodePdf_CompatibleDamagedRowBeforeEndOfLine_RepeatsThePreviousRow(CancellationToken token)
    {
        const int Width = 8;
        const int Height = 3;
        var options = new CcittPdfFaxOptions(new(Width, Height), 0, true, false, false, false);
        var source = CcittDamagedPageInput.Encode([Scan.Black, Scan.Damaged, Scan.White], options, token);
        var output = new byte[Height];
        var rows = CcittFax.DecodePdf(source, output, options, CcittPdfFaxReadMode.Compatible, token);
        await Assert.That(rows).IsEqualTo(Height);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("0000FF");
    }

    /// <summary>Exercises generated sequences of damaged and intact lines in both polarities.</summary>
    /// <param name="token">Cancels the generated cases.</param>
    [Test]
    public void DecodePdf_GeneratedDamage_PreservesIntactRows(CancellationToken token)
    {
        const int MaximumWidth = 201;
        const int MaximumRows = 17;
        const int Cases = 160;
        Gen.Select(
                Gen.Int[1, MaximumWidth],
                Gen.Int[1, MaximumRows],
                Gen.Bool,
                Gen.Bool,
                Gen.Int,
                static (width, height, align, black, seed) => new Sample(new(width, height), align, black, seed))
            .Sample(sample => Verify(sample, token), iter: Cases, threads: 1);
    }

    /// <summary>Builds expected white or black rows from the chosen damage pattern before decoding.</summary>
    /// <param name="sample">The generated geometry, options and seed.</param>
    /// <param name="token">Cancels the test case.</param>
    /// <returns>True if the decoded pixels and decoded row count agree.</returns>
    private static bool Verify(Sample sample, CancellationToken token)
    {
        var (size, align, black, seed) = sample;
        var options = new CcittPdfFaxOptions(size, 0, true, align, true, black) { DamagedRowsBeforeError = size.Height };
        var stride = options.Layout.RowBytes;
        var output = new byte[options.PackedByteCount];
        var expected = new byte[output.Length];
        var noise = new byte[size.Height];
        var scans = new Scan[size.Height];
        new SeededRandom(seed).NextBytes(noise);
        var previousDamaged = true;
        var fillBlack = false;
        const int Choices = 3;
        var mask = (byte)(byte.MaxValue << (-size.Width & FaxBits.ByteMask));
        for (var index = 0; index < scans.Length; index++)
        {
            var scan = (Scan)(noise[index] % Choices);
            scans[index] = scan;
            fillBlack = scan == Scan.Damaged ? !previousDamaged && fillBlack : scan == Scan.Black;
            previousDamaged = scan == Scan.Damaged;
            if (fillBlack != black)
            {
                continue;
            }

            var line = expected.AsSpan(index * stride, stride);
            line.Fill(byte.MaxValue);
            line[^1] = mask;
        }

        var encoded = CcittDamagedPageInput.Encode(scans, options, token);
        var actualRows = CcittFax.DecodePdf(encoded, output, options, token);
        return actualRows == scans.Length && expected.AsSpan().SequenceEqual(output);
    }

    /// <summary>A generated marked Group 3 workload.</summary>
    /// <param name="Size">The visible width and height.</param>
    /// <param name="Align">Whether to align each row.</param>
    /// <param name="Black">Whether one means black.</param>
    /// <param name="Seed">The seed for line selection.</param>
    private readonly record struct Sample(ImageSize Size, bool Align, bool Black, int Seed);
}
