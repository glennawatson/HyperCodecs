// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The sample planes and fixed parameters for one picture.</summary>
/// <param name="Source">The picture to encode.</param>
/// <param name="Reconstruction">The optional picture to reconstruct for use as the next reference.</param>
/// <param name="Reference">The previous reconstructed picture, or null for an intra picture.</param>
/// <param name="Format">The signalled source format.</param>
/// <param name="Time">The picture clock and its counter.</param>
/// <param name="Quantizer">The picture quantizer.</param>
/// <param name="Coding">The signalled picture coding modes.</param>
internal readonly record struct H263PictureToEncode(
    VideoFrame Source,
    VideoFrame? Reconstruction,
    VideoFrame? Reference,
    H263SourceFormat Format,
    H263EncodeTime Time,
    int Quantizer,
    H263PictureCoding Coding)
{
    /// <summary>Gets the reference picture, which a predicted picture always has.</summary>
    /// <exception cref="InvalidOperationException">The picture is intra coded and has no reference.</exception>
    internal VideoFrame RequiredReference => Reference ?? throw new InvalidOperationException("The picture has no reference picture.");

    /// <summary>Gets the reconstruction, which a predicted or deblocked picture always has.</summary>
    /// <exception cref="InvalidOperationException">The picture is not reconstructed.</exception>
    internal VideoFrame RequiredReconstruction => Reconstruction ?? throw new InvalidOperationException("The picture has no reconstruction.");

    /// <summary>Gets the Annex I coefficient prediction mode when enabled.</summary>
    internal H263IntraPrediction IntraPrediction { get; init; }

    /// <summary>Gets the retained coefficient edges for an Annex I intra picture.</summary>
    internal H263IntraHistory? IntraHistory { get; init; }
}
