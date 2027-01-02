using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ASB.Application;
using ASB.Infrastructure;
using ASB.UI.Localization;

namespace ASB.UI.Services
{
    /// <summary>
    /// Actions with creatures and library files, with a message about the result.
    /// </summary>
    public sealed class LibraryActions
    {
        private readonly LibraryService _library;
        private readonly CreatureExchangeService _exchange;
        private readonly PreferencesStore _preferences;
        private readonly ExportFolder _exportFolder;
        private readonly IDesktop _desktop;
        private readonly AppState _state;
        private readonly Toaster _toaster;
        private readonly Texts _texts;
        private readonly Display _display;
        private readonly CreatureImage _image;
        private readonly Browser _browser;

        public LibraryActions(LibraryService library, CreatureExchangeService exchange, PreferencesStore preferences, ExportFolder exportFolder, IDesktop desktop,
            AppState state, Toaster toaster, Texts texts, Display display, CreatureImage image, Browser browser)
        {
            _library = library;
            _exchange = exchange;
            _preferences = preferences;
            _exportFolder = exportFolder;
            _desktop = desktop;
            _state = state;
            _toaster = toaster;
            _texts = texts;
            _display = display;
            _image = image;
            _browser = browser;
        }

        private FileType SettingsFiles => new(_texts["Configurações do ARK Smart Breeding"], "json");

        private FileType LibraryFiles => new(_texts["Biblioteca do ARK Smart Breeding"], "asb");

        #region Creatures

        public void Remove(IReadOnlyCollection<Creature> creatures)
        {
            var removed = creatures.ToArray();
            _library.Remove(removed);
            var text = removed.Length == 1 ? _texts["{0} foi removida", removed[0].name] : _texts["{0} criaturas removidas", removed.Length];
            var label = removed.Length == 1 ? _texts["Desfazer: remover {0}", removed[0].name] : _texts["Desfazer: remover {0} criaturas", removed.Length];
            _toaster.ShowUndo(text, label, () =>
            {
                _library.Restore(removed);
                _toaster.Show(removed.Length == 1 ? _texts["{0} voltou para a biblioteca", removed[0].name] : _texts["As criaturas voltaram para a biblioteca"]);
                return Task.CompletedTask;
            });
        }

        public void SetStatus(IReadOnlyCollection<Creature> creatures, CreatureStatus status)
        {
            var before = creatures.ToDictionary(c => c, c => c.Status);
            _library.Update(creatures, c => c.Status = status);
            _toaster.ShowUndo(creatures.Count == 1 ? _texts["Situação de {0}: {1}", creatures.First().name, _display.Status(status)] : _texts["Situação de {0} criaturas: {1}", creatures.Count, _display.Status(status)],
                _texts["Desfazer: mudar a situação"], () =>
                {
                    _library.Update(before.Keys, c => c.Status = before[c]);
                    return Task.CompletedTask;
                });
        }

        public void SaveLevels(LevelEdits edits)
        {
            var creatures = edits.ChangedOf(_library.Creatures);
            if (creatures.Length == 0) return;
            var before = creatures.ToDictionary(c => c, c => (c.levelsWild, c.levelsMutated));
            _library.Update(creatures, edits.ApplyTo);
            _toaster.ShowUndo(_texts.Count(creatures.Length, "Níveis de {0} criatura salvos", "Níveis de {0} criaturas salvos"), _texts["Desfazer: editar níveis"], () =>
            {
                _library.Update(before.Keys, c => (c.levelsWild, c.levelsMutated) = before[c]);
                return Task.CompletedTask;
            });
        }

        /// <summary>
        /// Starts the cooldown of a creature that just mated.
        /// </summary>
        public void StartCooldown(Creature creature)
        {
            var breeding = creature.Species.breeding;
            if (breeding == null) return;
            var before = creature.cooldownUntil;
            _library.Update(new[] { creature }, c => c.cooldownUntil = DateTime.Now.AddSeconds(breeding.matingCooldownMinAdjusted));
            _toaster.ShowUndo(_texts["{0} está em cooldown até {1}", creature.name, _display.Date(creature.cooldownUntil!.Value)], _texts["Desfazer: cooldown de {0}", creature.name], () =>
            {
                _library.Update(new[] { creature }, c => c.cooldownUntil = before);
                return Task.CompletedTask;
            });
        }

