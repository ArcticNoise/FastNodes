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

        /// <summary><paramref name="p"/> turned clockwise on screen (y down) by <paramref name="angle"/> degrees about <paramref name="center"/>.</summary>
        public static Vec RotateAbout(Vec p, Vec center, double angle)
        {
            var h = OutputHeading(angle);
            double dx = p.X - center.X, dy = p.Y - center.Y;
            return new Vec(center.X + dx * h.X - dy * h.Y, center.Y + dx * h.Y + dy * h.X);
        }

        /// <summary>
        /// Rotation steps for a wheel event of <paramref name="delta"/> (120 per notch; wheel down = clockwise). Fine deltas
        /// from a touchpad or a high-resolution wheel add up in <paramref name="remainder"/>, so one notch is one step.
        /// </summary>
        public static int WheelSteps(ref int remainder, int delta)
        {
            const int Notch = 120;
            if (remainder != 0 && Math.Sign(remainder) != Math.Sign(delta))
            {
                remainder = 0;
            }
            remainder += delta;
            int notches = remainder / Notch;
            remainder -= notches * Notch;
            return -notches;
        }

        /// <summary>The four corners of <paramref name="box"/> turned by <paramref name="angle"/> about its centre, clockwise from top-left.</summary>
        public static Vec[] Corners(Box box, double angle)
        {
            var c = box.Center;
            return new[]
            {
                RotateAbout(new Vec(box.X, box.Y), c, angle),
                RotateAbout(new Vec(box.Right, box.Y), c, angle),
                RotateAbout(new Vec(box.Right, box.Bottom), c, angle),
                RotateAbout(new Vec(box.X, box.Bottom), c, angle),
            };
        }

        /// <summary>Axis-aligned bounds of <paramref name="box"/> turned by <paramref name="angle"/> about its centre (the box itself at 0).</summary>
        public static Box RotatedBounds(Box box, double angle)
        {
            return IsLevel(angle) ? box : BoundsAbout(box, box.Center, angle);
        }

        /// <summary>Whether <paramref name="p"/> lies in <paramref name="box"/> turned by <paramref name="angle"/> about its centre.</summary>
        public static bool Contains(Box box, double angle, Vec p)
        {
            return box.Contains(IsLevel(angle) ? p : RotateAbout(p, box.Center, -angle));
        }

        /// <summary>
        /// Whether <paramref name="box"/> turned by <paramref name="angle"/> about its centre overlaps the axis-aligned
        /// <paramref name="area"/>: a separating axis test on both boxes' edge directions.
        /// </summary>
        public static bool Intersects(Box box, double angle, Box area)
        {
            if (IsLevel(angle))
            {
                return box.Intersects(area);
            }
            // World axes, then the box's own axes (the area un-turned into the box's frame).
            return RotatedBounds(box, angle).Intersects(area) && box.Intersects(BoundsAbout(area, box.Center, -angle));
        }

        /// <summary>Axis-aligned bounds of <paramref name="box"/> turned by <paramref name="angle"/> about <paramref name="pivot"/>.</summary>
        private static Box BoundsAbout(Box box, Vec pivot, double angle)
        {
            var r = OutputHeading(angle);
            double cos = Math.Abs(r.X), sin = Math.Abs(r.Y);
            double w = box.Width * cos + box.Height * sin;
            double h = box.Width * sin + box.Height * cos;
            var c = RotateAbout(box.Center, pivot, angle);
            return new Box(c.X - w / 2, c.Y - h / 2, w, h);
        }

        private static bool IsLevel(double angle) => angle % 360 == 0;
    }
}
