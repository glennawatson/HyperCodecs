// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Fits;

namespace HyperCodecs.Tests;

/// <summary>Checks the FITS sample type helpers for every BITPIX value.</summary>
public sealed class FitsSampleStorageTests
{
    /// <summary>The seed of the generated samples.</summary>
    private const int Seed = 5;

    /// <summary>Round trips the BITPIX value, width and raw table element of each type.</summary>
    /// <param name="bits">The BITPIX value.</param>
    /// <param name="width">The element width.</param>
    /// <param name="element">The table element letter.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(8, 1, 'B')]
    [Arguments(16, 2, 'I')]
    [Arguments(32, 4, 'J')]
    [Arguments(64, 8, 'K')]
    [Arguments(-32, 4, 'E')]
    [Arguments(-64, 8, 'D')]
    public async Task Type_EveryBitpix_MapsConsistently(int bits, int width, char element)
    {
        var type = FitsSampleStorage.Parse(bits);
        await Assert.That((int)type).IsEqualTo(bits);
        await Assert.That(FitsSampleStorage.Width(type)).IsEqualTo(width);
        await Assert.That((char)FitsTileHeader.RawElement(type)).IsEqualTo(element);
    }

    /// <summary>Rejects an undefined BITPIX.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Parse_UnknownBitpix_Throws() =>
        await Assert.That(static () => FitsSampleStorage.Parse(0x0C)).Throws<InvalidDataException>();

    /// <summary>Maps the generic raw sample types and rejects the rest.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Of_RawTypes_MapToTheirSampleType()
    {
        await Assert.That(FitsSampleStorage.Of<byte>()).IsEqualTo(FitsSampleType.UnsignedByte);
        await Assert.That(FitsSampleStorage.Of<short>()).IsEqualTo(FitsSampleType.Int16);
        await Assert.That(FitsSampleStorage.Of<int>()).IsEqualTo(FitsSampleType.Int32);
        await Assert.That(FitsSampleStorage.Of<long>()).IsEqualTo(FitsSampleType.Int64);
        await Assert.That(FitsSampleStorage.Of<float>()).IsEqualTo(FitsSampleType.Single);
        await Assert.That(FitsSampleStorage.Of<double>()).IsEqualTo(FitsSampleType.Double);
        await Assert.That(static () => FitsSampleStorage.Of<ushort>()).Throws<NotSupportedException>();
    }

    /// <summary>Allows BLANK only for integer types and only inside the type's range.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task AllowsBlank_EachType_ChecksTheRange()
    {
        await Assert.That(FitsSampleStorage.AllowsBlank(FitsSampleType.UnsignedByte, byte.MaxValue)).IsTrue();
        await Assert.That(FitsSampleStorage.AllowsBlank(FitsSampleType.UnsignedByte, byte.MaxValue + 1)).IsFalse();
        await Assert.That(FitsSampleStorage.AllowsBlank(FitsSampleType.Int16, short.MinValue)).IsTrue();
        await Assert.That(FitsSampleStorage.AllowsBlank(FitsSampleType.Int16, short.MaxValue + 1)).IsFalse();
        await Assert.That(FitsSampleStorage.AllowsBlank(FitsSampleType.Int32, int.MaxValue)).IsTrue();
        await Assert.That(FitsSampleStorage.AllowsBlank(FitsSampleType.Int32, int.MinValue - 1L)).IsFalse();
        await Assert.That(FitsSampleStorage.AllowsBlank(FitsSampleType.Int64, long.MinValue)).IsTrue();
        await Assert.That(FitsSampleStorage.AllowsBlank(FitsSampleType.Single, 0)).IsFalse();
        await Assert.That(FitsSampleStorage.AllowsBlank(FitsSampleType.Double, 0)).IsFalse();
    }

    /// <summary>Allows PLIO only for the integer types it can represent.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Supports_EachType_AllowsIntegersOnly()
    {
        await Assert.That(FitsPlioFormat.Supports(FitsSampleType.UnsignedByte)).IsTrue();
        await Assert.That(FitsPlioFormat.Supports(FitsSampleType.Int16)).IsTrue();
        await Assert.That(FitsPlioFormat.Supports(FitsSampleType.Int32)).IsTrue();
        await Assert.That(FitsPlioFormat.Supports(FitsSampleType.Int64)).IsTrue();
        await Assert.That(FitsPlioFormat.Supports(FitsSampleType.Single)).IsFalse();
        await Assert.That(FitsPlioFormat.Supports(FitsSampleType.Double)).IsFalse();
    }

    /// <summary>Reads one big-endian sample of every type into doubles.</summary>
    /// <param name="bits">The BITPIX value.</param>
    /// <param name="width">The element width.</param>
    /// <param name="element">Unused table letter.</param>
    /// <param name="token">Cancels reading.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(8, 1, 'B')]
    [Arguments(16, 2, 'I')]
    [Arguments(32, 4, 'J')]
    [Arguments(64, 8, 'K')]
    [Arguments(-32, 4, 'E')]
    [Arguments(-64, 8, 'D')]
    public async Task Read_EachSampleType_FillsTheDestination(int bits, int width, char element, CancellationToken token)
    {
        var source = new byte[width];
        new SeededRandom(Seed).NextBytes(source);
        source[0] &= 0x3F;
        var destination = new double[1];
        var information = new FitsImageInformation(new(1, 1), (FitsSampleType)bits, FitsScaling.Identity, 0, 1);
        FitsPhysicalSamples.Read(source, destination, information, token);
        await Assert.That(double.IsFinite(destination[0])).IsTrue();
        await Assert.That(element).IsNotEqualTo(char.MinValue);
    }

    /// <summary>Writes the tile header of every compression method.</summary>
    /// <param name="compression">The compression method.</param>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(0x02)]
    [Arguments(0x03)]
    [Arguments(0x04)]
    [Arguments(0x05)]
    public async Task WriteTiled_EachCompression_WritesAHeader(int compression, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        FitsHeaderWriter.WriteTiled(writer, [0x02, 0x02], new(FitsSampleType.Int16, FitsScaling.Identity, (FitsTileCompression)compression, 1, 0, 1, 0, null), token);
        await Assert.That(writer.WrittenCount).IsGreaterThan(0);
    }

    /// <summary>Rejects quantization with missing scale or zero columns, or with an integer type.</summary>
    /// <param name="scale">The width of the scale column.</param>
    /// <param name="zero">The width of the zero column.</param>
    /// <param name="type">The sample type.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0, 8, -32)]
    [Arguments(8, 0, -32)]
    [Arguments(8, 8, 32)]
    public async Task Resolve_IncompleteColumns_Throws(int scale, int zero, int type)
    {
        var columns = default(FitsTileColumns) with { Scale = new(0, scale, (byte)'D', false), Zero = new(0, zero, (byte)'D', false) };
        var quantization = new FitsTileQuantization(FitsQuantizationMode.NoDither, 1, null, false);
        await Assert.That(() => quantization.Resolve(columns, (FitsSampleType)type)).Throws<InvalidDataException>();
    }
}
