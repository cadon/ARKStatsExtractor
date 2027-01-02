using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ASB.Application;
using ASB.Infrastructure;
using ASB.UI.Localization;

namespace ASB.UI.Services
{
    /// <summary>
    /// Imports creatures from files, the clipboard and savegames.
    /// </summary>
    public sealed class ImportActions : IDisposable
    {
        private const int MaxNewFiles = 100;

        private readonly LibraryService _library;
        private readonly CreatureImportService _import;
        private readonly CombinationService _combinations;
        private readonly ExportFolder _folder;
        private readonly SavegameService _savegame;
        private readonly SavegameDownload _download;
        private readonly PreferencesStore _store;
        private readonly CreatureExchangeService _exchange;
        private readonly IDesktop _desktop;
        private readonly AddFlow _flow;
        private readonly AppState _state;
        private readonly Toaster _toaster;
        private readonly Texts _texts;
        private readonly Browser _browser;
        private readonly Preferences _preferences;
        private readonly ServerSettingsService _server;
        private readonly ImportDefaults _defaults;
        private readonly ExportedFiles _files;
        private readonly GameOverlay _overlay;
        private SynchronizationContext _context;
        private DateTime _newestSeen;

        public ImportActions(LibraryService library, CreatureImportService import, CombinationService combinations, ExportFolder folder, SavegameService savegame, SavegameDownload download, PreferencesStore store, CreatureExchangeService exchange,
            IDesktop desktop, AddFlow flow, AppState state, Toaster toaster, Texts texts, Browser browser, Preferences preferences, ServerSettingsService server, ImportDefaults defaults, ExportedFiles files, GameOverlay overlay)
        {
            _library = library;
            _import = import;
            _combinations = combinations;
            _folder = folder;
            _savegame = savegame;
            _download = download;
            _store = store;
            _exchange = exchange;
            _desktop = desktop;
            _flow = flow;
            _state = state;
            _toaster = toaster;
            _texts = texts;
            _browser = browser;
            _preferences = preferences;
            _server = server;
            _defaults = defaults;
            _files = files;
            _overlay = overlay;
        }

        /// <summary>
        /// Files the game or a mod saves for a creature.
        /// </summary>
        private FileType CreatureFiles => new(_texts["Criaturas exportadas"], "ini", "sav", "json");

        public Task OpenAsync(string path) => _state.GuardAsync(() =>
        {
            // the levels are only correct with the settings of the server the creature is from
            var newServer = _preferences.ServerSettingsFromExportGun && _server.UseServerOf(path);
            var result = _flow.Open(path);
            if (newServer) _toaster.Show(_texts["Configuração do servidor atualizada"], _texts["O mod Export Gun exportou outra junto com a criatura."]);
            if (result.Draft == null) _toaster.ShowError(_texts["O arquivo não foi importado"], Problems.Describe(_texts, result, path));
            else _state.Go(_flow.Path);
            return Task.CompletedTask;
        });

        /// <summary>
        /// Shows one creature, several are added directly.
        /// </summary>
        public async Task PickAsync()
        {
            var paths = await _desktop.PickFilesAsync(_texts["Escolher criaturas exportadas"], true, CreatureFiles);
            await OpenAsync(paths);
        }

        public async Task OpenAsync(IReadOnlyList<string> paths)
        {
            if (paths.Count == 1) await OpenAsync(paths[0]);
            else if (paths.Count > 1) ConfirmAndAddAll(paths);
        }

        /// <summary>
        /// Many files take some time and change the library a lot, so they could be a mistake.
        /// </summary>
        /// <param name="added">Called after the import, not if the user cancelled it.</param>
        public void ConfirmAndAddAll(IReadOnlyList<string> paths, Action added = null)
        {
            if (_preferences.ConfirmImportOver is 0 || paths.Count <= _preferences.ConfirmImportOver) Add();
            else
                _state.Ask(new Question(_texts["Importar {0} criaturas?", paths.Count], _texts["Isso pode levar um tempo. As que têm mais de um resultado ficam para você abrir depois."], _texts["Importar todas"], () =>
                {
                    Add();
                    return Task.CompletedTask;
                }));

            void Add()
            {
                AddAll(paths);
                added?.Invoke();
            }
        }

