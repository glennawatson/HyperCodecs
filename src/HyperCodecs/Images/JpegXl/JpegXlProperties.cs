// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>Evaluates the properties used by Modular prediction trees.</summary>
internal static class JpegXlProperties
{
    /// <summary>Evaluates a global group property from ISO/IEC 18181-1:2024 Annex H.</summary>
    /// <param name="property">The coded property.</param>
    /// <param name="sample">The current sample and neighbours.</param>
    /// <param name="previousChannels">The descriptors of the preceding channels.</param>
    /// <param name="samples">The values of the channels decoded so far.</param>
    /// <returns>The signed property value.</returns>
    internal static int Read(JpegXlProperty property, in JpegXlSample sample, ReadOnlySpan<JpegXlChannel> previousChannels, ReadOnlySpan<int> samples) =>
        (int)property <= (int)JpegXlProperty.PreviousGradientError
            ? ReadPosition(property, in sample)
            : ReadDifference(property, in sample, previousChannels, samples);

    /// <summary>Reads one of the position or neighbouring value properties.</summary>
    /// <param name="property">The coded property.</param>
    /// <param name="sample">The current sample and neighbours.</param>
    /// <returns>The signed property value.</returns>
    private static int ReadPosition(JpegXlProperty property, in JpegXlSample sample) => property switch
    {
        JpegXlProperty.Channel => sample.Channel,
        JpegXlProperty.Row => sample.Y,
        JpegXlProperty.Column => sample.X,
        JpegXlProperty.TopMagnitude => Math.Abs(sample.Neighbours.Top),
        JpegXlProperty.LeftMagnitude => Math.Abs(sample.Neighbours.Left),
        JpegXlProperty.Top => sample.Neighbours.Top,
        JpegXlProperty.Left => sample.Neighbours.Left,
        JpegXlProperty.PreviousGradientError => sample.Neighbours.Left - sample.PreviousGradient,
        _ => 0,
    };

    /// <summary>Reads one of the remaining spatial or cross-channel properties.</summary>
    /// <param name="property">The coded property.</param>
    /// <param name="sample">The current sample and neighbours.</param>
    /// <param name="previousChannels">The descriptors of the preceding channels.</param>
    /// <param name="samples">The values of the channels decoded so far.</param>
    /// <returns>The signed property value.</returns>
    private static int ReadDifference(JpegXlProperty property, in JpegXlSample sample, ReadOnlySpan<JpegXlChannel> previousChannels, ReadOnlySpan<int> samples) => property switch
    {
        JpegXlProperty.Gradient => sample.Neighbours.Gradient,
        JpegXlProperty.LeftToDiagonal => sample.Neighbours.Left - sample.Neighbours.TopLeft,
        JpegXlProperty.DiagonalToTop => sample.Neighbours.TopLeft - sample.Neighbours.Top,
        JpegXlProperty.TopToRight => sample.Neighbours.Top - sample.Neighbours.TopRight,
        JpegXlProperty.TopDifference => sample.Neighbours.Top - sample.Neighbours.TopTop,
        JpegXlProperty.LeftDifference => sample.Neighbours.Left - sample.Neighbours.LeftLeft,
        JpegXlProperty.WeightedError => sample.WeightedError,
        _ => ReadPreviousChannel((int)property - (int)JpegXlProperty.PreviousChannel, in sample, previousChannels, samples),
    };

    /// <summary>Reads the value or gradient error in an earlier channel.</summary>
    /// <param name="reference">The index into the cross-channel properties.</param>
    /// <param name="sample">The current sample coordinates.</param>
    /// <param name="previousChannels">The descriptors of the preceding channels.</param>
    /// <param name="samples">The values of the channels decoded so far.</param>
    /// <returns>The value, error, or absolute value of one of them.</returns>
    private static int ReadPreviousChannel(int reference, in JpegXlSample sample, ReadOnlySpan<JpegXlChannel> previousChannels, ReadOnlySpan<int> samples)
    {
        const int PropertiesPerChannel = 4;
        var remaining = reference / PropertiesPerChannel;
        for (var index = previousChannels.Length - 1; index >= 0; index--)
        {
            var channel = previousChannels[index];
            if (channel.Size != sample.Size || channel.Meta != sample.Meta)
            {
                continue;
            }

            if (remaining == 0)
            {
                return ReadReference(reference % PropertiesPerChannel, in sample, samples.Slice(channel.Offset, channel.Length));
            }

            remaining--;
        }

        return 0;
    }

    /// <summary>Measures a previous channel's sample or its gradient error.</summary>
    /// <param name="kind">The property within this previous channel.</param>
    /// <param name="sample">The current sample coordinates.</param>
    /// <param name="plane">The referenced channel.</param>
    /// <returns>The signed value of the selected property.</returns>
    private static int ReadReference(int kind, in JpegXlSample sample, ReadOnlySpan<int> plane)
    {
        const int ErrorMagnitude = 2;
        var value = plane[(sample.Y * sample.Size.Width) + sample.X];
        if (kind == 0)
        {
            return Math.Abs(value);
        }

        if (kind == 1)
        {
            return value;
        }

        var neighbours = JpegXlNeighbours.Read(plane, sample.X, sample.Y, sample.Size.Width);
        var error = value - neighbours.Predict(JpegXlPredictor.Gradient, 0);
        return kind == ErrorMagnitude ? Math.Abs(error) : error;
    }
}
