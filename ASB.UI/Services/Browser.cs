using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ASB.Infrastructure;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace ASB.UI.Services
{
    /// <summary>
    /// Functions of asb.js.
    /// </summary>
    public sealed class Browser : IAsyncDisposable
    {
        private readonly Lazy<Task<IJSObjectReference>> _module;
        private readonly Dictionary<SpeciesImage, (int key, Task sent)> _thumbnails = new();

        public Browser(IJSRuntime js) => _module = new(() => js.InvokeAsync<IJSObjectReference>("import", "./_content/ASB.UI/asb.js").AsTask());

        public ValueTask StartAsync<T>(DotNetObjectReference<T> app) where T : class => Call("start", app);
        public ValueTask SetAppearanceAsync(string theme, string size, string accent, string language) => Call("setAppearance", theme, size, accent, language);
        public ValueTask<bool> IsDarkAsync() => Call<bool>("isDark");
        public ValueTask FocusAsync(params string[] selectors) => Call("focus", selectors);
        /// <param name="isNewPage">Scrolls to the top and focuses the heading.</param>
        public ValueTask SetTitleAsync(string title, bool isNewPage) => Call("setTitle", title, isNewPage);
        public ValueTask OpenDialogAsync<T>(ElementReference dialog, DotNetObjectReference<T> owner, string id) where T : class => Call("openDialog", dialog, owner, id);
        /// <summary>
        /// Returns the focus after the dialog was removed.
        /// </summary>
        public ValueTask CloseDialogAsync(string id) => Call("closeDialog", id);
        public ValueTask HidePopoverAsync(string id) => Call("hidePopover", id);
        public ValueTask<bool> IsToastHeldAsync() => Call<bool>("toastHeld");
        public ValueTask BeepAsync(bool good = true) => Call("beep", good);

        /// <param name="file">Content of an audio file.</param>
        /// <returns>False if the format is not supported.</returns>
        public ValueTask<bool> PlayAsync(byte[] file) => Call<bool>("play", file);

        /// <returns>The image as PNG with twice the size, so it's sharp on every screen.</returns>
        public ValueTask<byte[]> RenderSvgAsync(string svg, int width, int height) => Call<byte[]>("renderSvg", svg, width, height);

        /// <param name="colors">Red, green and blue of each region, null if the region has no color.</param>
        public ValueTask DrawCreatureAsync(ElementReference canvas, byte[] picture, byte[] mask, int[][] colors) => Call("drawCreature", canvas, picture, mask, colors);

        /// <summary>
        /// Draws a small picture for a list. Each picture is only sent once, because a list has the same species many times.
        /// </summary>
        public async ValueTask DrawThumbnailAsync(ElementReference canvas, SpeciesImage image, int[][] colors)
        {
            if (!_thumbnails.TryGetValue(image, out var thumbnail))
            {
                var key = _thumbnails.Count;
                _thumbnails[image] = thumbnail = (key, Call("addThumbnail", key, image.Picture, image.Mask).AsTask());
            }
            await thumbnail.sent;
            await Call("drawThumbnail", canvas, thumbnail.key, colors);
        }

        private async ValueTask Call(string name, params object[] arguments)
        {
            try { await (await _module.Value).InvokeVoidAsync(name, arguments); }
            catch (JSDisconnectedException) { /* the window was closed */ }
        }

        private async ValueTask<T> Call<T>(string name, params object[] arguments)
        {
            try { return await (await _module.Value).InvokeAsync<T>(name, arguments); }
            catch (JSDisconnectedException) { return default; }
        }

        public async ValueTask DisposeAsync()
        {
            if (!_module.IsValueCreated) return;
            try { await (await _module.Value).DisposeAsync(); }
            catch (JSDisconnectedException) { /* the window was closed */ }
        }
    }
}