        public async Task OpenDroppedAsync(string[] names, byte[][] contents)
        {
            var folder = Path.Combine(Path.GetTempPath(), "ARK Smart Breeding Modern UI", Guid.NewGuid().ToString("N"));
            var paths = new List<string>();
            var ignored = 0;
            for (var i = 0; i < names.Length; i++)
            {
                var name = Path.GetFileName(names[i]);
                if (!CreatureImportService.IsSupported(name))
                {
                    ignored++;
                    continue;
                }
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, name);
                await File.WriteAllBytesAsync(path, contents[i]);
                paths.Add(path);
            }
            if (paths.Count == 0 && ignored > 0) _toaster.ShowError(_texts["O arquivo não foi importado"], _texts["Use um arquivo .ini, .sav ou .json exportado pelo jogo."]);
            await OpenAsync(paths);
        }

        /// <summary>
        /// Adds all creatures with a clear result. The others have to be opened separately.
        /// </summary>
        public void AddAll(IReadOnlyList<string> paths)
        {
            var added = new List<(Creature creature, bool isNew)>();
            var open = new List<string>();
            foreach (var path in paths)
            {
                if (_preferences.ServerSettingsFromExportGun) _server.UseServerOf(path);
                var draft = _import.Import(path, _library.Current).Draft;
                if (draft != null) _defaults.Complete(draft);
                _combinations.ChooseIfOnlyOne(draft, _library.Current);
                if (draft == null || draft.Outcome is { } outcome && !(outcome.Success && outcome.HasUniqueResults && outcome.IsConsistent))
                {
                    open.Add(string.IsNullOrWhiteSpace(draft?.Name) ? Path.GetFileName(path) : draft.Name);
                    if (draft != null) _overlay.InformImported(draft, false);
                }
                else
                {
                    added.Add((_library.Add(draft), draft.Existing == null));
                    _overlay.InformImported(draft, true);
                    _files.Handle(path);
                }
            }
            if (added.Count > 0 && _preferences.CopyNameAfterImport) _desktop.SetClipboard(new ClipboardContent(added[^1].creature.name));
            if (_preferences.ImportSound) _ = _browser.BeepAsync(added.Count > 0);

            var isNew = added.Where(a => a.isNew).Select(a => a.creature).ToArray();
            var text = _texts.Count(isNew.Length, "{0} criatura adicionada", "{0} criaturas adicionadas");
            var updated = added.Count - isNew.Length;
            if (updated > 0) text += ", " + _texts.Count(updated, "{0} atualizada", "{0} atualizadas");
            var detail = open.Count == 0 ? null
                : _texts.Count(open.Count, "{0} arquivo precisa ser aberto separadamente:", "{0} arquivos precisam ser abertos separadamente:") + " " + Shortened(open);
            if (added.Count == 0) _toaster.ShowError(_texts["Nenhuma criatura foi adicionada"], detail);
            else if (isNew.Length == added.Count && detail == null) _toaster.ShowUndo(text, _texts["Desfazer importação"], () => { _library.Remove(isNew); return Task.CompletedTask; });
            else _toaster.Show(text, detail);
        }

        public async Task ImportSavegameAsync()
        {
            var paths = await _desktop.PickFilesAsync(_texts["Escolher um savegame do Evolved"], false, new FileType(_texts["Savegame do ARK Survival Evolved"], "ark", "gz"));
            if (paths.Count == 0) return;
            _toaster.Show(_texts["Lendo o savegame…"], _texts["Isso pode levar alguns minutos."]);
            try
            {
                await AddSavegameAsync(paths[0]);
            }
            catch (InvalidDataException ex)
            {
                _toaster.ShowError(_texts["O savegame não foi importado"], ex.Message);
            }
        }

