using System;
using System.Threading.Tasks;
using ASB.Application;
using ASB.Infrastructure;
using ASB.UI.Localization;

namespace ASB.UI.Services
{
    /// <summary>
    /// Search and installation of new versions of the application. The state is kept when the user visits another page.
    /// </summary>
    public sealed class AppUpdate
    {
        private readonly AppUpdateService _service;
        private readonly Preferences _preferences;
        private readonly IDesktop _desktop;
        private readonly AppState _state;
        private readonly Toaster _toaster;
        private readonly Texts _texts;

        public AppUpdate(AppUpdateService service, Preferences preferences, IDesktop desktop, AppState state, Toaster toaster, Texts texts)
        {
            _service = service;
            _preferences = preferences;
            _desktop = desktop;
            _state = state;
            _toaster = toaster;
            _texts = texts;
        }

        public event Action Changed;

        /// <summary>
        /// New version, null if none was found.
        /// </summary>
        public AppRelease Release { get; private set; }
        public bool IsBusy { get; private set; }

        /// <summary>
        /// Part of the download that is finished, 0 to 1. Null if nothing is downloaded.
        /// </summary>
        public double? Progress { get; private set; }

        public bool CanInstall => Release?.Download != null && _desktop.CanUpdate;

        /// <summary>
        /// Only informs the user about versions that were not ignored. Without a connection nothing is displayed.
        /// </summary>
        public async Task CheckAtStartAsync()
        {
            _service.RemoveDownloads();
            if (!_preferences.CheckForUpdates) return;
            try
            {
                Release = await _service.FindAsync(_desktop.Version);
            }
            catch (AppUpdateException)
            {
                return;
            }
            if (Release == null || Release.Version.ToString() == _preferences.IgnoredVersion) return;
            _toaster.ShowAction(_texts["A versão {0} do aplicativo está disponível", Release.Version], _texts["Ver"], () =>
            {
                _state.Go("/configuracoes");
                return Task.CompletedTask;
            });
        }

        public Task CheckAsync() => RunAsync(async () =>
        {
            Release = await _service.FindAsync(_desktop.Version);
            if (Release == null) _toaster.Show(_texts["Você já tem a versão mais nova"]);
        });

        public Task InstallAsync() => _state.GuardAsync(() => RunAsync(async () =>
        {
            Progress = 0;
            var folder = await _service.DownloadAsync(Release, _desktop.Program, new Progress<double>(value =>
            {
                // the end is reported after the download is finished
                if (Progress == null || value - Progress < .01) return;
                Progress = value;
                Changed?.Invoke();
            }));
            _desktop.Update(folder);
        }));

        private async Task RunAsync(Func<Task> action)
        {
            if (IsBusy) return;
            IsBusy = true;
            Changed?.Invoke();
            try
            {
                await action();
            }
            catch (AppUpdateException ex)
            {
                _toaster.ShowError(_texts["A atualização não foi concluída"], ex.Problem switch
                {
                    AppUpdateProblem.NoConnection => _texts["Verifique a conexão com a internet e tente de novo."],
                    AppUpdateProblem.NoWriteAccess => _texts["Não foi possível gravar os arquivos. Verifique o espaço em disco."],
                    _ => _texts["O arquivo recebido não é válido, por isso não foi usado."]
                });
            }
            finally
            {
                IsBusy = false;
                Progress = null;
                Changed?.Invoke();
            }
        }
    }
}
