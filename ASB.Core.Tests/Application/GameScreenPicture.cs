using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using ARKBreedingStats.ocr;
using ASB.Application;
using static ARKBreedingStats.ocr.OcrTemplate;

namespace ASB.Core.Tests.Application
{
    /// <summary>
    /// Draws an inventory with the characters of a template, like the game would display it.
    /// </summary>
    internal static class GameScreenPicture
    {
        public static ScreenImage Draw(OcrTemplate template, IReadOnlyDictionary<OcrLabels, string> texts)
        {
            var (width, height) = (template.resolutionWidth, template.resolutionHeight);
            var pixels = new byte[width * height * 4];
            // the background is dark, but not black
            for (var i = 0; i < pixels.Length; i++) pixels[i] = (byte)(i % 4 == 3 ? 255 : 40 + i % 23);
            foreach (var (label, text) in texts) DrawText(template.UsedLabelRectangles[(int)label], text);
            return new ScreenImage(width, height, pixels);

            void DrawText(Rectangle area, string text)
            {
                var x = area.X + 2;
                foreach (var c in text)
                {
                    if (c == ' ')
                    {
                        x += area.Height / 2;
                        continue;
                    }
                    var pattern = template.RecognitionPatterns.Texts.Single(t => t.Text == c.ToString()).Patterns.OrderBy(p => Math.Max(0, p.HeightWithOffset - area.Height)).First();
                    for (var i = 0; i < pattern.Width; i++)
                        for (var j = 0; j < pattern.Height && j + pattern.YOffset < area.Height; j++)
                            if (pattern[i, j]) pixels.AsSpan(((area.Y + pattern.YOffset + j) * width + x + i) * 4, 3).Fill(240);
                    x += pattern.Width + 1;
                }
            }
        }
    }
}
