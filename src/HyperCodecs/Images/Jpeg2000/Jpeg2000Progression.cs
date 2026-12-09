// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The packet orders in T.800 Table A.16.</summary>
public enum Jpeg2000Progression
{
    /// <summary>Layer, resolution, component, position.</summary>
    LayerResolutionComponentPosition = 0,

    /// <summary>Resolution, layer, component, position.</summary>
    ResolutionLayerComponentPosition = 1,

    /// <summary>Resolution, position, component, layer.</summary>
    ResolutionPositionComponentLayer = 2,

    /// <summary>Position, component, resolution, layer.</summary>
    PositionComponentResolutionLayer = 3,

    /// <summary>Component, position, resolution, layer.</summary>
    ComponentPositionResolutionLayer = 4,
}
