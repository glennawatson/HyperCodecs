// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The header fields and model updates of one test picture.</summary>
internal sealed record Vp6TestPictureOptions
{
    /// <summary>The newest encoder version.</summary>
    internal const int NewestVersion = 8;

    /// <summary>Gets a value indicating whether the picture is a key picture.</summary>
    internal bool IsKey { get; init; } = true;

    /// <summary>Gets the quantizer, from 0 to 63.</summary>
    internal int Quantizer { get; init; } = 20;

    /// <summary>Gets the encoder version of a key picture.</summary>
    internal int Version { get; init; } = NewestVersion;

    /// <summary>Gets the profile bits of a key picture; nonzero means the filter fields are present.</summary>
    internal int Profile { get; init; } = 6;

    /// <summary>Gets a value indicating whether a key picture sets the interlaced flag.</summary>
    internal bool IsInterlaced { get; init; }

    /// <summary>Gets a value indicating whether the picture sets the two-partition flag.</summary>
    internal bool IsSeparate { get; init; }

    /// <summary>Gets a value indicating whether the coefficients are Huffman coded.</summary>
    internal bool UsesHuffman { get; init; }

    /// <summary>Gets the width in macroblocks of a key picture.</summary>
    internal int Columns { get; init; } = 1;

    /// <summary>Gets the height in macroblocks of a key picture.</summary>
    internal int Rows { get; init; } = 1;

    /// <summary>Gets the filter mode written in the filter fields: 0 bilinear, 1 bicubic, 2 automatic.</summary>
    internal int FilterMode { get; init; }

    /// <summary>Gets the coded variance threshold of the automatic filter.</summary>
    internal int Variance { get; init; }

    /// <summary>Gets the coded vector length limit of the automatic filter.</summary>
    internal int VectorLength { get; init; }

    /// <summary>Gets the bicubic filter set of version 8 streams.</summary>
    internal int FilterSet { get; init; }

    /// <summary>Gets a value indicating whether an inter picture becomes the golden picture.</summary>
    internal bool RefreshesGolden { get; init; }

    /// <summary>Gets a value indicating whether an inter picture with filter fields turns the loop filter on.</summary>
    internal bool UsesLoopFilter { get; init; }

    /// <summary>Gets a value indicating whether a version 8 inter picture with filter fields writes new filter fields.</summary>
    internal bool UpdatesFilter { get; init; }

    /// <summary>Gets the field macroblock probability of an interlaced picture.</summary>
    internal int FieldProbability { get; init; } = 128;

    /// <summary>Gets the writer of the mode statistic updates, or null for none.</summary>
    internal Action<Vp6TestBoolStream>? ModeUpdates { get; init; }

    /// <summary>Gets the writer of the vector probability updates, or null for none.</summary>
    internal Action<Vp6TestBoolStream>? VectorUpdates { get; init; }

    /// <summary>Gets the writer of the coefficient probability updates, or null for none.</summary>
    internal Action<Vp6TestBoolStream>? CoefficientUpdates { get; init; }
}
