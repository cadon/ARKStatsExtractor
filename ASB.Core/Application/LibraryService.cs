using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ARKBreedingStats.values;
using ASB.Infrastructure;

namespace ASB.Application
{
    public enum SaveState { Saved, Pending, Saving, Failed }

    /// <summary>
    /// The opened library. All changes are made with this class, so records, parents and the file stay consistent.
    /// </summary>
    public sealed class LibraryService : IDisposable
    {
        private static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(1.5);
        private static readonly TimeSpan BackupInterval = TimeSpan.FromMinutes(5);

        private readonly GameData _gameData;
        private readonly PreferencesStore _preferences;
        private readonly TopStatsService _topStats;
        private readonly SemaphoreSlim _writing = new(1, 1);
        private CancellationTokenSource _pendingSave;
        private LibraryFile _file;
        private int _revision;
        private int _savedRevision;

        public LibraryService(GameData gameData, PreferencesStore preferences, TopStatsService topStats)
        {
            _gameData = gameData;
            _preferences = preferences;
            _topStats = topStats;
        }

        /// <summary>
        /// The library or one of its creatures was changed.
        /// </summary>
        public event Action Changed;
        public event Action SaveStateChanged;

        /// <summary>
        /// Increased by each change of the settings of the server, so results calculated before can be recognized.
        /// </summary>
        public int ServerVersion { get; private set; }

        public CreatureCollection Current { get; private set; }
        public string FilePath => _file?.Path;
        public string Name => FilePath == null ? null : Path.GetFileNameWithoutExtension(FilePath);
        public SaveState SaveState { get; private set; }
        public LibraryFileException SaveError { get; private set; }
        public DateTime? SavedAt { get; private set; }

        /// <summary>
        /// Mods the library uses without available values.
        /// </summary>
        public IReadOnlyList<string> MissingMods { get; private set; } = Array.Empty<string>();

        /// <summary>
        /// Creatures that exist, i.e. without the placeholders for unknown parents and creatures of missing mods.
        /// </summary>
        public IReadOnlyList<Creature> Creatures { get; private set; } = Array.Empty<Creature>();

        public int CreaturesOfUnknownSpecies { get; private set; }
        public bool IsAsa => Current?.Game == Ark.Asa;
        public bool EventMultipliers { get; private set; }

        public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ARK Smart Breeding", "Biblioteca" + LibraryFile.Extension);

        #region File

        /// <summary>
        /// Opens the last used library or creates one if there is none.
        /// </summary>
        /// <returns>The reason if the last library could not be opened.</returns>
        public LibraryFileException OpenLast(string defaultPath)
        {
            var last = _preferences.Current.LastLibrary;
            LibraryFileException problem = null;
            foreach (var path in new[] { last, defaultPath }.Where(p => !string.IsNullOrEmpty(p)).Distinct())
            {
                if (path != last && !File.Exists(path)) continue;
                try
                {
                    Open(path);
                    return problem;
                }
                catch (LibraryFileException ex)
                {
                    problem ??= ex;
                }
            }
            // never replace a file that exists but cannot be read
            Create(File.Exists(defaultPath) ? AvailablePath(defaultPath) : defaultPath, Ark.Asa);
            return problem;
        }

        public void Open(string path)
        {
            FlushBeforeLeaving();
            var file = new LibraryFile(path);
            var library = file.Load();
            Use(library, file);
            _preferences.Update(p => p.AddRecentLibrary(file.Path));
        }

        /// <param name="keepServer">Uses the settings of the server of the current library, otherwise the ones of the official servers.</param>
        public void Create(string path, string game, bool keepServer = false)
        {
            FlushBeforeLeaving();
            var library = new CreatureCollection { Game = game, creatures = new List<Creature>() };
            if (keepServer && Current is { } current)
            {
                library.serverMultipliers = current.serverMultipliers?.Copy(true);
                library.serverMultipliersEvents = current.serverMultipliersEvents?.Copy(true);
                library.ServerSettingsUriSource = current.ServerSettingsUriSource;
                (library.maxWildLevel, library.maxDomLevel, library.maxServerLevel, library.maxChartLevel) = (current.maxWildLevel, current.maxDomLevel, current.maxServerLevel, current.maxChartLevel);
                (library.considerWildLevelSteps, library.wildLevelStep, library.allowMoreThanHundredImprinting) = (current.considerWildLevelSteps, current.wildLevelStep, current.allowMoreThanHundredImprinting);
            }
            Use(library, new LibraryFile(path));
            _preferences.Update(p => p.AddRecentLibrary(_file.Path));
            MarkChanged();
        }

