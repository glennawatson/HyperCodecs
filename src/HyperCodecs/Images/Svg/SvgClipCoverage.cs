// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>Combines rectangular and geometric clips at the rasterizer's sample positions.</summary>
internal static class SvgClipCoverage
{
    /// <summary>Gets the samples that survive every clip on the way to a graphic.</summary>
    /// <param name="clip">The clip introduced nearest to the graphic.</param>
    /// <param name="samples">The device-space sample positions.</param>
    /// <returns>The sample lane mask after all intersections.</returns>
    internal static uint Intersect(SvgClip? clip, SvgSamples samples)
    {
        var mask = SvgSamples.AllLanes;
        for (; clip is not null && mask != 0; clip = clip.Parent)
        {
            mask = clip.Path is { } path
                ? Path(path, samples, mask)
                : mask & samples.Transform(clip.Inverse).Inside(clip.Box);
        }

        return mask;
    }

    /// <summary>Clips the union of child silhouettes to the definition's own clip.</summary>
    /// <param name="path">The resolved clip path.</param>
    /// <param name="samples">The device-space sample positions.</param>
    /// <param name="mask">The lanes that can still contribute.</param>
    /// <returns>The covered lanes.</returns>
    private static uint Path(SvgClipPath path, SvgSamples samples, uint mask)
    {
        if (path.Intersection is { } intersection)
        {
            mask = Path(intersection, samples, mask);
        }

        var remaining = mask;
        foreach (var shape in path.Shapes)
        {
            if (remaining == 0)
            {
                break;
            }

            remaining &= ~Shape(shape, samples, remaining);
        }

        return mask ^ remaining;
    }

    /// <summary>Applies the child's winding rule and clip before including the child in the union.</summary>
    /// <param name="shape">The clip child.</param>
    /// <param name="samples">The device-space sample positions.</param>
    /// <param name="mask">The lanes not yet covered by another child.</param>
    /// <returns>The lanes the child adds to the union.</returns>
    private static uint Shape(SvgClipShape shape, SvgSamples samples, uint mask)
    {
        var local = samples.Transform(shape.Inverse);
        var candidates = mask & local.Inside(shape.Minimum, shape.Maximum);
        if (candidates == 0)
        {
            return 0;
        }

        var interior = shape.Contours is { } contours ? candidates & SvgFill.Coverage(contours, local, shape.EvenOdd) : candidates;
        return shape.Intersection is { } intersection && interior != 0 ? Path(intersection, samples, interior) : interior;
    }
}