        /// <summary>
        /// Changes creatures with an undo that restores the properties these actions can change.
        /// </summary>
        private void Change(IReadOnlyCollection<Creature> creatures, Action<Creature> change, string text, string undoLabel, string detail = null)
        {
            var before = creatures.ToDictionary(c => c, c => (c.levelsWild, c.colors, c.flags, c.cooldownUntil, c.growingUntil, c.growingLeft, c.growingPaused));
            _library.Update(creatures, change);
            _toaster.ShowUndo(text, undoLabel, () =>
            {
                _library.Update(before.Keys, c =>
                {
                    (c.levelsWild, c.colors, c.flags, c.cooldownUntil, c.growingUntil, c.growingLeft, c.growingPaused) = before[c];
                    c.RecalculateCreatureValues(_library.Current.getWildLevelStep());
                });
                return Task.CompletedTask;
            }, detail);
        }

        private bool AnyFor(IReadOnlyCollection<Creature> creatures, string problem)
        {
            if (creatures.Count == 0) _toaster.Show(problem);
            return creatures.Count > 0;
        }

        public void StartCooldowns(IEnumerable<Creature> creatures)
        {
            var mated = creatures.Where(c => c.Species.breeding != null).ToArray();
            if (AnyFor(mated, _texts["Estas espécies não acasalam"]))
                Change(mated, c => c.cooldownUntil = DateTime.Now.AddSeconds(c.Species.breeding.matingCooldownMinAdjusted), _texts["Cooldown iniciado"], _texts["Desfazer: iniciar o cooldown"]);
        }

        public void ClearCooldowns(IEnumerable<Creature> creatures)
        {
            var waiting = creatures.Where(c => c.cooldownUntil > DateTime.Now).ToArray();
            if (AnyFor(waiting, _texts["Nenhuma está em cooldown"])) Change(waiting, c => c.cooldownUntil = null, _texts["Cooldown encerrado"], _texts["Desfazer: encerrar o cooldown"]);
        }

        public void SetGrown(IEnumerable<Creature> creatures)
        {
            var growing = creatures.Where(c => c.growingPaused || c.growingUntil > DateTime.Now).ToArray();
            if (AnyFor(growing, _texts["Todas já são adultas"]))
                Change(growing, c => (c.growingPaused, c.growingUntil, c.growingLeft) = (false, null, TimeSpan.Zero), _texts.Count(growing.Length, "{0} marcada como adulta", "{0} marcadas como adultas"), _texts["Desfazer: marcar como adulta"]);
        }

        public void ApplyMutagen(IEnumerable<Creature> creatures)
        {
            var suitable = creatures.Where(CreatureChanges.CanGetMutagen).ToArray();
            if (AnyFor(suitable, _texts["Só vale para criaturas domadas que ainda não receberam Mutagen"]))
                Change(suitable, c => CreatureChanges.ApplyMutagen(c, _library.Current.getWildLevelStep()), _texts.Count(suitable.Length, "Mutagen aplicado em {0} criatura", "Mutagen aplicado em {0} criaturas"),
                    _texts["Desfazer: aplicar Mutagen"], _texts["Os níveis selvagens de vida, energia, peso e dano subiram."]);
        }

        public void FixColors(IEnumerable<Creature> creatures)
        {
            var wrong = creatures.Where(c => c.colors != null && !c.colors.SequenceEqual(CreatureChanges.FirstOfSameColors(c.colors))).ToArray();
            if (AnyFor(wrong, _texts["Nenhuma cor precisa de correção"]))
                Change(wrong, c => c.colors = CreatureChanges.FirstOfSameColors(c.colors), _texts.Count(wrong.Length, "Cores de {0} criatura corrigidas", "Cores de {0} criaturas corrigidas"),
                    _texts["Desfazer: corrigir cores"], _texts["Desfaça se você usa mods que adicionam cores."]);
        }

        public void OpenWiki(Species species) => _desktop.OpenWebsite("https://ark.wiki.gg/wiki/" + Uri.EscapeDataString(species.name));

        public void CopyBreedingValues(IReadOnlyCollection<Creature> creatures)
        {
            _desktop.SetClipboard(new ClipboardContent(_exchange.WriteBreedingValues(creatures)));
            _toaster.Show(_texts["Texto copiado"], _texts["Com os valores que os filhotes herdam."]);
        }

        public async Task SaveExportGunFilesAsync(IReadOnlyCollection<Creature> creatures)
        {
            if (await _desktop.PickFolderAsync(_texts["Onde salvar os arquivos do Export Gun"]) is not { } folder) return;
            await SaveFilesAsync(folder, () => Task.FromResult(CreatureExchangeService.SaveExportGunFiles(creatures, folder)));
        }