        public async Task SaveAsAsync(string path)
        {
            _file = new LibraryFile(path);
            _preferences.Update(p => p.AddRecentLibrary(_file.Path));
            _revision++;
            await SaveAsync(true);
            if (SaveError != null) throw SaveError;
        }

        /// <summary>
        /// Loads the library again, e.g. because another application changed the file. Changes that are not saved get lost.
        /// </summary>
        public void Reload()
        {
            _pendingSave?.Cancel();
            _savedRevision = _revision;
            Open(FilePath);
        }

        /// <summary>
        /// Adds the creatures of another library file to this one.
        /// </summary>
        /// <returns>Number of creatures of the file.</returns>
        public int Merge(string path)
        {
            var other = new LibraryFile(path).Load();
            AssignSpecies(other);
            var creatures = other.creatures.Where(c => c.Species != null).ToArray();
            foreach (var c in creatures) c.RecalculateCreatureValues(Current.getWildLevelStep());
            Current.MergeCreatureList(creatures);
            ParentLinker.LinkAll(Current);
            UpdateGenerations(Current.creatures);
            MarkChanged();
            return creatures.Count(c => !c.flags.HasFlag(CreatureFlags.Placeholder));
        }

        private void Use(CreatureCollection library, LibraryFile file)
        {
            var missingMods = _gameData.Load(library);
            _file = file;
            Current = library;
            CreatureCollection.CurrentCreatureCollection = library;
            MissingMods = missingMods;
            EventMultipliers = false;
            library.tags ??= new List<string>();

            AssignSpecies(library);
            var removed = ParentLinker.LinkAll(library);
            foreach (var c in library.creatures) c.InitializeFlags();
            UpdateGenerations(library.creatures);
            Recalculate();
            _revision = _savedRevision = removed > 0 ? 1 : 0;
            SaveError = null;
            SavedAt = null;
            SetSaveState(SaveState.Saved);
            Refresh();
        }

        private static void AssignSpecies(CreatureCollection library)
        {
            library.creatures ??= new List<Creature>();
            foreach (var c in library.creatures)
                if (Values.V.SpeciesByBlueprint(c.speciesBlueprint) is { } species) c.Species = species;
            foreach (var c in library.creaturesValues ?? new List<CreatureValues>())
                if (Values.V.SpeciesByBlueprint(c.speciesBlueprint) is { } species) c.Species = species;
        }

        private void FlushBeforeLeaving()
        {
            _pendingSave?.Cancel();
            if (_file == null || _revision == _savedRevision) return;
            SaveAsync(false).GetAwaiter().GetResult();
            if (SaveError != null) throw SaveError;
        }

        #endregion

        #region Saving