        /// <param name="password">Not encrypted.</param>
        /// <returns>False if the user should enter the password again.</returns>
        public async Task<bool> ImportSavegameAsync(SavegameServer server, string password, IProgress<double> progress, CancellationToken cancellation)
        {
            string path = null;
            try
            {
                path = await _download.DownloadAsync(server, password, progress, cancellation);
                await AddSavegameAsync(path, server.Name);
            }
            catch (InvalidDataException ex)
            {
                _toaster.ShowError(_texts["O savegame não foi importado"], ex.Message);
            }
            catch (OperationCanceledException) { /* the user stopped it */ }
            catch (SavegameDownloadException ex) when (ex.Problem == SavegameDownloadProblem.UnknownCertificate)
            {
                _state.Ask(new Question(_texts["Confiar no servidor {0}?", server.Name],
                    _texts["O certificado dele não é confirmado por uma autoridade, o que é comum em servidores alugados. Compare a impressão digital com a do painel do servidor: {0}", ex.Certificate], _texts["Confiar e baixar"],
                    async () =>
                    {
                        _store.Update(_ => server.TrustedCertificate = ex.Certificate);
                        await ImportSavegameAsync(server, password, progress, cancellation);
                    }));
            }
            catch (SavegameDownloadException ex)
            {
                _toaster.ShowError(_texts["O savegame não foi baixado"], ex.Problem switch
                {
                    SavegameDownloadProblem.WrongLogin => _texts["O servidor recusou o usuário ou a senha."],
                    SavegameDownloadProblem.FileNotFound => _texts["O arquivo não existe no servidor. Confira o endereço."],
                    SavegameDownloadProblem.InvalidAddress => _texts["O endereço não é válido."],
                    SavegameDownloadProblem.NoWriteAccess => _texts["Não foi possível gravar os arquivos. Verifique o espaço em disco."],
                    _ => _texts["Não foi possível conectar. Tente de novo mais tarde."]
                });
                return ex.Problem != SavegameDownloadProblem.WrongLogin;
            }
            finally
            {
                if (path != null) File.Delete(path);
            }
            return true;
        }

        private async Task AddSavegameAsync(string path, string serverName = null)
        {
            var added = await _savegame.ImportAsync(path, serverName);
            _toaster.Show(_texts["Savegame importado"], _texts.Count(added, "{0} criatura nova, as outras foram atualizadas.", "{0} criaturas novas, as outras foram atualizadas."));
        }

        /// <summary>
        /// Adds creatures of a table with tabs, exported by the original application or this one.
        /// </summary>
        public async Task ImportTableAsync()
        {
            var paths = await _desktop.PickFilesAsync(_texts["Escolher uma tabela de criaturas"], false, new FileType(_texts["Tabela com tabulações"], "tsv", "txt"));
            if (paths.Count == 0) return;
            var creatures = _exchange.ReadTable(paths[0], out var problem);
            if (creatures.Count == 0)
            {
                _toaster.ShowError(_texts["Nenhuma criatura foi encontrada na tabela"], problem);
                return;
            }
            foreach (var c in creatures) _library.Add(c);
            _toaster.ShowUndo(_texts.Count(creatures.Count, "{0} criatura adicionada", "{0} criaturas adicionadas"), _texts["Desfazer importação"],
                () => { _library.Remove(creatures); return Task.CompletedTask; });
        }

        /// <summary>
        /// Uses a creature that was copied in this or the original application.
        /// </summary>
        public async Task PasteAsync()
        {
            var creature = _exchange.Read(_desktop.GetClipboard());
            if (creature == null)
            {
                _toaster.ShowError(_texts["Não há uma criatura copiada"], _texts["Use “Copiar criatura” na biblioteca, neste ou no aplicativo original."]);
                return;
            }
            await _state.GuardAsync(() =>
            {
                _flow.Use(creature);
                _state.Go("/adicionar/resultado");
                return Task.CompletedTask;
            });
        }

        /// <summary>
        /// Informs the user about new files in the export folder.
        /// </summary>
        public void WatchFolder()
        {
            _newestSeen = DateTime.Now;
            _context = SynchronizationContext.Current;
            _folder.Changed += OnFolderChanged;
        }

        private void OnFolderChanged()
        {
            // the library must only be changed in the context of the interface
            if (_context == null) ShowNewFiles();
            else _context.Post(_ => ShowNewFiles(), null);
        }

        private void ShowNewFiles()
        {
            var files = _folder.Files(MaxNewFiles, out _).Where(f => f.Date > _newestSeen).ToArray();
            if (files.Length == 0) return;
            var file = files[0];
            _newestSeen = file.Date;
            _desktop.RequestAttention();
            if (_preferences.AddExportedAutomatically)
            {
                AddAll(files.Select(f => f.Path).ToArray());
                return;
            }
            if (_preferences.ImportSound) _ = _browser.BeepAsync();
            _toaster.ShowAction(_texts["Nova criatura exportada: {0}", string.IsNullOrEmpty(file.Name) ? file.Species?.DescriptiveName : file.Name], _texts["Ver níveis"], () => OpenAsync(file.Path));
        }

        private string Shortened(IReadOnlyList<string> names) => names.Count <= 3 ? _texts.List(names) : _texts["{0} e mais {1}", string.Join(", ", names.Take(2)), names.Count - 2];

        public void Dispose() => _folder.Changed -= OnFolderChanged;
    }
}
