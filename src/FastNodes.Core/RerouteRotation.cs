using System;

namespace FastNodes.Core
{
    /// <summary>Rotation of a reroute pin: angles in degrees, clockwise on screen (y down), 0 = input left, output right.</summary>
    public static class RerouteRotation
    {
        /// <summary>One rotation step, in degrees.</summary>
        public const double StepDegrees = 15;

        /// <summary><paramref name="angle"/> turned by <paramref name="steps"/> steps (positive = clockwise), snapped to the step grid, in [0, 360).</summary>
        public static double Rotate(double angle, int steps)
        {
            double a = (Math.Round(angle / StepDegrees) + steps) * StepDegrees;
            a %= 360;
            return a < 0 ? a + 360 : a;
        }

        /// <summary>The unit direction the output wire leaves along at <paramref name="angle"/>; the input's is its negation.</summary>
        public static Vec OutputHeading(double angle)
        {
            double r = angle * Math.PI / 180;
            // Exact at multiples of 90 so an unrotated pin matches the default curve bit for bit.
            double c = Math.Round(Math.Cos(r), 12), s = Math.Round(Math.Sin(r), 12);
            return new Vec(c, s);
        }
    }
}
