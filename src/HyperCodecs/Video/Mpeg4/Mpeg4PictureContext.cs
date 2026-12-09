// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>What the macroblock readers share while one picture is decoded.</summary>
internal sealed class Mpeg4PictureContext
{
    /// <summary>Initializes a new instance of the <see cref="Mpeg4PictureContext"/> class.</summary>
    /// <param name="layer">The layer the pictures belong to.</param>
    /// <param name="current">The picture being decoded.</param>
    internal Mpeg4PictureContext(Mpeg4VideoObjectLayer layer, Mpeg4Picture current)
    {
        Layer = layer;
        Current = current;
        Intra = new(layer.MacroblockColumns, layer.MacroblockRows);
        Prediction.Configure(layer.QuarterPixel, layer.Width, layer.Height);
    }

    /// <summary>Gets the layer.</summary>
    internal Mpeg4VideoObjectLayer Layer { get; }

    /// <summary>Gets the work that forms predictions.</summary>
    internal Mpeg4Prediction Prediction { get; } = new();

    /// <summary>Gets the global motion compensation.</summary>
    internal Mpeg4GlobalMotion Global { get; } = new();

    /// <summary>Gets the data the intra blocks predict from.</summary>
    internal Mpeg4IntraStore Intra { get; }

    /// <summary>Gets the macroblock that is being decoded.</summary>
    internal Mpeg4Macroblock Macroblock { get; } = new();

    /// <summary>Gets or sets the picture being decoded.</summary>
    internal Mpeg4Picture Current { get; set; }

    /// <summary>Gets or sets the picture that forward prediction reads, or <see langword="null"/> when there is none.</summary>
    internal Mpeg4Picture? Last { get; set; }

    /// <summary>Gets or sets the picture that backward prediction and direct prediction read, or <see langword="null"/> when there is none.</summary>
    internal Mpeg4Picture? Next { get; set; }

    /// <summary>Gets the picture that forward prediction reads, for a picture that has one.</summary>
    /// <exception cref="InvalidOperationException">There is no such picture.</exception>
    internal Mpeg4Picture RequiredLast => RequiredState.Value(Last);

    /// <summary>Gets the picture that backward and direct prediction read, for a picture that has one.</summary>
    /// <exception cref="InvalidOperationException">There is no such picture.</exception>
    internal Mpeg4Picture RequiredNext => RequiredState.Value(Next);

    /// <summary>Gets or sets the picture header.</summary>
    internal Mpeg4PlaneHeader Header { get; set; }

    /// <summary>Gets the quantiser of the macroblock being decoded.</summary>
    internal int Quantiser { get; private set; }

    /// <summary>Gets what the constant coefficient of a luminance block is multiplied by.</summary>
    internal int LumaAverageScale { get; private set; }

    /// <summary>Gets what the constant coefficient of a chroma block is multiplied by.</summary>
    internal int ChromaAverageScale { get; private set; }

    /// <summary>Gets or sets the column of the macroblock that is being decoded.</summary>
    internal int Column { get; set; }

    /// <summary>Gets or sets the row of the macroblock that is being decoded.</summary>
    internal int Row { get; set; }

    /// <summary>Gets or sets where the current video packet starts.</summary>
    internal Mpeg4PacketPosition Packet { get; set; }

    /// <summary>Gets or sets the time from the previous anchor picture to the next one, in time increments.</summary>
    internal int AnchorTime { get; set; }

    /// <summary>Gets or sets the time from the previous anchor picture to this bidirectional picture, in time increments.</summary>
    internal int BidirectionalTime { get; set; }

    /// <summary>Gets or sets the same distances in field periods, for interlaced direct prediction.</summary>
    internal int AnchorFieldTime { get; set; }

    /// <summary>Gets or sets the distance from the previous anchor to this picture in field periods.</summary>
    internal int BidirectionalFieldTime { get; set; }

    /// <summary>Gets a value indicating whether the picture is a bidirectional one.</summary>
    internal bool IsBidirectional => Header.Type == Mpeg4PictureType.Bidirectional;

    /// <summary>Gets a value indicating whether the picture uses global motion compensation.</summary>
    internal bool UsesGlobalMotion => Header.Type == Mpeg4PictureType.Sprite && Layer.Sprite.UsesGlobalMotion;

    /// <summary>Gets a value indicating whether the picture splits its macroblock data into partitions.</summary>
    internal bool IsPartitioned => Layer.DataPartitioning && !IsBidirectional;

    /// <summary>Gets the averaging that a forward prediction uses.</summary>
    internal Mpeg4Averaging ForwardAveraging => Header.NoRounding && !IsBidirectional ? Mpeg4Averaging.PutRoundingDown : Mpeg4Averaging.Put;

    /// <summary>Derives the global motion of the picture from its warping points.</summary>
    /// <param name="warp">The displacements of the warping points.</param>
    /// <exception cref="InvalidDataException">The warping points are out of range.</exception>
    internal void ConfigureGlobalMotion(in Mpeg4WarpPoints warp)
    {
        var sprite = Layer.Sprite;
        var scale = Mpeg4SpriteScale.Create(Layer.Width, Layer.Height, sprite.Accuracy);
        Global.Configure(Mpeg4SpriteMath.Compute(scale, sprite.WarpPoints, warp), Layer.Width, Layer.Height, Header.NoRounding);
    }

    /// <summary>Works out whether the macroblock at the current position is still on the first row of its video packet, whose row above belongs to another packet.</summary>
    internal void UpdatePacketRow()
    {
        var packet = Packet;
        Packet = packet with { IsFirstRow = Row == packet.Row || (Row == packet.Row + 1 && Column < packet.Column) };
    }

    /// <summary>Sets the quantiser, limiting it to the legal range, and the constant coefficient scales that follow from it.</summary>
    /// <param name="quantiser">The quantiser.</param>
    internal void SetQuantiser(int quantiser)
    {
        Quantiser = Math.Clamp(quantiser, Mpeg4QuantiserTables.MinimumQuantiser, Mpeg4QuantiserTables.MaximumQuantiser);
        LumaAverageScale = Mpeg4QuantiserTables.LuminanceStep[Quantiser];
        ChromaAverageScale = Mpeg4QuantiserTables.ChrominanceStep[Quantiser];
    }
}
