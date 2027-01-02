using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using ASB.Application;

namespace ASB.UI.Services
{
    public enum OverlayTone { Normal, Good, Warning }

    /// <param name="At">Position of the value on the screen, the text is displayed next to it.</param>
    public sealed record OverlayLevel(Rectangle At, string Text, OverlayTone Tone);

    public sealed record OverlaySection(string Title, IReadOnlyList<string> Lines);

    /// <summary>
    /// Everything that is displayed above the game.
    /// </summary>
    public sealed record OverlayContent(IReadOnlyList<OverlaySection> Sections, IReadOnlyList<OverlayLevel> Levels, string Info, OverlayTone InfoTone, OverlayPreferences Placement);

    /// <summary>
    /// The window of the game: pictures of it, texts above it. Implemented by the desktop application and the development host.
    /// </summary>
    public interface IGameScreen
    {
        /// <summary>
        /// True if the user is in the game at the moment.
        /// </summary>
        bool IsActive(string process);

        /// <param name="activate">Brings the game to the front first and returns to this application afterwards.</param>
        /// <returns>Null if the game is not running or its window is minimized.</returns>
        Task<ScreenImage> CaptureAsync(string process, bool activate);

        /// <returns>Null if the file is not a picture.</returns>
        ScreenImage Load(string path);

        /// <summary>
        /// Draws each character of a font like the game does, white on black.
        /// </summary>
        /// <param name="height">Height of the line of text.</param>
        /// <returns>Null if the file is not a font.</returns>
        IReadOnlyList<(string text, ScreenImage picture)> DrawCharacters(string fontFile, int height, string characters);

        /// <returns>Null if there is no picture in the clipboard.</returns>
        ScreenImage GetClipboardImage();

        /// <returns>False if the game is not running.</returns>
        bool ShowOverlay(OverlayContent content, string process);

        void HideOverlay();

        /// <summary>
        /// Listens for "species level number".
        /// </summary>
        /// <returns>False if there is no microphone or no speech recognition for the language of Windows.</returns>
        bool StartListening(IReadOnlyList<string> species, int maxLevel, int levelStep, Action<string, int> heard);

        void StopListening();
    }
}