        public async Task SaveImagesAsync(IReadOnlyCollection<Creature> creatures)
        {
            if (await _desktop.PickFolderAsync(_texts["Onde salvar as imagens"]) is not { } folder) return;
            await SaveFilesAsync(folder, async () =>
            {
                var isDark = await _browser.IsDarkAsync();
                foreach (var creature in creatures)
                {
                    var (svg, height) = _image.Create(creature, isDark);
                    await File.WriteAllBytesAsync(CreatureExchangeService.FreePath(folder, creature, ".png"), await _browser.RenderSvgAsync(svg, CreatureImage.Width, height));
                }
                return creatures.Count;
            });
        }

        private async Task SaveFilesAsync(string folder, Func<Task<int>> save)
        {
            try
            {
                var count = await save();
                _toaster.ShowAction(_texts.Count(count, "{0} arquivo salvo", "{0} arquivos salvos"), _texts["Abrir a pasta"], () => { _desktop.ShowFolder(folder); return Task.CompletedTask; });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _toaster.ShowError(_texts["Os arquivos não foram salvos"], _texts["Escolha outra pasta ou verifique o espaço em disco."]);
            }
        }

        public void Copy(IReadOnlyCollection<Creature> creatures)
        {
            _desktop.SetClipboard(_exchange.Write(creatures));
            _toaster.Show(_texts.Count(creatures.Count, "{0} criatura copiada", "{0} criaturas copiadas"));
        }

        public async Task CopyImageAsync(params Creature[] creatures)
        {
            var (svg, width, height) = _image.CreateSheet(creatures, await _browser.IsDarkAsync());
            _desktop.SetClipboardImage(await _browser.RenderSvgAsync(svg, width, height));
            _toaster.Show(_texts["Imagem copiada"], _texts["Cole em uma conversa. Dono, tribo e servidor não aparecem."]);
        }

        public void CopyTable(IReadOnlyCollection<Creature> creatures)
        {
            _desktop.SetClipboard(new ClipboardContent(_exchange.WriteTable(creatures)));
            _toaster.Show(_texts["Tabela copiada"], _texts["Cole em uma planilha."]);
        }

        public async Task SaveTableAsync(IReadOnlyCollection<Creature> creatures)
        {
            var path = await _desktop.PickSaveFileAsync(_texts["Salvar tabela"], _library.Name + ".tsv", new FileType(_texts["Tabela com tabulações"], "tsv"));
            if (path == null) return;
            try
            {
                // spreadsheet applications only recognize the encoding with a byte order mark
                await File.WriteAllTextAsync(path, _exchange.WriteTable(creatures), new UTF8Encoding(true));
                _toaster.ShowAction(_texts["Tabela salva: {0}", Path.GetFileName(path)], _texts["Abrir a pasta"], () => { _desktop.ShowFolder(path); return Task.CompletedTask; });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _toaster.ShowError(_texts["A tabela não foi salva"], _texts["Verifique se o arquivo está aberto em outro programa."]);
            }
        }

        public void CopyCommand(string command, string warning = null)
        {
            if (string.IsNullOrEmpty(command)) return;
            _desktop.SetClipboard(new ClipboardContent(command));
            _toaster.Show(_texts["Comando copiado"], warning ?? _texts["Cole no console do jogo."]);
        }

        #endregion

        #region Library files

        /// <param name="game">Id of the game</param>
        public Task NewLibraryAsync(string game, bool keepServer) => _state.GuardAsync(async () =>
        {
            var path = await _desktop.PickSaveFileAsync(_texts["Criar biblioteca"], _texts["Nova biblioteca"] + LibraryFile.Extension, LibraryFiles);
            if (path != null) Try(() => _library.Create(path, game, keepServer));
        });

        public Task OpenLibraryAsync() => _state.GuardAsync(async () =>
        {
            var paths = await _desktop.PickFilesAsync(_texts["Abrir biblioteca"], false, LibraryFiles);
            if (paths.Count == 1) OpenLibrary(paths[0]);
        });

        public Task OpenRecentAsync(string path) => _state.GuardAsync(() =>
        {
            OpenLibrary(path);
            return Task.CompletedTask;
        });

        private void OpenLibrary(string path)
        {
            if (!Try(() => _library.Open(path))) return;
            _toaster.ForgetUndo();
            _toaster.Show(_texts["Biblioteca “{0}” aberta", _library.Name], _texts.Count(_library.Creatures.Count, "{0} criatura", "{0} criaturas"));
        }

