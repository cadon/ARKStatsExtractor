using System;
using System.Drawing;

namespace ASB.UI.Services
{
    /// <summary>
    /// Text color with enough contrast on the colors of the creatures.
    /// </summary>
    public static class ReadableColor
    {
        // black and white have the same contrast at this luminance
        private const double Middle = 0.179;

        public static string On(Color background) =>
            0.2126 * Linear(background.R) + 0.7152 * Linear(background.G) + 0.0722 * Linear(background.B) > Middle ? "#000" : "#fff";

        private static double Linear(byte channel) => channel <= 10 ? channel / 255d / 12.92 : Math.Pow((channel / 255d + 0.055) / 1.055, 2.4);
    }
}
