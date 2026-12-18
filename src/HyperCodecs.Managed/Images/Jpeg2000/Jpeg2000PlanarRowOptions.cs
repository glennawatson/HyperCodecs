// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The selection and workspace for streaming JPEG 2000 sample rows.</summary>
/// <param name="Reduction">The number of finest wavelet resolutions to omit.</param>
/// <param name="Mode">The permitted recovery at the physical end of the codestream.</param>
/// <param name="ComponentMask">The requested components, with bit zero selecting the first; zero selects all components.</param>
[DebuggerDisplay("Reduction = {Reduction}, mode = {Mode}, component mask = {ComponentMask}")]
public readonly record struct Jpeg2000PlanarRowOptions(int Reduction, Jpeg2000PdfReadMode Mode, uint ComponentMask)
{
    /// <summary>Gets or initializes the pool for coefficient, wavelet and output row storage. Null uses the shared pool.</summary>
    public ArrayPool<int>? SampleWorkspacePool { get; init; }
}
