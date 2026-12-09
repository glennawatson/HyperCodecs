// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks rejection of invalid DQT values by the JPEG decoder.</summary>
public sealed class JpegQuantisationTests
{
    /// <summary>Checks both byte order and zigzag placement of sixteen-bit table entries.</summary>
    /// <returns>A task that completes after checking the wide table.</returns>
    [Test]
    public async Task Define_WideTable_ReordersBigEndianEntries()
    {
        const int ExtendedPrecision = 12;
        const int FirstEntry = 0x100;
        const int Steps = JpegDiscreteCosineTransformOrder.Coefficients;
        var segment = new byte[1 + (Steps * sizeof(ushort))];
        var tables = new ushort[JpegQuantisation.TableCount * Steps];
        segment[0] = 0x10;
        for (var index = 0; index < Steps; index++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(1 + (index * sizeof(ushort))), (ushort)(FirstEntry + index));
        }

        JpegQuantisation.Define(segment, tables, ExtendedPrecision, protectedTables: 0);
        for (var index = 0; index < Steps; index++)
        {
            await Assert.That(tables[JpegDiscreteCosineTransformOrder.Zigzag[index]]).IsEqualTo((ushort)(FirstEntry + index));
        }
    }

    /// <summary>Checks invalid table or precision fields and incomplete table length.</summary>
    /// <param name="selector">The DQT entry width and table identifier byte.</param>
    /// <returns>A task that completes once the invalid table is rejected.</returns>
    [Test]
    [Arguments(0x04)]
    [Arguments(0x10)]
    [Arguments(0x20)]
    [Arguments(0)]
    public async Task Define_InvalidDefinition_ThrowsInvalidData(byte selector)
    {
        const int BytePrecision = 8;
        var tables = new ushort[JpegQuantisation.TableCount * JpegDiscreteCosineTransformOrder.Coefficients];
        await Assert.That(() => JpegQuantisation.Define([selector], tables, BytePrecision, protectedTables: 0)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that zero cannot be used as a quantisation step.</summary>
    /// <returns>A task that completes when the invalid table is rejected.</returns>
    [Test]
    public async Task Define_TableWithZeroEntry_ThrowsInvalidData()
    {
        const int ExtendedPrecision = 12;
        var tables = new ushort[JpegQuantisation.TableCount * JpegDiscreteCosineTransformOrder.Coefficients];
        var segment = new byte[1 + JpegDiscreteCosineTransformOrder.Coefficients];
        await Assert.That(() => JpegQuantisation.Define(segment, tables, ExtendedPrecision, protectedTables: 0)).Throws<InvalidDataException>();
    }
}
