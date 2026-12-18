// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Identifies the layer, total number of layers and packet markers.</summary>
/// <param name="Index">The zero-based quality layer.</param>
/// <param name="Count">The number of layers.</param>
/// <param name="Markers">The optional SOP and EPH markers.</param>
/// <param name="Style">The Annex D code-block flags.</param>
internal readonly record struct Jpeg2000EncodeQualityLayersLayer(int Index, int Count, Jpeg2000PacketMarkers Markers, Jpeg2000BlockStyle Style);