        private void MarkChanged()
        {
            _revision++;
            Refresh();
            _pendingSave?.Cancel();
            var pending = _pendingSave = new CancellationTokenSource();
            SetSaveState(SaveState.Pending);
            var context = SynchronizationContext.Current;
            _ = Task.Delay(SaveDelay, pending.Token).ContinueWith(_ =>
            {
                // the library is only read on the thread that changes it
                if (context != null) context.Post(async _ => await SaveAsync(false), null);
                else SaveAsync(false).GetAwaiter().GetResult();
            }, pending.Token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
        }

        /// <param name="overwriteChanges">Also save if another application changed the file.</param>
        public async Task SaveAsync(bool overwriteChanges = false)
        {
            _pendingSave?.Cancel();
            var file = _file;
            var revision = _revision;
            var json = file.Serialize(Current);
            var backupCount = _preferences.Current.BackupCount;
            SetSaveState(SaveState.Saving);
            await _writing.WaitAsync().ConfigureAwait(false);
            try
            {
                await Task.Run(() => file.Write(json, backupCount, BackupInterval, overwriteChanges)).ConfigureAwait(false);
                if (file != _file) return;
                _savedRevision = revision;
                SaveError = null;
                SavedAt = DateTime.Now;
                SetSaveState(_revision == revision ? SaveState.Saved : SaveState.Pending);
            }
            catch (LibraryFileException ex)
            {
                if (file != _file) return;
                SaveError = ex;
                SetSaveState(SaveState.Failed);
            }
            finally
            {
                _writing.Release();
            }
        }

        /// <summary>
        /// Saves changes that still wait, e.g. before the application is closed.
        /// </summary>
        /// <returns>False if the changes could not be saved.</returns>
        public bool SaveNow()
        {
            try
            {
                FlushBeforeLeaving();
                return true;
            }
            catch (LibraryFileException)
            {
                return false;
            }
        }

        public bool HasUnsavedChanges => _revision != _savedRevision;

        public IReadOnlyList<FileInfo> Backups() => _file?.Backups() ?? Array.Empty<FileInfo>();

        /// <summary>
        /// Opens a backup. The current content is kept as another backup, the file itself is replaced with the next save.
        /// </summary>
        public void RestoreBackup(string backupPath)
        {
            FlushBeforeLeaving();
            var file = _file;
            var library = new LibraryFile(backupPath).Load();
            Use(library, file);
            MarkChanged();
        }

        private void SetSaveState(SaveState state)
        {
            SaveState = state;
            SaveStateChanged?.Invoke();
        }

        #endregion

        #region Creatures

        /// <summary>
        /// Adds a creature or updates it if it exists.
        /// </summary>
        /// <returns>The creature in the library.</returns>
        public Creature Add(CreatureDraft draft)
        {
            var levelStep = Current.getWildLevelStep();
            var tags = draft.Tags;
            var creature = Add(draft.ToCreature(levelStep));
            creature.tags = tags;
            creature.ColorIdsAlsoPossible = draft.OtherPossibleColors;
            // the parents could be recognized only now
            if (MutationResolutionService.Resolve(creature, Current))
            {
                SeparateMutationsOfChildren(creature);
                MarkChanged();
            }
            return creature;
        }

        public Creature Add(Creature creature)
        {
            creature.RecalculateCreatureValues(Current.getWildLevelStep());
            creature.RecalculateNewMutations();
            Current.DeletedCreatureGuids?.Remove(creature.guid);
            Current.MergeCreatureList(new[] { creature });

            var saved = Current.creatures.First(c => c.guid == creature.guid);
            foreach (var child in ChildrenOf(saved.guid))
            {
                if (child.motherGuid == saved.guid) child.Mother = saved;
                if (child.fatherGuid == saved.guid) child.Father = saved;
                child.RecalculateNewMutations();
            }
            ParentLinker.Link(Current, new[] { saved });
            SeparateMutationsOfChildren(saved);
            UpdateGenerations(Current.creatures.Where(c => c.speciesBlueprint == saved.speciesBlueprint).ToArray());
            MarkChanged();
            return saved;
        }

        /// <summary>
        /// The creatures can be added in any order, so the levels of a child are maybe only clear with a parent that was added later.
        /// </summary>
        private void SeparateMutationsOfChildren(Creature parent)
        {
            foreach (var child in ChildrenOf(parent.guid).ToArray())
                if (MutationResolutionService.Resolve(child, Current)) SeparateMutationsOfChildren(child);
        }

        /// <summary>
        /// Use <see cref="Restore"/> to undo.
        /// </summary>
        public void Remove(IEnumerable<Creature> creatures)
        {
            foreach (var c in creatures.ToArray()) Current.DeleteCreature(c);
            Current.RemoveUnlinkedPlaceholders();
            MarkChanged();
        }

        public void Restore(IEnumerable<Creature> creatures)
        {
            var restored = creatures.ToArray();
            Current.DeletedCreatureGuids?.RemoveAll(guid => restored.Any(c => c.guid == guid));
            Current.MergeCreatureList(restored);
            ParentLinker.Link(Current, Current.creatures.ToArray());
            MarkChanged();
        }

        /// <summary>
        /// Changes creatures and updates everything that depends on them.
        /// </summary>
        public void Update(IReadOnlyCollection<Creature> creatures, Action<Creature> change)
        {
            foreach (var c in creatures)
            {
                change(c);
                c.InitializeFlags();
                c.RecalculateCreatureValues(Current.getWildLevelStep());
                c.RecalculateNewMutations();
            }
            foreach (var child in creatures.SelectMany(c => ChildrenOf(c.guid)).Distinct().ToArray()) child.RecalculateNewMutations();
            Current.ResetExistingColors();
            MarkChanged();
        }

        public void SetParents(Creature creature, Creature mother, Creature father)
        {
            creature.Mother = mother;
            creature.Father = father;
            Current.RemoveUnlinkedPlaceholders();
            if (MutationResolutionService.Resolve(creature, Current)) SeparateMutationsOfChildren(creature);
            UpdateGenerations(Current.creatures.Where(c => c.speciesBlueprint == creature.speciesBlueprint).ToArray());
            Update(new[] { creature }, _ => { });
        }

        /// <summary>
        /// Changes something that doesn't influence creatures, e.g. notes or timers.
        /// </summary>
        public void Update(Action<CreatureCollection> change)
        {
            change(Current);
            MarkChanged();
        }

        public IEnumerable<Creature> ChildrenOf(Guid guid) => Current.creatures.Where(c => c.motherGuid == guid || c.fatherGuid == guid);

        /// <summary>
        /// True if the first creature is an ancestor of the second one. Such a creature cannot be its child.
        /// </summary>
        public static bool IsAncestor(Creature ancestor, Creature of)
        {
            var visited = new HashSet<Guid>();
            var next = new Stack<Creature>(new[] { of });
            while (next.TryPop(out var c))
            {
                if (c == null || !visited.Add(c.guid)) continue;
                if (c.guid == ancestor.guid) return true;
                next.Push(c.Mother);
                next.Push(c.Father);
            }
            return false;
        }

        private static void UpdateGenerations(IReadOnlyCollection<Creature> creatures)
        {
            foreach (var c in creatures) c.generation = -1;
            foreach (var c in creatures) c.RecalculateAncestorGenerations();
        }

        #endregion

        #region Server and mods

        /// <summary>
        /// Changes the settings of the server, then calculates the values of all creatures.
        /// </summary>
        /// <param name="exportGunHash">Id of the settings if they were exported by the mod Export Gun.</param>
        public void UpdateServer(Action<CreatureCollection> change, string exportGunHash = null)
        {
            change(Current);
            Current.ServerMultipliersHash = exportGunHash;
            ServerVersion++;
            _gameData.ApplyServer(Current, EventMultipliers);
            Recalculate();
            MarkChanged();
        }

        /// <summary>
        /// Calculates something with other multipliers, then uses the ones of the library again.
        /// </summary>
        public T WithOtherServer<T>(ServerMultipliers server, Func<T> calculate)
        {
            var before = Current.serverMultipliers;
            Current.serverMultipliers = server;
            _gameData.ApplyServer(Current, false);
            try { return calculate(); }
            finally
            {
                Current.serverMultipliers = before;
                _gameData.ApplyServer(Current, EventMultipliers);
            }
        }

        /// <summary>
        /// Uses the multipliers of the event for raising and taming. This is not saved, because events end.
        /// </summary>
        public void UseEventMultipliers(bool use)
        {
            EventMultipliers = use;
            _gameData.ApplyServer(Current, use);
            Refresh();
        }

        /// <summary>
        /// Changes the game or mods. Creatures of species that are not available anymore are kept in the file.
        /// </summary>
        public void UpdateGame(string game, IEnumerable<string> modIds)
        {
            var ids = modIds.Where(id => id != Ark.Asa).ToList();
            Current.modIDs = ids;
            Current.Game = game;
            LoadGameData();
            MarkChanged();
        }

        /// <summary>
        /// Uses the current files with the values of the game. The library is not changed.
        /// </summary>
        public void ReloadGameData()
        {
            if (Current == null) return;
            LoadGameData();
            Refresh();
        }

        private void LoadGameData()
        {
            MissingMods = _gameData.Load(Current);
            foreach (var c in Current.creatures) c.Species = null;
            AssignSpecies(Current);
            Recalculate();
        }

        #endregion

        /// <summary>
        /// Call after a preference was changed that influences the records.
        /// </summary>
        public void Refresh()
        {
            if (Current == null) return;
            Creatures = Current.creatures.Where(c => c.Species != null && c.levelsWild != null && !c.flags.HasFlag(CreatureFlags.Placeholder)).ToArray();
            CreaturesOfUnknownSpecies = Current.creatures.Count(c => c.Species == null && !c.flags.HasFlag(CreatureFlags.Placeholder));
            _topStats.Update(Current);
            Changed?.Invoke();
        }

        private void Recalculate()
        {
            foreach (var c in Current.creatures) c.RecalculateCreatureValues(Current.getWildLevelStep());
        }

        private static string AvailablePath(string path)
        {
            for (var i = 2; ; i++)
            {
                var candidate = Path.Combine(Path.GetDirectoryName(path)!, $"{Path.GetFileNameWithoutExtension(path)} {i}{Path.GetExtension(path)}");
                if (!File.Exists(candidate)) return candidate;
            }
        }

        public void Dispose() => SaveNow();
    }
}
