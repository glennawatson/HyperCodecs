// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Tests how the macroblock type of a predicted H.263 picture is read.</summary>
public sealed class H263MacroblockTests
{
    /// <summary>The source format code of QCIF.</summary>
    private const int QcifCode = 2;

    /// <summary>The code of a four-vector macroblock that carries a quantizer change.</summary>
    private const int FourVectorsWithQuantizer = H263PictureCodes.FourVectorsWithQuantizerOffset;

    /// <summary>The code of a four-vector macroblock.</summary>
    private const int FourVectors = 8;

    /// <summary>The bytes of room for the code.</summary>
    private const int Room = 8;

    /// <summary>Checks that a four-vector macroblock with a quantizer change is refused when the header is not an extended one.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_FourVectorsWithQuantizerInTheFixedHeader_ThrowsInvalidData() =>
        await Assert.That(static () => Read(true, FourVectorsWithQuantizer)).ThrowsExactly<InvalidDataException>();

    /// <summary>Checks that a four-vector macroblock is refused when advanced prediction and deblocking are off.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_FourVectorsWithoutAdvancedPrediction_ThrowsInvalidData() =>
        await Assert.That(static () => Read(false, FourVectors)).ThrowsExactly<InvalidDataException>();

    /// <summary>Checks that a four-vector macroblock is read when advanced prediction is on.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_FourVectorsWithAdvancedPrediction_GivesTheMode() =>
        await Assert.That(Read(true, FourVectors).Mode).IsEqualTo(H263MacroblockMode.InterWithFourVectors);

    /// <summary>Checks that every macroblock type of a predicted picture gives its mode.</summary>
    /// <param name="code">The index of the code in the macroblock type table.</param>
    /// <param name="expected">The mode the code stands for.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, (int)H263MacroblockMode.Inter)]
    [Arguments(4, (int)H263MacroblockMode.InterWithQuantizer)]
    [Arguments(12, (int)H263MacroblockMode.Intra)]
    [Arguments(16, (int)H263MacroblockMode.IntraWithQuantizer)]
    public async Task Read_EachMacroblockType_GivesItsMode(int code, int expected) =>
        await Assert.That((int)Read(false, code).Mode).IsEqualTo(expected);

    /// <summary>Reads a predicted macroblock type from a single code.</summary>
    /// <param name="advanced">Whether advanced prediction is on.</param>
    /// <param name="code">The index of the code in the macroblock type table.</param>
    /// <returns>The macroblock.</returns>
    private static H263Macroblock Read(bool advanced, int code)
    {
        Span<byte> buffer = stackalloc byte[Room];
        var writer = new MostSignificantBitWriter(buffer);
        writer.Write(0, 1);
        writer.Write(H263PictureCodes.PredictedBlockCodes[code], H263PictureCodes.PredictedBlockLengths[code]);
        writer.Write(H263PictureCodes.LumaPatternCodes[0], H263PictureCodes.LumaPatternLengths[0]);
        _ = writer.Complete();
        var bits = new MostSignificantBitReader(buffer);
        var options = new H263ExtendedOptions(H263SourceFormat.FromCode(QcifCode), H263MotionMode.Bounded, 0) { UsesAdvancedPrediction = advanced };
        var quantizer = 1;
        return H263Macroblock.Read(ref bits, true, options, ref quantizer);
    }
}
