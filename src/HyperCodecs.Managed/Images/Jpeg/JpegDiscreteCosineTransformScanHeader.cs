// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Resolves the scan's component and table selectors and tracks its coefficient progression.</summary>
/// <param name="components">The frame components in their declared order.</param>
/// <param name="progress">The last approximation bit received for each component coefficient.</param>
/// <param name="componentTables">The quantisation tables latched on each component's first scan.</param>
internal readonly ref struct JpegDiscreteCosineTransformScanHeader(
    ReadOnlySpan<JpegComponent> components,
    Span<sbyte> progress,
    Span<ushort> componentTables)
{
    /// <summary>The maximum coded units per interleaved minimum coded unit.</summary>
    private const int UnitsPerMinimumCodedUnitLimit = 10;

    /// <summary>The component geometry in frame order.</summary>
    private readonly ReadOnlySpan<JpegComponent> _components = components;

    /// <summary>The approximation bits recorded for the coefficients.</summary>
    private readonly Span<sbyte> _progress = progress;

    /// <summary>The quantisation table latched for each component.</summary>
    private readonly Span<ushort> _componentTables = componentTables;

    /// <summary>Resolves the scan selectors and validates their tables and progression.</summary>
    /// <param name="source">The component descriptors from the scan header.</param>
    /// <param name="selectors">The selectors in scan order.</param>
    /// <param name="spectral">The scan's coefficient band and approximation.</param>
    /// <param name="definedTables">The mask of the defined Huffman tables.</param>
    /// <param name="quantisation">The current quantisation tables.</param>
    /// <exception cref="InvalidDataException">The scan repeats a component or exceeds the maximum number of interleaved blocks.</exception>
    internal void Resolve(
        ReadOnlySpan<byte> source,
        Span<JpegDiscreteCosineTransformSelector> selectors,
        JpegDiscreteCosineTransformSpectral spectral,
        int definedTables,
        ReadOnlySpan<ushort> quantisation)
    {
        var selected = 0;
        var units = 0;
        foreach (ref var selector in selectors)
        {
            var component = JpegComponent.Find(_components, source[0]);
            if ((selected & (1 << component)) != 0)
            {
                throw new InvalidDataException("Repeated JPEG scan component.");
            }

            selector = ReadSelector(source[1], component, spectral, definedTables);
            var sampling = _components[component].Sampling;
            units += sampling.Width * sampling.Height;
            selected |= 1 << component;
            ResolveProgress(component, spectral, quantisation);
            source = source[JpegDiscreteCosineTransformSpectral.SelectorBytes..];
        }

        if (selectors.Length > 1 && units > UnitsPerMinimumCodedUnitLimit)
        {
            throw new InvalidDataException("Too many blocks in an interleaved JPEG coded unit.");
        }
    }

    /// <summary>Requires each component to contain at least its first average coefficients.</summary>
    /// <exception cref="InvalidDataException">One or more components are missing their average scan.</exception>
    internal void CheckCoverage()
    {
        for (var index = 0; index < _components.Length; index++)
        {
            if (_progress[index * JpegDiscreteCosineTransformOrder.Coefficients] < 0)
            {
                throw new InvalidDataException("Missing JPEG component scan.");
            }
        }
    }

    /// <summary>Checks that the tables used by a scan are defined.</summary>
    /// <param name="value">The packed average and detail selectors.</param>
    /// <param name="component">The selected frame component.</param>
    /// <param name="spectral">The scan coefficient band and approximation.</param>
    /// <param name="defined">The mask of defined Huffman tables.</param>
    /// <returns>The indexes of the selected tables.</returns>
    /// <exception cref="InvalidDataException">The scan uses an out-of-range or undefined table selector.</exception>
    private static JpegDiscreteCosineTransformSelector ReadSelector(byte value, int component, JpegDiscreteCosineTransformSpectral spectral, int defined)
    {
        var constantCoefficientTable = value >> JpegHeader.NibbleBits;
        var remainingCoefficientsTable = value & JpegHeader.NibbleMask;
        if (constantCoefficientTable >= JpegHuffman.TablesPerClass || remainingCoefficientsTable >= JpegHuffman.TablesPerClass)
        {
            throw new InvalidDataException("Invalid JPEG DCT Huffman table selector.");
        }

        remainingCoefficientsTable += JpegHuffman.TablesPerClass;
        var needsConstantCoefficientTable = spectral.Start == 0 && spectral.High == 0;
        if ((needsConstantCoefficientTable && (defined & (1 << constantCoefficientTable)) == 0) || (spectral.End != 0 && (defined & (1 << remainingCoefficientsTable)) == 0))
        {
            throw new InvalidDataException("Undefined JPEG DCT Huffman table.");
        }

        return new(component, constantCoefficientTable, remainingCoefficientsTable);
    }

    /// <summary>Records the scan and latches quantisation when the component first appears.</summary>
    /// <param name="component">The frame component index.</param>
    /// <param name="spectral">The coefficient band and successive approximation.</param>
    /// <param name="quantisation">The active quantisation tables.</param>
    /// <exception cref="InvalidDataException">The quantisation table is undefined or the scan does not follow the expected progression.</exception>
    private void ResolveProgress(int component, JpegDiscreteCosineTransformSpectral spectral, ReadOnlySpan<ushort> quantisation)
    {
        var offset = component * JpegDiscreteCosineTransformOrder.Coefficients;
        var table = _componentTables.Slice(offset, JpegDiscreteCosineTransformOrder.Coefficients);
        if (table[0] == 0)
        {
            var source = quantisation.Slice(_components[component].Quantisation * JpegDiscreteCosineTransformOrder.Coefficients, JpegDiscreteCosineTransformOrder.Coefficients);
            if (source[0] == 0)
            {
                throw new InvalidDataException("Undefined JPEG quantisation table.");
            }

            source.CopyTo(table);
        }

        var previous = spectral.High == 0 ? -1 : spectral.High;
        var band = _progress.Slice(offset + spectral.Start, spectral.End - spectral.Start + 1);
        if (band.ContainsAnyExcept((sbyte)previous))
        {
            throw new InvalidDataException("Invalid JPEG successive approximation order.");
        }

        band.Fill((sbyte)spectral.Low);
    }
}
