// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks that compositing a stack band by band matches compositing each layer over the whole frame in turn.</summary>
public sealed class ImageLayersTests
{
    /// <summary>The generated stacks.</summary>
    private const int Cases = 150;

    /// <summary>The largest generated side.</summary>
    private const int LargestSide = 40;

    /// <summary>The most generated layers.</summary>
    private const int MostLayers = 4;

    /// <summary>The most a layer hangs off an edge.</summary>
    private const int Overhang = 12;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The first xorshift step.</summary>
    private const int FirstShift = 13;

    /// <summary>The second xorshift step.</summary>
    private const int SecondShift = 17;

    /// <summary>The third xorshift step.</summary>
    private const int ThirdShift = 5;

    /// <summary>The largest blend value.</summary>
    private const int LastBlend = (int)ImageLayerBlend.Luminosity;

    /// <summary>The largest operator value.</summary>
    private const int LastOperator = (int)ImageCompositeOperator.Lighter;

    /// <summary>Gets generated composite options.</summary>
    private static Gen<ImageCompositeOptions> Options { get; } =
        Gen.Select(Gen.Int[0, LastBlend], Gen.Int[0, LastOperator], Gen.Single[0, 1], NewOptions);

    /// <summary>Gets generated layers.</summary>
    private static Gen<LayerCase> Layers { get; } =
        Gen.Select(Gen.Int[1, LargestSide], Gen.Int[1, LargestSide], Gen.Int[-Overhang, LargestSide], Gen.Int[-Overhang, LargestSide], Options, Gen.UInt, NewLayer);

    /// <summary>Gets generated stacks.</summary>
    private static Gen<StackCase> Stacks { get; } =
        Gen.Select(Gen.Int[1, LargestSide], Gen.Int[1, LargestSide], Layers.Array[1, MostLayers], Gen.Int[1, LargestSide], NewStack);

    /// <summary>Checks every generated stack gives the same pixels however tall the bands are.</summary>
    [Test]
    public void Flatten_GeneratedStacks_MatchLayerByLayer() =>
        Stacks.Sample(Matches, seed: "2wQn5Ld8kTz3", iter: Cases, threads: 1);

    /// <summary>Checks a layer that is the destination itself is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Flatten_DestinationAsLayer_Throws()
    {
        using var frame = ImageFrame.Create(new(1, 1));
        await Assert.That(() => ImageLayers.Flatten(frame, [new(frame, 0, 0, ImageCompositeOptions.Normal)], CancellationToken.None))
            .Throws<ArgumentException>();
    }

    /// <summary>Makes generated options.</summary>
    /// <param name="blend">The blend, as a number.</param>
    /// <param name="composite">The operator, as a number.</param>
    /// <param name="opacity">The opacity.</param>
    /// <returns>The options.</returns>
    private static ImageCompositeOptions NewOptions(int blend, int composite, float opacity) =>
        new((ImageLayerBlend)blend, (ImageCompositeOperator)composite, opacity);

    /// <summary>Makes a generated layer.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="x">The left edge.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="options">How it is composited.</param>
    /// <param name="seed">The pixels' seed.</param>
    /// <returns>The layer.</returns>
    private static LayerCase NewLayer(int width, int height, int x, int y, ImageCompositeOptions options, uint seed) =>
        new(new(width, height), x, y, options, seed);

    /// <summary>Makes a generated stack.</summary>
    /// <param name="width">The destination width.</param>
    /// <param name="height">The destination height.</param>
    /// <param name="layers">The layers.</param>
    /// <param name="bandRows">The rows in a band.</param>
    /// <returns>The stack.</returns>
    private static StackCase NewStack(int width, int height, LayerCase[] layers, int bandRows) => new(new(width, height), layers, bandRows);

    /// <summary>Composites one stack both ways and compares.</summary>
    /// <param name="stack">The stack.</param>
    /// <returns>Whether the pixels match.</returns>
    private static bool Matches(StackCase stack)
    {
        var frames = stack.Layers.Select(static layer => Pixels(layer.Size, layer.Seed)).ToArray();
        try
        {
            var layers = stack.Layers.Select((layer, index) => new ImageLayer(frames[index], layer.X, layer.Y, layer.Options)).ToArray();
            using var banded = Pixels(stack.Size, 1);
            using var plain = Pixels(stack.Size, 1);
            ImageLayers.Flatten(banded.Pixels, banded.Layout, layers, stack.BandRows, CancellationToken.None);
            foreach (var layer in layers)
            {
                ImageComposite.Draw(plain, layer.Frame, layer.X, layer.Y, layer.Options, CancellationToken.None);
            }

            return banded.Pixels.SequenceEqual(plain.Pixels);
        }
        finally
        {
            foreach (var frame in frames)
            {
                frame.Dispose();
            }
        }
    }

    /// <summary>Makes a frame of valid premultiplied pixels from a seed.</summary>
    /// <param name="size">The size.</param>
    /// <param name="seed">The seed.</param>
    /// <returns>The frame.</returns>
    private static ImageFrame Pixels(ImageSize size, uint seed)
    {
        var straight = new byte[size.RedGreenBlueAlphaByteCount];
        var state = seed | 1;
        for (var index = 0; index < straight.Length; index++)
        {
            state ^= state << FirstShift;
            state ^= state >> SecondShift;
            state ^= state << ThirdShift;
            straight[index] = (byte)state;
        }

        return ImageFrame.FromStraight(straight, size, CancellationToken.None);
    }

    /// <summary>A generated layer.</summary>
    /// <param name="Size">The size.</param>
    /// <param name="X">The left edge.</param>
    /// <param name="Y">The top edge.</param>
    /// <param name="Options">How it is composited.</param>
    /// <param name="Seed">The pixels' seed.</param>
    private sealed record LayerCase(ImageSize Size, int X, int Y, ImageCompositeOptions Options, uint Seed);

    /// <summary>A generated stack.</summary>
    /// <param name="Size">The destination size.</param>
    /// <param name="Layers">The layers.</param>
    /// <param name="BandRows">The rows in a band.</param>
    private sealed record StackCase(ImageSize Size, LayerCase[] Layers, int BandRows);
}
