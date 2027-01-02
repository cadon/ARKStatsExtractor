using System;
using ASB.Application;
using ASB.Infrastructure;
using ASB.UI.Services;
using Microsoft.AspNetCore.Components;

namespace ASB.UI.Components
{
    /// <summary>
    /// Component that shows the library. It is displayed again if the library or the state of the application changes.
    /// </summary>
    public abstract class PageBase : ComponentBase, IDisposable
    {
        [Inject] protected LibraryService Library { get; set; }
        [Inject] protected PreferencesStore Preferences { get; set; }
        [Inject] protected AppState State { get; set; }
        [Inject] protected Toaster Toaster { get; set; }
        [Inject] protected Browser Browser { get; set; }
        [Inject] protected Display Display { get; set; }

        protected override void OnInitialized()
        {
            Library.Changed += Refresh;
            State.Changed += Refresh;
        }

        protected virtual void OnChange() { }

        private void Refresh() => _ = InvokeAsync(() =>
        {
            OnChange();
            StateHasChanged();
        });

        public void Dispose()
        {
            Library.Changed -= Refresh;
            State.Changed -= Refresh;
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing) { }
    }
}
