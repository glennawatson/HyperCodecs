// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks that JBIG2 dictionaries restore only the bitmap contexts of the final dictionary reference.</summary>
public sealed class Jbig2DictionaryContextTests
{
    /// <summary>Checks the decoded pixels for both independent consumers and a retained chain.</summary>
    /// <param name="coding">The symbol bitmap coding mode.</param>
    /// <param name="path">The use and reference order of the second consumer.</param>
    /// <param name="template">Selects the compact refinement template or the wide generic template.</param>
    /// <param name="global">Whether the first dictionary is in the separate PDF globals stream.</param>
    /// <param name="token">Cancels fixture construction and decoding.</param>
    /// <returns>The exact packed raster assertion.</returns>
    [Test]
    [Arguments(0, 0, true, false)]
    [Arguments(0, 1, false, true)]
    [Arguments(0, 2, true, true)]
    [Arguments(1, 0, true, false)]
    [Arguments(1, 1, false, true)]
    [Arguments(1, 2, false, false)]
    [Arguments(2, 0, true, false)]
    [Arguments(2, 1, false, true)]
    [Arguments(2, 2, false, false)]
    public async Task Decode_CompatibleRetainedStatistics_MatchesIndependentPixels(int coding, int path, bool template, bool global, CancellationToken token)
    {
        const int Training = 5;
        var mode = (Jbig2DictionaryContextInput.Coding)coding;
        var options = GetOptions(mode, Training, 0, template) with
        {
            Path = (Jbig2DictionaryContextInput.References)path,
            Custom = mode == Jbig2DictionaryContextInput.Coding.Huffman,
            Global = global,
        };
        await Assert.That(Matches(Jbig2DictionaryContextInput.Build(options, token), token)).IsTrue();
    }

