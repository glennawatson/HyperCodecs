// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Controls codeword segmentation and the quality-layer prefix calculation.</summary>
/// <param name="Style">The Annex D code-block style flags.</param>
/// <param name="TrackPrefixes">Whether a quality layer can end before the segment terminates.</param>
internal readonly record struct Jpeg2000EncodeCodewordsCoding(Jpeg2000BlockStyle Style, bool TrackPrefixes);
