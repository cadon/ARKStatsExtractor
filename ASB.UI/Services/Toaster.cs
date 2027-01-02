using System;
using System.Threading.Tasks;

namespace ASB.UI.Services
{
    /// <param name="Action">Null if there is nothing to do.</param>
    /// <param name="ActionLabel">Null if the action is to undo.</param>
    /// <param name="UndoLabel">Longer text of the undo action for the page.</param>
    public sealed record Toast(string Text, string Detail = null, bool IsError = false, Func<Task> Action = null, string ActionLabel = null, string UndoLabel = null);

    /// <summary>
    /// Short messages after an action, with the possibility to undo it.
    /// </summary>
    public sealed class Toaster
    {
        public event Action Changed;

        public Toast Current { get; private set; }

        /// <summary>
        /// The last action that can be undone. It is also available when the message is not displayed anymore.
        /// </summary>
        public Toast LastUndo { get; private set; }

        /// <summary>
        /// Text for screen readers.
        /// </summary>
        public string Announcement { get; private set; } = string.Empty;

        public void Show(string text, string detail = null) => Set(new Toast(text, detail));

        public void ShowError(string text, string detail = null) => Set(new Toast(text, detail, true));

        /// <param name="label">Text of the button on the page, e.g. "Desfazer: remover Rex".</param>
        public void ShowUndo(string text, string label, Func<Task> undo, string detail = null)
        {
            var toast = new Toast(text, detail, false, undo, null, label);
            LastUndo = toast;
            Set(toast);
        }

        public void ShowAction(string text, string label, Func<Task> action) => Set(new Toast(text, null, false, action, label));

        public async Task RunAsync(Toast toast)
        {
            if (toast?.Action == null) return;
            if (LastUndo == toast) LastUndo = null;
            Dismiss();
            await toast.Action();
        }

        public void ForgetUndo()
        {
            LastUndo = null;
            Changed?.Invoke();
        }

        public void Dismiss()
        {
            Current = null;
            Changed?.Invoke();
        }

        public void Say(string text)
        {
            // the same text again has to be a change, otherwise it is not read
            Announcement = text == Announcement ? text + "\u00a0" : text;
            Changed?.Invoke();
        }

        private void Set(Toast toast)
        {
            Current = toast;
            Say(toast.Detail == null ? toast.Text : $"{toast.Text}. {toast.Detail}");
        }
    }
}
