using System;
using System.Threading.Tasks;
using ASB.Application;
using ASB.Infrastructure;
using ASB.UI.Localization;
using Microsoft.AspNetCore.Components;

namespace ASB.UI.Services
{
    /// <param name="Answer">Label of the button that starts the action.</param>
    public sealed record Question(string Title, string Text, string Answer, Func<Task> Action);

    /// <summary>
    /// State shared by all pages: size of the window, search and the question before something gets lost.
    /// </summary>
    public sealed class AppState
    {
        private readonly NavigationManager _navigation;
        private readonly AddFlow _flow;

        public AppState(NavigationManager navigation, AddFlow flow)
        {
            _navigation = navigation;
            _flow = flow;
        }

        public event Action Changed;

        /// <summary>
        /// The window has space for a panel next to the content.
        /// </summary>
        public bool IsWide { get; private set; } = true;

        /// <summary>
        /// The window has space for a panel next to the table of the library.
        /// </summary>
        public bool IsRoomy { get; private set; }

        public string Query { get; private set; } = string.Empty;

        /// <summary>
        /// Action that waits for the confirmation that the unsaved creature can be discarded.
        /// </summary>
        public Func<Task> PendingLoss { get; private set; }

        /// <summary>
        /// Something the user has to confirm.
        /// </summary>
        public Question Question { get; private set; }

        public void Ask(Question question)
        {
            Question = question;
            Changed?.Invoke();
        }

        public async Task AnswerAsync(bool confirmed)
        {
            var question = Question;
            Question = null;
            if (confirmed && question != null) await question.Action();
            Changed?.Invoke();
        }

        public void SetWidth(bool wide, bool roomy)
        {
            (IsWide, IsRoomy) = (wide, roomy);
            Changed?.Invoke();
        }

        /// <summary>
        /// Displays the page again after a state of the view changed.
        /// </summary>
        public void Refresh() => Changed?.Invoke();

        public void Search(string query)
        {
            Query = query ?? string.Empty;
            Changed?.Invoke();
        }

        /// <summary>
        /// Asks the user first if the creature in progress would get lost.
        /// </summary>
        public async Task GuardAsync(Func<Task> action)
        {
            if (!_flow.InProgress)
            {
                await action();
                return;
            }
            PendingLoss = action;
            Changed?.Invoke();
        }

        public async Task AnswerLossAsync(bool discard)
        {
            var action = PendingLoss;
            PendingLoss = null;
            if (discard && action != null)
            {
                _flow.Discard();
                await action();
            }
            Changed?.Invoke();
        }

        public void Go(string path) => _navigation.NavigateTo(path.TrimStart('/'));
    }
}
