// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>A checked draw: the options and the destination pixels it writes.</summary>
/// <param name="Options">The caller's options.</param>
/// <param name="Visible">The destination pixels inside the target, the clip and the destination.</param>
internal readonly record struct ImageDrawPlan(ImageDrawOptions Options, ImageRectangle Visible)
{
    /// <summary>Gets a value indicating whether the source rows can be combined with the destination as they are.</summary>
    internal bool IsDirect => Options.Opacity == byte.MaxValue && IsUnscaled;

    /// <summary>Gets a value indicating whether the source lands at its own size, so each destination pixel has one source pixel.</summary>
    internal bool IsUnscaled => Options.Source.Width == Options.Target.Width && Options.Source.Height == Options.Target.Height;

    /// <summary>Finds the destination pixels a draw writes.</summary>
    /// <param name="options">The checked options.</param>
    /// <param name="destination">The destination dimensions.</param>
    /// <returns>The plan, whose visible rectangle is empty when nothing is drawn.</returns>
    internal static ImageDrawPlan Create(in ImageDrawOptions options, ImageSize destination)
    {
        var target = options.Target;
        var clip = options.Clip ?? ImageRectangle.Cover(destination);
        var left = Math.Max(Math.Max(target.X, clip.X), 0);
        var top = Math.Max(Math.Max(target.Y, clip.Y), 0);

        // The right and bottom edges are summed as longs so a target or clip near int.MaxValue cannot wrap.
        var right = Math.Min(Math.Min((long)target.X + target.Width, (long)clip.X + clip.Width), destination.Width);
        var bottom = Math.Min(Math.Min((long)target.Y + target.Height, (long)clip.Y + clip.Height), destination.Height);
        var width = (int)Math.Max(right - left, 0);
        var height = (int)Math.Max(bottom - top, 0);
        return new(options, new(left, top, width, height));
    }
}
