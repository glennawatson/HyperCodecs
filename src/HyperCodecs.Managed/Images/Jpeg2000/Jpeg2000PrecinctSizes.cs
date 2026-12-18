// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The packed precinct width and height exponents from T.800 Table A.15.</summary>
/// <param name="Exponents">The exponents of the first 32 resolutions.</param>
/// <param name="Finest">The exponent pair for resolution 32.</param>
internal readonly record struct Jpeg2000PrecinctSizes(Vector256<byte> Exponents, byte Finest)
{
    /// <summary>The default precinct side when COD does not specify precinct sizes.</summary>
    internal const int DefaultSide = 1 << 15;

    /// <summary>The width in bits of one axis exponent.</summary>
    private const int AxisBits = 4;

    /// <summary>The mask for one axis exponent.</summary>
    private const byte AxisMask = 0x0F;

    /// <summary>Gets whether all resolutions use the default precinct dimensions.</summary>
    internal bool IsDefault => Finest == byte.MaxValue && Exponents == Vector256<byte>.AllBitsSet;

    /// <summary>Reads the explicit precinct exponents or uses the Annex A.6.1 defaults.</summary>
    /// <param name="source">The COD bytes after the fixed fields.</param>
    /// <param name="levels">The number of wavelet decompositions.</param>
    /// <param name="explicitSizes">Whether Scod signals explicit precinct sizes.</param>
    /// <returns>The precinct exponents for each resolution.</returns>
    /// <exception cref="InvalidDataException">The table length or one of the exponents is invalid.</exception>
    internal static Jpeg2000PrecinctSizes Read(ReadOnlySpan<byte> source, int levels, bool explicitSizes)
    {
        if (source.Length != (explicitSizes ? levels + 1 : 0))
        {
            throw new InvalidDataException("Invalid JPEG 2000 precinct table length.");
        }

        if (source.IsEmpty)
        {
            return new(Vector256<byte>.AllBitsSet, byte.MaxValue);
        }

        foreach (var exponents in source[1..])
        {
            if ((exponents & AxisMask) == 0 || (exponents >> AxisBits) == 0)
            {
                throw new InvalidDataException("JPEG 2000 detail precincts must have at least two samples on each axis.");
            }
        }

        const int FinestIndex = Jpeg2000Header.MaximumDecodedLevels;
        Span<byte> table = stackalloc byte[FinestIndex + 1];
        source.CopyTo(table);
        table[source.Length..].Fill(byte.MaxValue);
        return new(MemoryMarshal.Read<Vector256<byte>>(table), table[FinestIndex]);
    }

    /// <summary>Gets the width and height of a precinct in resolution samples.</summary>
    /// <param name="resolution">The resolution index from coarsest to finest.</param>
    /// <returns>The nominal precinct dimensions.</returns>
    internal ImageSize Get(int resolution)
    {
        var exponents = resolution == Jpeg2000Header.MaximumDecodedLevels ? Finest : Exponents.GetElement(resolution);
        return new(1 << (exponents & AxisMask), 1 << (exponents >> AxisBits));
    }
}