        public Task ReloadLibraryAsync() => _state.GuardAsync(() =>
        {
            if (Try(_library.Reload)) _toaster.ForgetUndo();
            return Task.CompletedTask;
        });

        public async Task SaveLibraryAsAsync()
        {
            var path = await _desktop.PickSaveFileAsync(_texts["Salvar biblioteca como"], _library.Name + LibraryFile.Extension, LibraryFiles);
            if (path == null) return;
            try
            {
                await _library.SaveAsAsync(path);
                _toaster.Show(_texts["Biblioteca salva como “{0}”", _library.Name]);
            }
            catch (LibraryFileException) { /* displayed as a problem of the library */ }
        }

        public async Task MergeLibraryAsync()
        {
            var paths = await _desktop.PickFilesAsync(_texts["Juntar outra biblioteca"], false, LibraryFiles);
            if (paths.Count == 0) return;
            var before = _library.Creatures.Count;
            if (Try(() => _library.Merge(paths[0])))
                _toaster.Show(_texts["Bibliotecas juntadas"], _texts.Count(_library.Creatures.Count - before, "{0} criatura nova", "{0} criaturas novas"));
        }

        public void RestoreBackup(string path)
        {
            if (!Try(() => _library.RestoreBackup(path))) return;
            _toaster.ForgetUndo();
            _toaster.Show(_texts["Backup restaurado"], _texts["A versão anterior também ficou guardada nos backups."]);
        }

        #endregion

        #region Settings

        public async Task ExportSettingsAsync()
        {
            var path = await _desktop.PickSaveFileAsync(_texts["Salvar configurações"], _texts["Configurações"] + " ARK Smart Breeding.json", SettingsFiles);
            if (path == null) return;
            try
            {
                _preferences.Export(path);
                _toaster.Show(_texts["Configurações salvas"], Path.GetFileName(path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _toaster.ShowError(_texts["As configurações não foram salvas"], _texts["Escolha outra pasta ou verifique o espaço em disco."]);
            }
        }

        public async Task ImportSettingsAsync()
        {
            var paths = await _desktop.PickFilesAsync(_texts["Usar configurações salvas"], false, SettingsFiles);
            if (paths.Count == 0) return;
            var before = Path.Combine(_preferences.Folder, "preferences-before-import.json");
            try
            {
                _preferences.Export(before);
                if (!_preferences.Import(paths[0]))
                {
                    _toaster.ShowError(_texts["Este arquivo não tem configurações"], _texts["Escolha um arquivo criado por “Salvar configurações”."]);
                    return;
                }
                _library.UpdateServer(_ => { });
                _toaster.ShowUndo(_texts["Configurações aplicadas"], _texts["Desfazer: usar configurações salvas"], () =>
                {
                    _preferences.Import(before);
                    _library.UpdateServer(_ => { });
                    return Task.CompletedTask;
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _toaster.ShowError(_texts["As configurações não foram lidas"], _texts["Verifique se o arquivo está aberto em outro programa."]);
            }
        }

        #endregion

        public async Task ChooseExportFolderAsync()
        {
            var folder = await _desktop.PickFolderAsync(_texts["Pasta das criaturas exportadas"], _exportFolder.Path);
            if (folder == null) return;
            _preferences.Update(p => p.ExportFolder = folder);
            UseExportFolder(folder);
        }

        public async Task AddExportFolderAsync()
        {
            var folder = await _desktop.PickFolderAsync(_texts["Pasta das criaturas exportadas"], _exportFolder.Path);
            if (folder == null || _exportFolder.Paths.Contains(folder, StringComparer.OrdinalIgnoreCase)) return;
            _preferences.Update(p => p.MoreExportFolders.Add(folder));
            UseExportFolder(_exportFolder.Path);
        }

        public void RemoveExportFolder(string folder)
        {
            _preferences.Update(p => p.MoreExportFolders.RemoveAll(f => string.Equals(f, folder, StringComparison.OrdinalIgnoreCase)));
            UseExportFolder(_exportFolder.Path);
        }

        public void UseExportFolder(string folder)
        {
            _exportFolder.Use(folder, _preferences.Current.ExportFolderWatched, _preferences.Current.MoreExportFolders);
            _library.Refresh();
        }

        private bool Try(Action action)
        {
            try
            {
                action();
                return true;
            }
            catch (LibraryFileException ex)
            {
                _toaster.ShowError(_texts["A biblioteca não foi aberta"], Problems.Describe(_texts, ex));
                return false;
            }
        }
    }
}
