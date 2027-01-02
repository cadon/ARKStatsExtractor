// The linked files of the original application use a few types of Windows Forms.
// They are defined here with the behaviour needed without a window. Messages are passed to the application via Notifier.

using ARKBreedingStats.utils;
using System.Collections.Generic;
using System.Windows.Forms;

namespace System.Windows.Forms
{
    public enum MessageBoxButtons { OK, OKCancel, YesNo, YesNoCancel }

    public enum MessageBoxIcon { None, Error, Question, Warning, Exclamation, Information }

    public enum DialogResult { None, OK, Cancel, Yes, No }

    public static class MessageBox
    {
        /// <summary>
        /// Reports the message. Questions are never answered with yes, because nobody was asked.
        /// </summary>
        public static DialogResult Show(string text, string caption = null, MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None)
        {
            Notifier.Notify(text, icon is MessageBoxIcon.Error ? NotificationLevel.Error : NotificationLevel.Warning);
            return buttons switch
            {
                MessageBoxButtons.OK => DialogResult.OK,
                MessageBoxButtons.YesNo => DialogResult.No,
                _ => DialogResult.Cancel
            };
        }
    }

    public static class DataFormats
    {
        public const string UnicodeText = "UnicodeText";
    }

    public sealed class DataObject
    {
        private readonly Dictionary<string, string> _data = new();

        public void SetData(string format, string data) => _data[format] = data;

        public string GetData(string format) => _data.GetValueOrDefault(format);
    }

    /// <summary>
    /// Doesn't use the clipboard of the system. The application passes the content to or from the system.
    /// </summary>
    public static class Clipboard
    {
        private static DataObject _content = new();

        public static void SetDataObject(DataObject data, bool copy) => _content = data;

        public static DataObject GetDataObject() => _content;

        public static bool TryGetData(string format, out string data) => (data = _content.GetData(format)) != null;

        public static string GetText() => _content.GetData(DataFormats.UnicodeText) ?? string.Empty;
    }

    /// <summary>
    /// Used as a list entry by TimerListEntry in the original application.
    /// </summary>
    public sealed class ListViewItem
    {
        public List<ListViewSubItem> SubItems { get; } = new() { new ListViewSubItem(), new ListViewSubItem() };

        public sealed class ListViewSubItem { public string Text { get; set; } }
    }
}

namespace ARKBreedingStats.utils
{
    internal static class ClipboardHandler
    {
        public static bool SetText(string text, out string error)
        {
            error = null;
            var data = new DataObject();
            data.SetData(DataFormats.UnicodeText, text);
            Clipboard.SetDataObject(data, true);
            return true;
        }

        public static void Clear() => Clipboard.SetDataObject(new DataObject(), true);
    }
}

namespace ARKBreedingStats.uiControls
{
    /// <summary>
    /// Enums of the control StatWeighting of the original application, used by the calculation of breeding pairs.
    /// </summary>
    public static class StatWeighting
    {
        public enum StatValuePreference { Indifferent, Low, High }

        public enum StatValueEvenOdd { Indifferent, Odd, Even }
    }
}