    /// <summary>Rejects imports whose predecessor did not retain bitmap contexts.</summary>
    /// <param name="token">Cancels fixture construction and decoding.</param>
    /// <returns>The rejection assertion.</returns>
    [Test]
    public async Task Decode_UnretainedSource_RejectsTheContextReference(CancellationToken token)
    {
        const int Training = 6;
        var options = GetOptions(Jbig2DictionaryContextInput.Coding.Huffman, Training, 0, true);
        var input = Jbig2DictionaryContextInput.Build(options, token);
        ClearFlag(input.Globals, Jbig2DictionaryContextInput.TrainingNumber, Jbig2DictionaryContextInput.RetainsContexts, token);
        await Assert.That(() => Matches(input, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a missing last snapshot instead of taking a compatible earlier one.</summary>
    /// <param name="token">Cancels fixture construction and decoding.</param>
    /// <returns>The last-reference validation assertion.</returns>
    [Test]
    public async Task Decode_LastReferenceDidNotRetainContexts_DoesNotFallBack(CancellationToken token)
    {
        const int Training = 5;
        var options = GetOptions(Jbig2DictionaryContextInput.Coding.Huffman, Training, 0, true) with { Path = Jbig2DictionaryContextInput.References.Reverse };
        var input = Jbig2DictionaryContextInput.Build(options, token);
        var references = FindDictionary(input.Page, Jbig2DictionaryContextInput.LastNumber, token).ReferenceOffset;
        input.Page[references] = Jbig2DictionaryContextInput.TrainingNumber;
        input.Page[references + 1] = Jbig2DictionaryContextInput.FirstNumber;
        await Assert.That(() => Matches(input, token)).Throws<InvalidDataException>().WithMessageContaining("did not retain compatible bitmap contexts");
    }

    /// <summary>Uses inherited refinement probabilities in a two-instance arithmetic aggregate.</summary>
    /// <param name="compact">Whether the refinement template uses ten pixels.</param>
    /// <param name="token">Cancels fixture construction and decoding.</param>
    /// <returns>The exact composite pixel assertion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_ArithmeticAggregateUsesRetainedContexts_ComposesBothComponents(bool compact, CancellationToken token)
    {
        const int Training = 6;
        var options = GetOptions(Jbig2DictionaryContextInput.Coding.Refinement, Training, 0, compact) with
        {
            Path = Jbig2DictionaryContextInput.References.Chain,
            Composite = true,
            Global = true,
        };
        await Assert.That(Matches(Jbig2DictionaryContextInput.Build(options, token), token)).IsTrue();
    }

    /// <summary>Rejects a dictionary when its export count exceeds its imported and new symbols.</summary>
    /// <returns>The invalid count assertion.</returns>
    [Test]
    public async Task Read_DictionaryDeclaresMoreExportsThanSymbols_RejectsTheHeader()
    {
        var header = Convert.FromHexString("00010000000200000001");
        await Assert.That(() => DictionaryHeader.Read(header, 0)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a different adaptive coordinate even when both dictionaries use the same template number.</summary>
    /// <param name="coding">The bitmap coding mode.</param>
    /// <param name="token">Cancels fixture construction and decoding.</param>
    /// <returns>The incompatible template assertion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task Decode_IncompatibleAdaptiveCoordinates_RejectsTheContextReference(int coding, CancellationToken token)
    {
        const int Training = 5;
        var options = GetOptions((Jbig2DictionaryContextInput.Coding)coding, Training, 0, false);
        var input = Jbig2DictionaryContextInput.Build(options, token);
        var position = FindDictionary(input.Page, Jbig2DictionaryContextInput.FirstNumber, token).DataOffset;
        input.Page[position + sizeof(ushort)] = 1;
        await Assert.That(() => Matches(input, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that the supplied arithmetic bytes actually depend on retained statistics.</summary>
    /// <param name="coding">The bitmap coding mode.</param>
    /// <param name="token">Cancels fixture construction and decoding.</param>
    /// <returns>The assertion that cold decoding cannot produce the same raster.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task Decode_ColdStartInsteadOfRestore_CannotReadTheSamePixels(int coding, CancellationToken token)
    {
        const int Training = 7;
        var options = GetOptions((Jbig2DictionaryContextInput.Coding)coding, Training, 0, true);
        var input = Jbig2DictionaryContextInput.Build(options, token);
        ClearFlag(input.Page, Jbig2DictionaryContextInput.FirstNumber, Jbig2DictionaryContextInput.UsesContexts, token);
        await Assert.That(MatchesOrRejects(input, token)).IsFalse();
    }

    /// <summary>Checks context transfer across generated glyphs, templates and reference orders.</summary>
    /// <param name="token">Cancels the generated cases.</param>
    [Test]
    public void Decode_GeneratedContextChains_MatchTheirRasters(CancellationToken token)
    {
        const int Cases = 120;
        const int MaximumTraining = 12;
        const int MaximumSeed = 1023;
        Gen.Select(
                Gen.Int[0, (int)Jbig2DictionaryContextInput.Coding.Refinement],
                Gen.Int[1, MaximumTraining],
                Gen.Int[0, MaximumSeed],
                Gen.Bool,
                static (coding, count, seed, template) => GetOptions((Jbig2DictionaryContextInput.Coding)coding, count, seed, template))
            .Sample(options => Matches(Jbig2DictionaryContextInput.Build(options, token), token), iter: Cases, threads: 1);
    }

    /// <summary>Builds valid coding and reference selections for one fixture.</summary>
    /// <param name="mode">The symbol bitmap coding mode.</param>
    /// <param name="count">The number of symbols used to train the contexts.</param>
    /// <param name="seed">The initial pattern.</param>
    /// <param name="template">One of the available generic or refinement templates.</param>
    /// <returns>The fixture configuration.</returns>
    private static Jbig2DictionaryContextInputOptions GetOptions(Jbig2DictionaryContextInput.Coding mode, int count, int seed, bool template)
    {
        const int ReferencePaths = 3;
        var path = (Jbig2DictionaryContextInput.References)((uint)seed % ReferencePaths);
        return new(mode, count, seed) { Compact = template, WideGeneric = template, Path = path, Global = template };
    }

    /// <summary>Clears a flag in a known-valid test dictionary without changing its encoded bytes.</summary>
    /// <param name="page">The embedded page.</param>
    /// <param name="number">The dictionary to alter.</param>
    /// <param name="flag">The flag bit to clear.</param>
    /// <param name="token">Cancels the segment scan.</param>
    private static void ClearFlag(byte[] page, uint number, ushort flag, CancellationToken token)
    {
        var payload = page.AsSpan(FindDictionary(page, number, token).DataOffset);
        var flags = BinaryPrimitives.ReadUInt16BigEndian(payload);
        BinaryPrimitives.WriteUInt16BigEndian(payload, (ushort)(flags & ~flag));
    }

    /// <summary>Finds the flags of the named page dictionary.</summary>
    /// <param name="page">The embedded page.</param>
    /// <param name="number">The segment number.</param>
    /// <param name="token">Cancels the segment scan.</param>
    /// <returns>The dictionary descriptor.</returns>
    /// <exception cref="InvalidDataException">The intended dictionary was not written by the fixture.</exception>
    private static Jbig2Segment FindDictionary(ReadOnlySpan<byte> page, uint number, CancellationToken token)
    {
        var reader = new Jbig2SegmentReader(page, true, token);
        while (reader.TryRead(out var segment, token))
        {
            if (segment.Number == number && segment.Type == SegmentPayloads.SymbolDictionary)
            {
                return segment;
            }
        }

        throw new InvalidDataException("The expected JBIG2 dictionary was not written.");
    }

    /// <summary>Checks whether the page's packed samples exactly match the fixture oracle.</summary>
    /// <param name="input">The fixture and its expected pixels.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether the samples match.</returns>
    private static bool Matches(in Jbig2DictionaryContextFixture input, CancellationToken token)
    {
        var pixels = new byte[input.Pixels.Length];
        Jbig2Images.DecodeEmbeddedBilevel(input.Page, input.Globals, input.Size, pixels, token);
        return pixels.AsSpan().SequenceEqual(input.Pixels);
    }

    /// <summary>Checks the page after deliberately removing a required context flag.</summary>
    /// <param name="input">The mutated example.</param>
    /// <param name="token">Cancels the decode.</param>
    /// <returns>Whether the mutated page still decodes to the original samples.</returns>
    private static bool MatchesOrRejects(in Jbig2DictionaryContextFixture input, CancellationToken token)
    {
        try
        {
            return Matches(input, token);
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }
}
