// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Describes a synthetic JPEG XS codestream.</summary>
public sealed record JpegXsTestOptions
{
    /// <summary>Gets the picture width.</summary>
    public int Width { get; init; } = 8;

    /// <summary>Gets the picture height.</summary>
    public int Height { get; init; } = 8;

    /// <summary>Gets the component count.</summary>
    public int Components { get; init; } = 1;

    /// <summary>Gets the component transform identifier.</summary>
    public int Transform { get; init; }

    /// <summary>Gets the horizontal decomposition count.</summary>
    public int Horizontal { get; init; }

    /// <summary>Gets the vertical decomposition count.</summary>
    public int Vertical { get; init; }

    /// <summary>Gets the picture coding flags.</summary>
    public byte Flags { get; init; }

    /// <summary>Gets the precinct rows per slice.</summary>
    public int SliceHeight { get; init; } = 1;

    /// <summary>Gets the component bit depth.</summary>
    public int Depth { get; init; } = 8;

    /// <summary>Gets the wavelet coefficient precision.</summary>
    public int Precision { get; init; } = 8;

    /// <summary>Gets the quantization byte of every precinct.</summary>
    public int Quantization { get; init; }

    /// <summary>Gets a value indicating whether every coefficient group carries a one bit-plane value of 15 with a negative sign.</summary>
    public bool Dense { get; init; }

    /// <summary>Gets a value indicating whether packets use raw bit-plane counts.</summary>
    public bool Raw { get; init; }

    /// <summary>Gets the precinct whose bands signal vertical prediction, or -1.</summary>
    public int PredictionPrecinct { get; init; } = -1;

    /// <summary>Gets a value indicating whether the picture header declares the codestream length.</summary>
    public bool DeclareLength { get; init; }

    /// <summary>Gets a value indicating whether the stream ends after the first slice marker.</summary>
    public bool HeaderOnly { get; init; }

    /// <summary>Gets a value indicating whether the component table is written.</summary>
    public bool IncludeComponents { get; init; } = true;

    /// <summary>Gets a value indicating whether the weights table is written.</summary>
    public bool IncludeWeights { get; init; } = true;

    /// <summary>Gets the weights table body length, or -1 for two bytes per band and component.</summary>
    public int WeightBytes { get; init; } = -1;

    /// <summary>Gets bytes written between the tables and the first slice.</summary>
    public byte[] ExtraMarkers { get; init; } = [];
}
