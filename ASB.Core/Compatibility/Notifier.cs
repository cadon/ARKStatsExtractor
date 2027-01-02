using System;
using System.Windows.Forms;

namespace ARKBreedingStats.utils
{
    public enum NotificationLevel { Information, Warning, Error }

    /// <summary>
    /// Receives the messages the original application displays in message boxes.
    /// </summary>
    public static class Notifier
    {
        public static event Action<string, NotificationLevel> Notified;

        public static void Notify(string message, NotificationLevel level) => Notified?.Invoke(message, level);
    }

    internal static class MessageBoxes
    {
        public static void ShowMessageBox(string message, string title = null, MessageBoxIcon icon = MessageBoxIcon.Error, bool displayCopyMessageButton = false)
            => Notifier.Notify(message, icon == MessageBoxIcon.Error ? NotificationLevel.Error : NotificationLevel.Warning);

        public static void ExceptionMessageBox(Exception ex, string messageBeforeException = null, string title = null)
            => Notifier.Notify(string.IsNullOrEmpty(messageBeforeException) ? ex.Message : $"{messageBeforeException}\n{ex.Message}", NotificationLevel.Error);
    }
}
