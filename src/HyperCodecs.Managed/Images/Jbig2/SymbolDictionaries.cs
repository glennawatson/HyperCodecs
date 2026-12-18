// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Decodes arithmetic symbol dictionaries with direct, refined and aggregate symbols.</summary>
internal static class SymbolDictionaries
{
    /// <summary>Decodes a symbol dictionary and returns its exported symbols in identifier order.</summary>
    /// <param name="data">The dictionary payload.</param>
    /// <param name="header">The validated dictionary header.</param>
    /// <param name="symbols">The imported symbols, to which new symbols are appended.</param>
    /// <param name="storage">The owner for newly decoded symbol rentals.</param>
    /// <param name="contexts">The mutable bitmap statistics, or empty to use local zeroed statistics.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The exported symbols in dictionary order.</returns>
    internal static SymbolExports Decode(
        ReadOnlySpan<byte> data,
        in DictionaryHeader header,
        scoped ref DictionaryScratch<SymbolBitmap> symbols,
        scoped ref SymbolStorage storage,
        scoped Span<byte> contexts,
        CancellationToken cancellationToken)
    {
        Span<short> offsets = stackalloc short[GenericTemplate.MaximumPixels * sizeof(ushort)];
        var adaptive = data.Slice(sizeof(ushort), header.GenericOffsetsLength);
        var pixels = GenericTemplate.Prepare(header.GenericTemplate, adaptive, offsets);
        var prepared = offsets[..(pixels * sizeof(ushort))];
        var payload = data[header.DataOffset..];
        if (!contexts.IsEmpty)
        {
            return DecodeCore(payload, ref symbols, ref storage, header, prepared, contexts, cancellationToken);
        }

        if (header.Refinement is { } refinement)
        {
            Span<byte> local = refinement.CompactTemplate
                ? stackalloc byte[RefinementBitmaps.CompactContextCount]
                : stackalloc byte[RefinementBitmaps.ContextCount];
            local.Clear();
            return DecodeCore(payload, ref symbols, ref storage, header, prepared, local, cancellationToken);
        }

        var size = 1 << pixels;
        var buffer = ArrayPool<byte>.Shared.Rent(size);
        try
        {
            var generic = buffer.AsSpan(0, size);
            generic.Clear();
            return DecodeCore(payload, ref symbols, ref storage, header, prepared, generic, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Initializes dictionary arithmetic state and traverses the height classes in order.</summary>
    /// <param name="data">The arithmetic payload.</param>
    /// <param name="symbols">The imported and decoded symbols.</param>
    /// <param name="storage">The owner for symbol rentals.</param>
    /// <param name="header">The symbol counts and refinement settings.</param>
    /// <param name="offsets">The generic template offsets.</param>
    /// <param name="contexts">The initial bitmap contexts for the selected coding mode.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The exported symbols.</returns>
    private static SymbolExports DecodeCore(
        ReadOnlySpan<byte> data,
        scoped ref DictionaryScratch<SymbolBitmap> symbols,
        scoped ref SymbolStorage storage,
        in DictionaryHeader header,
        scoped ReadOnlySpan<short> offsets,
        scoped Span<byte> contexts,
        CancellationToken cancellationToken)
    {
        var decoder = new ArithmeticDecoder(data);
        var refined = header.Refinement.HasValue;
        Span<byte> integers = refined
            ? stackalloc byte[ArithmeticIntegers.StateCount]
            : stackalloc byte[ArithmeticIntegers.DirectDictionaryStateCount];
        integers.Clear();
        Span<byte> inlineIdentifiers = stackalloc byte[ArithmeticSymbolIdentifiers.InlineCount];
        var identifierCount = refined && symbols.Count < header.Total ? header.Total : 0;
        using var identifiers = new ArithmeticSymbolIdentifiers(identifierCount, inlineIdentifiers);
        var states = refined
            ? new DictionaryStates(identifiers, integers, [], contexts, offsets)
            : new DictionaryStates(identifiers, integers, contexts, [], offsets);
        var height = 0;
        while (symbols.Count < header.Total)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var delta = ArithmeticIntegers.ReadRequired(ref decoder, integers, IntegerContext.Height);
            height = TextArithmetic.ValidateCoordinate((long)height + delta);
            DecodeClass(ref decoder, new(height, header.Total, header.Refinement), states, ref symbols, ref storage, cancellationToken);
        }

        return ReadExports(ref decoder, symbols.Values, header.Exports, integers, cancellationToken);
    }

    /// <summary>Decodes the new symbols in one height class until its out-of-band marker.</summary>
    /// <param name="decoder">The arithmetic stream.</param>
    /// <param name="heightClass">The current height and allowed total.</param>
    /// <param name="states">The dictionary arithmetic states.</param>
    /// <param name="symbols">The symbols available to this class, extended with new symbols.</param>
    /// <param name="storage">The owner of new symbol rentals.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">The height class has no symbols or exceeds the advertised number.</exception>
    private static void DecodeClass(
        scoped ref ArithmeticDecoder decoder,
        HeightClass heightClass,
        scoped DictionaryStates states,
        scoped ref DictionaryScratch<SymbolBitmap> symbols,
        scoped ref SymbolStorage storage,
        CancellationToken cancellationToken)
    {
        var initialCount = symbols.Count;
        var width = 0;
        while (ArithmeticIntegers.Read(ref decoder, states.Integers, IntegerContext.Width) is { } delta)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (symbols.Count >= heightClass.Total)
            {
                throw new InvalidDataException("The JBIG2 height class exceeds the declared symbol count.");
            }

            width = TextArithmetic.ValidateCoordinate((long)width + delta);
            var symbolSize = new ImageSize(width, heightClass.Height);
            var next = heightClass.Refinement is { } settings
                ? DecodeAggregate(ref decoder, symbolSize, settings, states.ForText(symbols.Values), cancellationToken)
                : DecodeDirect(ref decoder, symbolSize, states, cancellationToken);
            storage.Own(next);
            symbols.Add(next);
        }

        if (symbols.Count == initialCount)
        {
            throw new InvalidDataException("The JBIG2 dictionary contains an empty height class.");
        }
    }

    /// <summary>Decodes a direct symbol with the dictionary's generic arithmetic template.</summary>
    /// <param name="decoder">The arithmetic stream.</param>
    /// <param name="size">The symbol dimensions.</param>
    /// <param name="states">The arithmetic contexts and template.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The symbol bitmap and its rental.</returns>
    private static SymbolBitmap DecodeDirect(scoped ref ArithmeticDecoder decoder, ImageSize size, scoped DictionaryStates states, CancellationToken cancellationToken)
    {
        // Only cancellation can interrupt the decoding, and a rental that is not returned to the pool is simply replaced later.
        var symbol = SymbolBitmap.Rent(size);
        symbol.Pixels.Clear();
        GenericRegions.DecodeArithmetic(ref decoder, states.Template, -1, size, symbol.Pixels, states.Generic, cancellationToken);
        return symbol;
    }

    /// <summary>Decodes one refined symbol or a composition of multiple symbol instances.</summary>
    /// <param name="decoder">The arithmetic stream.</param>
    /// <param name="size">The symbol dimensions.</param>
    /// <param name="settings">The shared refinement settings.</param>
    /// <param name="states">The available symbols and arithmetic contexts.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The symbol bitmap and its rental.</returns>
    /// <exception cref="InvalidDataException">The aggregate does not contain a symbol instance.</exception>
    private static SymbolBitmap DecodeAggregate(
        scoped ref ArithmeticDecoder decoder,
        ImageSize size,
        RefinementSettings settings,
        scoped TextStates states,
        CancellationToken cancellationToken)
    {
        var instances = ArithmeticIntegers.ReadRequired(ref decoder, states.Integers, IntegerContext.Aggregate);
        if (instances <= 0)
        {
            throw new InvalidDataException("The JBIG2 symbol aggregate is empty.");
        }

        if (instances == 1)
        {
            var original = TextArithmetic.ReadSymbol(ref decoder, states);
            var deltaX = ArithmeticIntegers.ReadRequired(ref decoder, states.Integers, IntegerContext.RefinedX);
            var deltaY = ArithmeticIntegers.ReadRequired(ref decoder, states.Integers, IntegerContext.RefinedY);
            return TextArithmetic.Refine(ref decoder, original, new(size, original.Size, deltaX, deltaY), settings, states.Refinements, cancellationToken);
        }

        // A rental that is not returned to the pool after a failure is simply replaced later.
        var bitmap = SymbolBitmap.Rent(size);
        TextArithmetic.Decode(ref decoder, TextSettings.ForAggregate(size, instances, settings), states, bitmap.Pixels, cancellationToken);
        return bitmap;
    }

    /// <summary>Reads alternating runs of skipped and exported symbols without a separate flag array.</summary>
    /// <param name="decoder">The arithmetic stream.</param>
    /// <param name="symbols">The complete symbol list.</param>
    /// <param name="exportCount">The expected number of exported symbols.</param>
    /// <param name="states">The arithmetic integer states.</param>
    /// <param name="cancellationToken">Cancels reading export flags.</param>
    /// <returns>The export list in order.</returns>
    /// <exception cref="InvalidDataException">The export runs do not match their advertised sizes.</exception>
    private static SymbolExports ReadExports(
        scoped ref ArithmeticDecoder decoder,
        scoped ReadOnlySpan<SymbolBitmap> symbols,
        int exportCount,
        scoped Span<byte> states,
        CancellationToken cancellationToken)
    {
        var exports = SymbolExports.Rent(exportCount);
        try
        {
            ReadExportRuns(ref decoder, symbols, exports.Symbols, states, cancellationToken);
            return exports;
        }
        catch
        {
            exports.Release();
            throw;
        }
    }

    /// <summary>Applies arithmetic export runs without materializing the flags.</summary>
    /// <param name="decoder">The arithmetic stream.</param>
    /// <param name="symbols">The available symbols.</param>
    /// <param name="exports">The destination with the declared export count.</param>
    /// <param name="states">The arithmetic integer states.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <exception cref="InvalidDataException">The run counts or the number of exported symbols are invalid.</exception>
    private static void ReadExportRuns(
        scoped ref ArithmeticDecoder decoder,
        scoped ReadOnlySpan<SymbolBitmap> symbols,
        scoped Span<SymbolBitmap> exports,
        scoped Span<byte> states,
        CancellationToken cancellationToken)
    {
        var export = false;
        var position = 0;
        var written = 0;
        var previousEmpty = false;
        while (position < symbols.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = ArithmeticIntegers.ReadRequired(ref decoder, states, IntegerContext.Export);
            ValidateExportRun(length, symbols.Length - position, exports.Length - written, export, previousEmpty);
            if (export)
            {
                symbols.Slice(position, length).CopyTo(exports[written..]);
                written += length;
            }

            previousEmpty = length == 0;
            position += length;
            export = !export;
        }

        if (written != exports.Length)
        {
            throw new InvalidDataException("The JBIG2 dictionary exports a different number of symbols than declared.");
        }
    }

    /// <summary>Checks the bounds of an export or skip run and rejects a non-progressing pair of runs.</summary>
    /// <param name="length">The next run length.</param>
    /// <param name="remaining">The number of symbols not covered by earlier runs.</param>
    /// <param name="remainingExports">The space remaining in the export list.</param>
    /// <param name="export">Whether this run exports symbols.</param>
    /// <param name="previousEmpty">Whether the immediately preceding run was empty.</param>
    /// <exception cref="InvalidDataException">The run is out of bounds or does not advance.</exception>
    private static void ValidateExportRun(int length, int remaining, int remainingExports, bool export, bool previousEmpty)
    {
        if ((uint)length > (uint)remaining || (export && length > remainingExports) || (length == 0 && previousEmpty))
        {
            throw new InvalidDataException("A JBIG2 dictionary export run exceeds its bounds or does not advance.");
        }
    }

    /// <summary>Identifies the shared height and dictionary limits for the next symbols.</summary>
    /// <param name="Height">The current class height in pixels.</param>
    /// <param name="Total">The total allowed symbol count, including imports.</param>
    /// <param name="Refinement">The refinement settings for aggregate coding when used.</param>
    private readonly record struct HeightClass(int Height, int Total, RefinementSettings? Refinement);
}
