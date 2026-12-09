// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks that the unary and Exp-Golomb parts of arithmetic coded syntax stop when data would keep them going.</summary>
public sealed class H264CabacBinarizationLimitTests
{
    /// <summary>The bytes of data the engines read.</summary>
    private const int DataLength = 256;

    /// <summary>The context byte of the most probable symbol 1 in the least skewed state.</summary>
    private const byte ProbableOne = 1;

    /// <summary>The order of the Exp-Golomb code the full engine reads.</summary>
    private const int Order = 3;

    /// <summary>Checks that a reference index of endless 1 bins is refused by the fast engine.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FastReferenceIndex_OfEndlessOnes_Throws() =>
        await Assert.That(static () => ReadFastReferenceIndex(new byte[DataLength])).Throws<InvalidDataException>();

    /// <summary>Checks that a motion vector difference suffix of endless 1 bins is refused by the fast engine.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FastMotionVectorSuffix_OfEndlessOnes_Throws() =>
        await Assert.That(static () => ReadFastSuffix(Ones())).Throws<InvalidDataException>();

    /// <summary>Checks that a reference index of endless 1 bins is refused by the full engine.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FullReferenceIndex_OfEndlessOnes_Throws()
    {
        var entropy = new H264FullContextAdaptiveBinaryArithmeticCoding();
        entropy.Engine.Start(new byte[DataLength], DataLength, 0);
        Array.Fill(entropy.Engine.Contexts, ProbableOne);
        await Assert.That(entropy.ReadReferenceIndexTail).Throws<InvalidDataException>();
    }

    /// <summary>Checks that an Exp-Golomb suffix of endless 1 bins is refused by the full engine, and that one of 0 bins is read as zero.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FullExponentialGolomb_OfEndlessOnes_Throws_AndOfZerosIsZero()
    {
        var endless = new H264FullContextAdaptiveBinaryArithmeticCoding();
        endless.Engine.Start(Ones(), DataLength, 0);
        await Assert.That(() => endless.ReadExponentialGolomb(Order)).Throws<InvalidDataException>();
        var zeros = new H264FullContextAdaptiveBinaryArithmeticCoding();
        zeros.Engine.Start(new byte[DataLength], DataLength, 0);
        await Assert.That(zeros.ReadExponentialGolomb(Order)).IsEqualTo(0);
    }

    /// <summary>Makes data of all ones, which a bypass bin reads as 1 over and over.</summary>
    /// <returns>The data.</returns>
    private static byte[] Ones()
    {
        var data = new byte[DataLength];
        Array.Fill(data, byte.MaxValue);
        return data;
    }

    /// <summary>Reads a reference index from the fast engine.</summary>
    /// <param name="data">The data.</param>
    private static void ReadFastReferenceIndex(byte[] data)
    {
        var contexts = new byte[H264ContextAdaptiveBinaryArithmeticCodingContexts.Count];
        Array.Fill(contexts, ProbableOne);
        var engine = new CabacEngine(data, 0, contexts);
        _ = H264ContextAdaptiveBinaryArithmeticCodingInter.ReadReferenceIndex(ref engine, 0);
    }

    /// <summary>Reads a motion vector difference suffix from the fast engine.</summary>
    /// <param name="data">The data.</param>
    private static void ReadFastSuffix(byte[] data)
    {
        var contexts = new byte[H264ContextAdaptiveBinaryArithmeticCodingContexts.Count];
        var engine = new CabacEngine(data, 0, contexts);
        _ = H264ContextAdaptiveBinaryArithmeticCodingInter.ReadSuffix(ref engine);
    }
}
