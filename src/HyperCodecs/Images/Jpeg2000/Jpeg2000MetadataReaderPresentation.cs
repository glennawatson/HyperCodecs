// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The effective presentation declarations after resolving JPX defaults.</summary>
/// <param name="colorBoxes">The JP2H or JPX colour group child boxes.</param>
/// <param name="definitions">The effective CDEF records.</param>
/// <param name="chromaKey">The optional chroma key after the OPCT type and channel count.</param>
/// <param name="opacity">The optional association of the last logical channel.</param>
/// <param name="registration">The explicit placement of the codestream on the layer grid.</param>
internal readonly ref struct Jpeg2000MetadataReaderPresentation(
    ReadOnlySpan<byte> colorBoxes,
    ReadOnlySpan<byte> definitions,
    ReadOnlySpan<byte> chromaKey,
    Jpeg2000AlphaAssociation opacity,
    Jpeg2000LayerRegistration? registration)
{
    /// <summary>Gets the source of COLR declarations.</summary>
    internal ReadOnlySpan<byte> ColorBoxes { get; } = colorBoxes;

    /// <summary>Gets the effective CDEF payload.</summary>
    internal ReadOnlySpan<byte> Definitions { get; } = definitions;

    /// <summary>Gets the optional chroma key samples.</summary>
    internal ReadOnlySpan<byte> ChromaKey { get; } = chromaKey;

    /// <summary>Gets the last channel's opacity association from OPCT.</summary>
    internal Jpeg2000AlphaAssociation Opacity { get; } = opacity;

    /// <summary>Gets the explicit layer registration, if any.</summary>
    internal Jpeg2000LayerRegistration? Registration { get; } = registration;
}
