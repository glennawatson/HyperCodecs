// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>Describes the PDF filter's predictor and packed sample layout.</summary>
/// <param name="Predictor">The PDF DecodeParms Predictor value.</param>
/// <param name="Columns">The number of pixels per row.</param>
/// <param name="Colors">The number of interleaved components per pixel.</param>
/// <param name="BitsPerComponent">The number of bits per component: 1, 2, 4, 8 or 16.</param>
[DebuggerDisplay("{Predictor}: {Columns} pixels, {Colors} components of {BitsPerComponent} bits")]
public readonly record struct PdfPredictorOptions(PdfImagePredictor Predictor, int Columns, int Colors, int BitsPerComponent);
