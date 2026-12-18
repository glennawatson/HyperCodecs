// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>A precinct in this tile.</summary>
/// <param name="Resolution">The resolution index from coarsest to finest.</param>
/// <param name="Component">The full-size component index.</param>
/// <param name="Column">The precinct column within the current resolution.</param>
/// <param name="Row">The precinct row within the current resolution.</param>
internal readonly record struct Jpeg2000LayerStorageAddress(int Resolution, int Component, int Column, int Row);
