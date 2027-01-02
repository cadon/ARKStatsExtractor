// The recognition of characters of the original application works with bitmaps of Windows Forms and asks for unknown characters in a dialog.
// Only the few functions it needs are defined here, so it works without a window and can be tested.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;

namespace System.Drawing
{
    /// <summary>
    /// Pixels in memory, 32 bit per pixel in the order blue, green, red, alpha.
    /// </summary>
    public class Image
    {
        internal Image(int width, int height, byte[] pixels)
        {
            Width = width;
            Height = height;
            // the original classes read it with pointers
            Pixels = GC.AllocateUninitializedArray<byte>(width * height * 4, true);
            pixels.AsSpan(0, Pixels.Length).CopyTo(Pixels);
        }

        public int Width { get; }
        public int Height { get; }
        public PixelFormat PixelFormat => PixelFormat.Format32bppArgb;
        internal byte[] Pixels { get; }
    }

    public sealed class Bitmap : Image
    {
        internal Bitmap(int width, int height, byte[] pixels) : base(width, height, pixels) { }

        public BitmapData LockBits(Rectangle area, ImageLockMode mode, PixelFormat format) =>
            new() { Width = Width, Height = Height, Stride = Width * 4, PixelFormat = PixelFormat, Scan0 = Runtime.InteropServices.Marshal.UnsafeAddrOfPinnedArrayElement(Pixels, 0) };

        public void UnlockBits(BitmapData data) { }
    }
}

namespace System.Drawing.Imaging
{
    public enum PixelFormat { Format24bppRgb, Format32bppArgb }

    public enum ImageLockMode { ReadOnly, ReadWrite }

    public sealed class BitmapData
    {
        public int Width { get; init; }
        public int Height { get; init; }
        public int Stride { get; init; }
        public PixelFormat PixelFormat { get; init; }
        public IntPtr Scan0 { get; init; }
    }
}

namespace ARKBreedingStats.ocr
{
    /// <summary>
    /// Gives the recognition access to the known characters.
    /// </summary>
    public sealed class ArkOcr
    {
        public static ArkOcr Ocr { get; } = new();

        public OcrTemplate ocrConfig;

        public static byte HslLightness(byte r, byte g, byte b) => (byte)((Math.Max(r, Math.Max(g, b)) + Math.Min(r, Math.Min(g, b))) / 2);
    }

    /// <summary>
    /// The original control displays the recognized characters.
    /// </summary>
    public sealed class OCRControl
    {
        internal void AddLetterToRecognized(PatternMatching.RecognizedCharData letter) { }
    }
}

namespace ARKBreedingStats.ocr.PatternMatching
{
    /// <summary>
    /// Collects the characters that are not known, the user can enter them later.
    /// </summary>
    internal sealed class RecognitionTrainingForm
    {
        private readonly RecognizedCharData _character;

        public RecognitionTrainingForm(RecognizedCharData character, bool[,] image) => _character = character;

        public static List<RecognizedCharData> Unknown { get; } = new();

        /// <returns>Null would stop the recognition, an empty text skips the character.</returns>
        public string Prompt()
        {
            Unknown.Add(_character);
            return string.Empty;
        }
    }
}
