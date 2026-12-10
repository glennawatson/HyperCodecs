// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Imaging;

/// <summary>
/// A lookup of a new value for each of the 256 values of the red, green and blue channels of straight colour. Build one with
/// <see cref="ImageTones"/>; it never changes once built, so one table may be applied to many frames on many threads.
/// </summary>
[DebuggerDisplay("ImageToneTable")]
public sealed class ImageToneTable
{
    /// <summary>The values in one channel's lookup.</summary>
    internal const int Entries = 256;

    /// <summary>The channels looked up: red, green and blue.</summary>
    private const int Channels = 3;

    /// <summary>The red, green and blue lookups, one after another.</summary>
    private readonly byte[] _values;

    /// <summary>Initializes a new instance of the <see cref="ImageToneTable"/> class.</summary>
    /// <param name="values">The three lookups, which the table owns.</param>
    private ImageToneTable(byte[] values) => _values = values;

    /// <summary>Gets the red lookup.</summary>
    public ReadOnlySpan<byte> Red => _values.AsSpan(0, Entries);

    /// <summary>Gets the green lookup.</summary>
    public ReadOnlySpan<byte> Green => _values.AsSpan(Entries, Entries);

    /// <summary>Gets the blue lookup.</summary>
    public ReadOnlySpan<byte> Blue => _values.AsSpan(Entries + Entries, Entries);

    /// <summary>Gets a value indicating whether every lookup maps each value to itself, so applying it changes nothing.</summary>
    public bool IsIdentity { get; private init; }

    /// <summary>Makes a table from three lookups.</summary>
    /// <param name="red">The red lookup, 256 values.</param>
    /// <param name="green">The green lookup, 256 values.</param>
    /// <param name="blue">The blue lookup, 256 values.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentException">A lookup does not hold 256 values.</exception>
    public static ImageToneTable Create(ReadOnlySpan<byte> red, ReadOnlySpan<byte> green, ReadOnlySpan<byte> blue)
    {
        Check(red, nameof(red));
        Check(green, nameof(green));
        Check(blue, nameof(blue));
        var values = new byte[Entries * Channels];
        red.CopyTo(values);
        green.CopyTo(values.AsSpan(Entries));
        blue.CopyTo(values.AsSpan(Entries + Entries));
        return new(values) { IsIdentity = IsIdentityLookup(red) && IsIdentityLookup(green) && IsIdentityLookup(blue) };
    }

    /// <summary>Makes a table with one lookup for all three channels.</summary>
    /// <param name="lookup">The lookup, 256 values.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentException">The lookup does not hold 256 values.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageToneTable Create(ReadOnlySpan<byte> lookup) => Create(lookup, lookup, lookup);

    /// <summary>Makes a table that applies this table and then another.</summary>
    /// <param name="next">The table applied second.</param>
    /// <returns>The combined table.</returns>
    public ImageToneTable Then(ImageToneTable next)
    {
        ArgumentNullException.ThrowIfNull(next);
        Span<byte> red = stackalloc byte[Entries];
        Span<byte> green = stackalloc byte[Entries];
        Span<byte> blue = stackalloc byte[Entries];
        for (var value = 0; value < Entries; value++)
        {
            red[value] = next.Red[Red[value]];
            green[value] = next.Green[Green[value]];
            blue[value] = next.Blue[Blue[value]];
        }

        return Create(red, green, blue);
    }

    /// <summary>Throws unless a lookup holds 256 values.</summary>
    /// <param name="lookup">The lookup.</param>
    /// <param name="parameterName">The parameter name.</param>
    /// <exception cref="ArgumentException">The lookup does not hold 256 values.</exception>
    private static void Check(ReadOnlySpan<byte> lookup, string parameterName)
    {
        if (lookup.Length != Entries)
        {
            throw new ArgumentException("A lookup holds exactly 256 values.", parameterName);
        }
    }

    /// <summary>Checks whether a lookup maps each value to itself.</summary>
    /// <param name="lookup">The lookup.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsIdentityLookup(ReadOnlySpan<byte> lookup)
    {
        for (var value = 0; value < Entries; value++)
        {
            if (lookup[value] != value)
            {
                return false;
            }
        }

        return true;
    }
}
