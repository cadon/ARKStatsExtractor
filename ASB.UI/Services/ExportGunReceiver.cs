using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ARKBreedingStats.Library;
using ASB.Application;
using ASB.Infrastructure;
using ASB.UI.Localization;

namespace ASB.UI.Services
{
    /// <summary>
    /// Shows or adds the creatures that are received from the game with the mod Export Gun.
    /// </summary>
    public sealed class ExportGunReceiver : IDisposable
    {
        private const int MaxReceived = 50;

        private readonly ExportGunConnection _connection;
        private readonly LibraryService _library;
        private readonly CreatureImportService _import;
        private readonly ServerSettingsService _server;
        private readonly ImportDefaults _defaults;
        private readonly PreferencesStore _preferences;
        private readonly AddFlow _flow;
        private readonly AppState _state;
        private readonly Toaster _toaster;
        private readonly Browser _browser;
        private readonly IDesktop _desktop;
        private readonly GameOverlay _overlay;
        private readonly Texts _texts;
        private readonly Display _display;
        private readonly List<CreatureDraft> _received = new();

        public ExportGunReceiver(ExportGunConnection connection, LibraryService library, CreatureImportService import, ServerSettingsService server, ImportDefaults defaults, PreferencesStore preferences,
            AddFlow flow, AppState state, Toaster toaster, Browser browser, IDesktop desktop, GameOverlay overlay, Texts texts, Display display)
        {
            _connection = connection;
            _library = library;
            _import = import;
            _server = server;
            _defaults = defaults;
            _preferences = preferences;
            _flow = flow;
            _state = state;
            _toaster = toaster;
            _browser = browser;
            _desktop = desktop;
            _overlay = overlay;
            _texts = texts;
            _display = display;
            _connection.Received = Handle;
        }

        /// <summary>
        /// Creatures that were not added yet, the newest first.
        /// </summary>
        public IReadOnlyList<CreatureDraft> Received => _received;

        public void Connect(bool newToken = false)
        {
            if (newToken || !ExportGunConnection.IsToken(_preferences.Current.ExportGunToken)) _preferences.Update(p => p.ExportGunToken = ExportGunConnection.CreateToken());
            _ = _connection.ListenAsync(_preferences.Current.ExportGunToken);
        }

        public void ConnectAtStart()
        {
            if (_preferences.Current.ExportGunConnectAtStart) Connect();
        }

        public Task OpenAsync(CreatureDraft draft) => _state.GuardAsync(() =>
        {
            _received.Remove(draft);
            _flow.Use(draft);
            _state.Go(_flow.Path);
            return Task.CompletedTask;
        });

        public void Dismiss(CreatureDraft draft)
        {
            _received.Remove(draft);
            _state.Refresh();
        }

        private string Handle(ExportGunMessage message)
        {
            if (_library.Current == null) return null;
            switch (message)
            {
                case ReceivedCreatureMessage creature: return ShowCreature(creature);
                case ReceivedStatusMessage status: SetStatus(status); break;
                case ReceivedServerMessage server when _preferences.Current.ServerSettingsFromExportGun && _server.UseExported(server.Json, server.Hash):
                    _toaster.Show(_texts["Configuração do servidor recebida do jogo"]);
                    break;
            }
            return null;
        }

        private string ShowCreature(ReceivedCreatureMessage message)
        {
            var result = _import.ImportExportGunText(message.Json, _library.Current);
            _desktop.RequestAttention();
            if (result.Draft is not { } draft)
            {
                _toaster.ShowError(_texts["Uma criatura recebida não foi importada"], result.Problem == ImportProblem.UnknownSpecies
                    ? _texts["A espécie não é conhecida. Em Configurações, “Jogo e mods”, baixe os valores novos do jogo ou ative o mod da criatura."] : _texts["O conteúdo não é uma criatura."]);
                return null;
            }

            _defaults.Complete(draft);
            if (_preferences.Current.ImportSound) _ = _browser.BeepAsync();
            if (_preferences.Current.AddExportedAutomatically)
            {
                var creature = _library.Add(draft);
                _overlay.InformImported(draft, true);
                if (draft.Existing != null) _toaster.Show(_texts["{0} foi atualizada", creature.name]);
                else _toaster.ShowUndo(_texts["{0} foi salva", creature.name], _texts["Desfazer: salvar {0}", creature.name], () => { _library.Remove(new[] { creature }); return Task.CompletedTask; });
            }
            else
            {
                _received.RemoveAll(d => d.Guid == draft.Guid);
                _received.Insert(0, draft);
                if (_received.Count > MaxReceived) _received.RemoveAt(MaxReceived);
                _state.Refresh();
                _toaster.ShowAction(_texts["Recebida do jogo: {0}", draft.Name], _texts["Ver níveis"], () => OpenAsync(draft));
            }
            return _preferences.Current.ApplyNamePatternOnImport ? draft.Name : null;
        }

        private void SetStatus(ReceivedStatusMessage message)
        {
            var creature = _library.Creatures.FirstOrDefault(c => c.ArkId == message.ArkId);
            if (creature == null) return;
            var (status, flags) = (creature.Status, creature.flags);
            var isDead = message.Flag == CreatureFlags.Dead;
            _library.Update(new[] { creature }, c =>
            {
                if (isDead) c.Status = CreatureStatus.Dead;
                else c.flags |= CreatureFlags.Neutered;
            });
            _toaster.ShowUndo(isDead ? _texts["{0}: {1}", creature.name, _display.Status(CreatureStatus.Dead)] : _texts["{0} foi castrada", creature.name], _texts["Desfazer: situação de {0}", creature.name], () =>
            {
                _library.Update(new[] { creature }, c => (c.Status, c.flags) = (status, flags));
                return Task.CompletedTask;
            });
        }

        public void Dispose()
        {
            // another window can use the connection already
            if (_connection.Received != Handle) return;
            _connection.Received = null;
            _connection.Stop();
        }
    }
}
