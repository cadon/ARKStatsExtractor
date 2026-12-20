using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ARKBreedingStats.values;
using AsaSavegameToolkit.Porcelain;
using SavegameToolkit;
using SavegameToolkit.Arrays;
using SavegameToolkit.Structs;
using SavegameToolkit.Types;
using SavegameToolkitAdditions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Creature = ARKBreedingStats.Library.Creature;
using SavegameCreature = AsaSavegameToolkit.Porcelain.Creature;
using GameObjectExtensions = SavegameToolkitAdditions.GameObjectExtensions;
using AsaSavegameToolkit.Plumbing.Readers;
using AsaSavegameToolkit.Plumbing.Records;
using AsaSavegameToolkit.Plumbing.Utilities;
using Microsoft.Extensions.Logging.Abstractions;

namespace ARKBreedingStats
{

    public class ImportSavegame
    {
        private readonly double _gameTime;

        // AsaSaveGame.GameTime is shifted by this offset (time since the ASA launch), while the creature
        // properties like NextAllowedMatingTime use the raw save game time.
        private const double AsaGameTimeOffset = 100_000_000;

        // Cooldowns beyond this are not plausible for a mating cooldown and indicate a stale or otherwise
        // incompatible save value (e.g. cryopodded creatures can store a value from a different time base).
        private const double MaxPlausibleCooldownSeconds = 30 * 24 * 60 * 60;

        private ImportSavegame(double gameTime)
        {
            _gameTime = gameTime;
        }

        /// <summary>
        /// Imports the creatures of the given savegame file (ASE or ASA are detected automatically).
        /// </summary>
        /// <param name="silent">If true, no message boxes are shown, e.g. for automatic imports. Unknown species are skipped in that case.</param>
        /// <returns>True if the collection was changed (creatures added or updated).</returns>
        public static async Task<bool> ImportCollectionFromSavegame(CreatureCollection creatureCollection, string filename, string serverName, bool silent = false)
        {
            byte[] first16Bytes = new byte[16];
            using (FileStream fs = new FileStream(filename, FileMode.Open, FileAccess.Read))
            {
                fs.ReadExactly(first16Bytes, 0, 16);
            }
            string checkString = System.Text.ASCIIEncoding.ASCII.GetString(first16Bytes);
            bool isAsaSavegame = checkString.Contains("SQLite format");
            var creatures = await (isAsaSavegame ? ImportCollectionFromAsaSavegame(creatureCollection, filename, serverName) : ImportCollectionFromAseSavegame(creatureCollection, filename, serverName));

            ArkName.ClearCache();

            // if there are creatures with unknown species, check if the according mod-file is available
            var unknownSpeciesCreatures = creatures.Where(c => c.Species == null).ToArray();

            if (!unknownSpeciesCreatures.Any()
                || silent
                || Properties.Settings.Default.IgnoreUnknownBlueprintsOnSaveImport
                || MessageBox.Show("The species of " + unknownSpeciesCreatures.Length + " creature" + (unknownSpeciesCreatures.Length != 1 ? "s" : "") + " is not recognized, probably because they are from a mod that is not loaded.\n"
                                  + "The unrecognized species-classes are as follows, all the according creatures cannot be imported:\n\n" + string.Join("\n", unknownSpeciesCreatures.Select(c => c.name).Distinct().ToArray())
                                  + "\n\nTo import the unrecognized creatures, you first need mod values-files, see Settings - Mod value manager… if the mod value is available\n\n"
                                  + "Do you want to import the recognized creatures? If you click no, nothing is imported.",
                                  "Unrecognized species while importing savegame", MessageBoxButtons.YesNo, MessageBoxIcon.Question
                                 ) == DialogResult.Yes
               )
            {
                return ImportCollection(creatureCollection, creatures.Where(c => c.Species != null).ToList(), serverName);
            }

            return false;
        }

        private const int TribeTeamMin = 1_000_000_000;
        private const int BreedingTeamId = 2_000_000_000;

        private static int GetTeamId(SavegameCreature creature, string propertyName)
            => creature.Record.Properties.Get<int>(propertyName);

        private static bool IsInTribeFilter(SavegameCreature creature, string[] filters, HashSet<int> matchingTeamIds, HashSet<string> matchingPlayerNames)
        {
            var properties = creature.Record.Properties;
            var targetingTeam = properties.Get<int>("TargetingTeam");

            // regular tames store their tribe name directly
            if (!creature.IsInCryo && !string.IsNullOrWhiteSpace(creature.TribeName) && filters.Any(f => creature.TribeName.Contains(f)))
                return true;

            // covers cryo'd creatures and special tames without a TribeName (e.g. Armadoggo), they share the tribe team id
            if (matchingTeamIds.Contains(targetingTeam))
                return true;

            // unclaimed babies of the tribe
            if (targetingTeam == BreedingTeamId)
            {
                var tamingTeamId = properties.Get<int>("TamingTeamID");
                if (tamingTeamId != 0)
                    return matchingTeamIds.Contains(tamingTeamId);

                // some unclaimed babies do not have a TamingTeamID, fall back to the tamer belonging to a matching tribe
                return !string.IsNullOrWhiteSpace(creature.TamerString) && matchingPlayerNames.Contains(creature.TamerString);
            }

            return false;
        }

        private static async Task<Creature[]> ImportCollectionFromAsaSavegame(CreatureCollection creatureCollection, string filename, string serverName)
        {
            var ignoreClasses = Values.V.IgnoreSpeciesClassesOnImport;
            var importUnclaimedBabies = Properties.Settings.Default.SaveFileImportUnclaimedBabies;
            var saveImportCryo = Properties.Settings.Default.SaveImportCryo;

            var (save, cryoItemClassNames) = await Task.Run(() =>
            {
                var saveGame = AsaSaveGame.ReadFrom(filename, logger: NullLogger.Instance);
                var itemClassNames = new Dictionary<Guid, string>();
                if (saveGame.CryopoddedCreatures.Count > 0)
                {
                    // The source item class is needed to distinguish real cryopods/cocoons from death snapshots.
                    using var saveReader = new AsaSaveReader(filename);
                    var records = saveReader.ReadGameRecords();
                    foreach (var cryoKey in saveGame.CryopoddedCreatures.Keys)
                    {
                        if (records.TryGetValue(cryoKey, out var itemRecord))
                            itemClassNames[cryoKey] = itemRecord.ClassName.FullName;
                    }
                }
                return (saveGame, itemClassNames);
            });
            var gameTime = save.GameTime.TotalSeconds + AsaGameTimeOffset;

            // Items inside death caches can contain a compressed snapshot of the dead creature. AsaSavegameToolkit parses
            // those like cryopodded creatures (e.g. PrimalItem_DeathEssence_BP_C from the Frontier pack), but the creature
            // is dead. Real cryopods and cocoons (e.g. PrimalItem_EmptyCryopod_Axolotl from the Tides of Fortune pack)
            // keep the Cryopod status.
            var deathCacheCryoKeys = new HashSet<Guid>();
            foreach (var deathCache in save.DeathItemCaches.Values)
            {
                if (deathCache.Inventory == null) continue;
                foreach (var item in deathCache.Inventory.Items.Values)
                {
                    if (save.CryopoddedCreatures.ContainsKey(item.Id))
                        deathCacheCryoKeys.Add(item.Id);
                }
            }

            var deathCacheCreatureIds = new HashSet<Guid>();
            foreach (var cryo in save.CryopoddedCreatures)
            {
                cryoItemClassNames.TryGetValue(cryo.Key, out var itemClassName);
                var isDeathEssence = itemClassName?.IndexOf("DeathEssence", StringComparison.OrdinalIgnoreCase) >= 0;
                var isInDeathCache = deathCacheCryoKeys.Contains(cryo.Key);
                var isPodOrCocoon = itemClassName?.IndexOf("Cryopod", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isDeathEssence || (isInDeathCache && !isPodOrCocoon))
                    deathCacheCreatureIds.Add(cryo.Value.Id);
            }

            // Active tribe tames store their tribe name in TribeName. Cryo'd creatures only store the name of their owning player
            // in TribeName, but all creatures of a tribe share the same TargetingTeam (tribe id). Build a map of those ids to
            // tribe names, and a map of player names to their tribe name (for unclaimed babies without a TamingTeamID).
            var teamIdToTribeName = new Dictionary<int, string>();
            var playerNameToTribeName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            void AddPlayerTribe(string playerName, string tribeName)
            {
                if (!string.IsNullOrWhiteSpace(playerName) && !string.IsNullOrWhiteSpace(tribeName) && !playerNameToTribeName.ContainsKey(playerName))
                    playerNameToTribeName[playerName] = tribeName;
            }

            foreach (var player in save.Players.Values)
            {
                AddPlayerTribe(player.PlayerName, player.TribeName);
                AddPlayerTribe(player.CharacterName, player.TribeName);
            }

            foreach (var tame in save.TamedCreatures.Values)
            {
                if (string.IsNullOrWhiteSpace(tame.TribeName)) continue;
                var teamId = GetTeamId(tame, "TargetingTeam");
                if (teamId < TribeTeamMin || teamId >= BreedingTeamId) continue;
                if (!teamIdToTribeName.ContainsKey(teamId))
                    teamIdToTribeName[teamId] = tame.TribeName;
                AddPlayerTribe(tame.Record.Properties.Get<string>("OwningPlayerName"), tame.TribeName);
            }

            // cryo'd creatures store the player name of their owner, use it to learn player names of known tribes
            foreach (var cryoCreature in save.CryopoddedCreatures.Values)
            {
                if (string.IsNullOrWhiteSpace(cryoCreature.TribeName)) continue;
                if (teamIdToTribeName.TryGetValue(GetTeamId(cryoCreature, "TargetingTeam"), out var tribeName))
                    AddPlayerTribe(cryoCreature.TribeName, tribeName);
            }

            IEnumerable<SavegameCreature> tamedCreatureObjects = save.TamedCreatures.Values.Where(o => (importUnclaimedBabies || !o.Record.IsUnclaimedBaby()) && !ignoreClasses.Contains(o.ClassName.Split('.').Last()));
            if (saveImportCryo)
            {
                tamedCreatureObjects = tamedCreatureObjects.Concat(save.CryopoddedCreatures.Values.Where(o => !ignoreClasses.Contains(o.ClassName.Split('.').Last())));
            }

            if (!string.IsNullOrWhiteSpace(Properties.Settings.Default.ImportTribeNameFilter))
            {
                string[] filters = Properties.Settings.Default.ImportTribeNameFilter.Split(',')
                        .Select(s => s.Trim())
                        .Where(s => !string.IsNullOrEmpty(s))
                        .ToArray();

                if (filters.Any())
                {
                    var matchingTeamIds = new HashSet<int>(teamIdToTribeName.Where(kv => filters.Any(f => kv.Value.Contains(f))).Select(kv => kv.Key));
                    var matchingPlayerNames = new HashSet<string>(playerNameToTribeName.Where(kv => filters.Any(f => kv.Value.Contains(f))).Select(kv => kv.Key), StringComparer.OrdinalIgnoreCase);
                    tamedCreatureObjects = tamedCreatureObjects.Where(o => IsInTribeFilter(o, filters, matchingTeamIds, matchingPlayerNames));
                }
            }

            ImportSavegame importSavegame = new ImportSavegame(gameTime);
            int? wildLevelStep = creatureCollection.getWildLevelStep();
            return tamedCreatureObjects.Select(o => importSavegame.ConvertCreature(o, wildLevelStep, teamIdToTribeName, playerNameToTribeName, deathCacheCreatureIds)).Where(c => c != null).ToArray();
        }

        private static async Task<Creature[]> ImportCollectionFromAseSavegame(CreatureCollection creatureCollection, string filename, string serverName)
        {
            (GameObjectContainer gameObjectContainer, float gameTime) = await Task.Run(() => ReadSavegameFile(filename));
            var ignoreClasses = Values.V.IgnoreSpeciesClassesOnImport;
            var importUnclaimedBabies = Properties.Settings.Default.SaveFileImportUnclaimedBabies;

            IEnumerable<GameObject> tamedCreatureObjects = gameObjectContainer
                    .Where(o => o.IsCreature()
                    && o.IsTamed()
                    && (importUnclaimedBabies || (o.IsInCryo && Properties.Settings.Default.SaveImportCryo) || !o.IsUnclaimedBaby())
                    && !ignoreClasses.Contains(o.ClassString));

            if (!string.IsNullOrWhiteSpace(Properties.Settings.Default.ImportTribeNameFilter))
            {
                string[] filters = Properties.Settings.Default.ImportTribeNameFilter.Split(',')
                        .Select(s => s.Trim())
                        .Where(s => !string.IsNullOrEmpty(s))
                        .ToArray();

                if (filters.Any())
                {
                    tamedCreatureObjects = tamedCreatureObjects.Where(o =>
                    {
                        string tribeName = o.GetPropertyValue<string>("TribeName", defaultValue: string.Empty);
                        return filters.Any(filter => tribeName.Contains(filter));
                    });
                }
            }

            ImportSavegame importSavegame = new ImportSavegame(gameTime);
            int? wildLevelStep = creatureCollection.getWildLevelStep();
            return tamedCreatureObjects.Select(o => importSavegame.ConvertGameObject(o, wildLevelStep)).Where(c => c != null).ToArray();
        }

        private static (GameObjectContainer, float) ReadSavegameFile(string fileName)
        {
            ArkSavegame arkSavegame = new ArkSavegame();

            bool PredicateCreatures(GameObject o) => !o.IsItem && (o.Parent != null || o.Components.Any());
            bool PredicateCreaturesAndCryopods(GameObject o) => (!o.IsItem && (o.Parent != null || o.Components.Any())) || o.ClassString.Contains("Cryopod") || o.ClassString.Contains("SoulTrap_") || o.ClassString.Contains("Vivarium_");

            var largeFile = new FileInfo(fileName).Length > int.MaxValue;
            using (var stream = largeFile ? (Stream)new FileStream(fileName, FileMode.Open) : new MemoryStream(File.ReadAllBytes(fileName)))
            using (ArkArchive archive = new ArkArchive(stream))
            {
                arkSavegame.ReadBinary(archive, ReadingOptions.Create()
                    .WithDataFiles(false)
                    .WithEmbeddedData(false)
                    .WithDataFilesObjectMap(false)
                    .WithObjectFilter(Properties.Settings.Default.SaveImportCryo
                        ? new Predicate<GameObject>(PredicateCreaturesAndCryopods)
                        : new Predicate<GameObject>(PredicateCreatures))
                    .WithCryopodCreatures(Properties.Settings.Default.SaveImportCryo)
                    .WithBuildComponentTree(true));
            }

            if (!arkSavegame.HibernationEntries.Any())
            {
                return (arkSavegame, arkSavegame.GameTime);
            }

            List<GameObject> combinedObjects = arkSavegame.Objects;

            foreach (HibernationEntry entry in arkSavegame.HibernationEntries)
            {
                ObjectCollector collector = new ObjectCollector(entry, 1);
                combinedObjects.AddRange(collector.Remap(combinedObjects.Count));
            }

            return (new GameObjectContainer(combinedObjects), arkSavegame.GameTime);
        }

        private static bool ImportCollection(CreatureCollection creatureCollection, List<Creature> newCreatures, string serverName)
        {
            // some savegames can contain duplicate entries for the same creature (same Ark-ID), the library requires unique guids
            newCreatures = newCreatures.GroupBy(c => c.guid).Select(g => g.First()).ToList();

            bool changed = false;
            if (creatureCollection.changeCreatureStatusOnSavegameImport)
            {
                // mark creatures that are no longer present as unavailable
                var removedCreatures = creatureCollection.creatures.Where(c =>
                        (c.Status == CreatureStatus.Available || c.Status == CreatureStatus.Cryopod) && c.server == serverName
                        ).Except(newCreatures);
                foreach (var c in removedCreatures)
                {
                    c.Status = CreatureStatus.Unavailable;
                    changed = true;
                }
            }

            newCreatures.ForEach(creature =>
            {
                creature.server = serverName;
            });

            return creatureCollection.MergeCreatureList(newCreatures, true) || changed;
        }

        /// <summary>
        /// Converts a NextAllowedMatingTime (raw game time in seconds) to the local time when the cooldown ends.
        /// Returns null if there is no active cooldown or the value is not plausible.
        /// </summary>
        private DateTime? GetCooldownUntil(double nextMatingPossible)
        {
            double remainingSeconds = nextMatingPossible - _gameTime;
            if (remainingSeconds <= 0 || remainingSeconds > MaxPlausibleCooldownSeconds)
                return null;
            return DateTime.Now.Add(TimeSpan.FromSeconds(remainingSeconds));
        }

        private Creature ConvertGameObject(GameObject creatureObject, int? levelStep)
        {
            if (!Values.V.TryGetSpeciesByClassName(creatureObject.ClassString, out Species species))
            {
                // species is unknown, creature cannot be imported.
                // use name-field to temporarily save the unknown classString to display in a messageBox
                return new Creature { name = creatureObject.ClassString };
            }

            GameObject statusObject = creatureObject.CharacterStatusComponent();

            // error while deserializing that creature
            if (statusObject == null)
                return null;

            string imprinterName = creatureObject.GetPropertyValue<string>("ImprinterName");
            string owner = string.IsNullOrWhiteSpace(imprinterName) ? creatureObject.GetPropertyValue<string>("TamerString") : imprinterName;

            int[] wildLevels = Enumerable.Repeat(-1, Stats.StatsCount).ToArray(); // -1 is unknown
            int[] tamedLevels = new int[Stats.StatsCount];
            int[] mutatedLevels = new int[Stats.StatsCount];

            for (int i = 0; i < Stats.StatsCount; i++)
            {
                wildLevels[i] = statusObject.GetPropertyValue<ArkByteValue>("NumberOfLevelUpPointsApplied", i)?.ByteValue ?? 0;
            }
            wildLevels[Stats.Torpidity] = statusObject.GetPropertyValue<int>("BaseCharacterLevel", defaultValue: 1) - 1; // torpor

            for (int i = 0; i < Stats.StatsCount; i++)
            {
                tamedLevels[i] = statusObject.GetPropertyValue<ArkByteValue>("NumberOfLevelUpPointsAppliedTamed", i)?.ByteValue ?? 0;
                //mutatedLevels[i] = statusObject.GetPropertyValue<ArkByteValue>("NumberOfLevelUpPointsAppliedMutated", i)?.ByteValue ?? 0; // TODO
            }

            float ti = statusObject.GetPropertyValue<float>("TamedIneffectivenessModifier", defaultValue: float.NaN);
            double te = 1f / (1 + (!float.IsNaN(ti) ? ti : creatureObject.GetPropertyValue<float>("TameIneffectivenessModifier")));

            var arkId = creatureObject.GetDinoId();
            Creature creature = new Creature(species,
                    creatureObject.GetPropertyValue<string>("TamedName"), owner, creatureObject.GetPropertyValue<string>("TribeName"),
                    creatureObject.IsFemale() ? Sex.Female : Sex.Male,
                    wildLevels, tamedLevels, mutatedLevels, te,
                    !string.IsNullOrWhiteSpace(creatureObject.GetPropertyValue<string>("ImprinterName")),
                    statusObject.GetPropertyValue<float>("DinoImprintingQuality"),
                    levelStep
            )
            {
                imprinterName = creatureObject.GetPropertyValue<string>("ImprinterName"),
                guid = Utils.ConvertArkIdToGuid(arkId),
                ArkId = arkId,
                ArkIdImported = true,
                ArkIdInGame = Utils.ConvertImportedArkIdToIngameVisualization(arkId),
                domesticatedAt = DateTime.Now, // TODO: possible to convert ingame-time to realtime?
                addedToLibrary = DateTime.Now,
                mutationsMaternal = creatureObject.GetPropertyValue<int>("RandomMutationsFemale"),
                mutationsPaternal = creatureObject.GetPropertyValue<int>("RandomMutationsMale"),
                flags = (creatureObject.GetPropertyValue<bool>("bNeutered") ? CreatureFlags.Neutered : CreatureFlags.None)
                      | (creatureObject.GetPropertyValue<bool>("MutagenApplied") ? CreatureFlags.MutagenApplied : CreatureFlags.None)
            };

            bool isDead = creatureObject.GetPropertyValue<bool>("bIsDead");

            // If it's a baby and still growing, work out growingUntil
            float babyAge = creatureObject.GetPropertyValue<float>("BabyAge", defaultValue: 1);
            if (babyAge < 1)
            {
                double maturationDuration = species.breeding?.maturationTimeAdjusted ?? 0;
                float bornSecondsAgo = (float)maturationDuration * babyAge;
                if (bornSecondsAgo < maturationDuration - 120) // there seems to be a slight offset of one of these saved values, so don't display a creature as being in cooldown if it is about to leave it in the next 2 minutes
                    creature.growingUntil = DateTime.Now.Add(TimeSpan.FromSeconds(maturationDuration - bornSecondsAgo));
            }
            else if (!creatureObject.IsInCryo && !isDead)
            {
                creature.cooldownUntil = GetCooldownUntil(creatureObject.GetPropertyValue<double>("NextAllowedMatingTime"));
            }

            // Ancestor linking is done later after entire collection is formed - here we just set the guids
            ArkArrayStruct femaleAncestors = creatureObject.GetPropertyValue<IArkArray, ArkArrayStruct>("DinoAncestors");
            StructPropertyList femaleAncestor = (StructPropertyList)femaleAncestors?.LastOrDefault();
            if (femaleAncestor != null)
            {
                creature.motherGuid = Utils.ConvertArkIdToGuid(Utils.ConvertArkIdsToLongArkId(
                        femaleAncestor.GetPropertyValue<int>("FemaleDinoID1"),
                        femaleAncestor.GetPropertyValue<int>("FemaleDinoID2")));
                creature.motherName = femaleAncestor.GetPropertyValue<string>("FemaleName");
                creature.isBred = true;
            }
            ArkArrayStruct maleAncestors = creatureObject.GetPropertyValue<IArkArray, ArkArrayStruct>("DinoAncestorsMale");
            StructPropertyList maleAncestor = (StructPropertyList)maleAncestors?.LastOrDefault();
            if (maleAncestor != null)
            {
                creature.fatherGuid = Utils.ConvertArkIdToGuid(GameObjectExtensions.CreateDinoId(
                        maleAncestor.GetPropertyValue<int>("MaleDinoID1"),
                        maleAncestor.GetPropertyValue<int>("MaleDinoID2")));
                creature.fatherName = maleAncestor.GetPropertyValue<string>("MaleName");
                creature.isBred = true;
            }

            creature.colors = new byte[Ark.ColorRegionCount];
            for (int i = 0; i < 6; i++)
            {
                creature.colors[i] = creatureObject.GetPropertyValue<ArkByteValue>("ColorSetIndices", i)?.ByteValue ?? 0;
            }

            if (isDead)
            {
                creature.Status = CreatureStatus.Dead; // dead is always dead
            }

            if (creatureObject.IsInCryo)
                creature.Status = CreatureStatus.Cryopod;

            creature.RecalculateCreatureValues(levelStep);

            return creature;
        }

        private Creature ConvertCreature(SavegameCreature creatureObject, int? levelStep,
            IReadOnlyDictionary<int, string> teamIdToTribeName, IReadOnlyDictionary<string, string> playerNameToTribeName,
            ISet<Guid> deathCacheCreatureIds)
        {
            if (!Values.V.TryGetSpeciesByBlueprint(creatureObject.ClassName, out Species species))
            {
                // species is unknown, creature cannot be imported.
                // use name-field to temporarily save the unknown classString to display in a messageBox
                return new Creature { name = creatureObject.ClassName };
            }

            var properties = creatureObject.Record.Properties;
            string imprinterName = creatureObject.ImprinterName;

            // Active tames store their tribe name in TribeName. Cryo'd creatures only store the name of their owning player there,
            // so resolve the tribe via the team id of the creature.
            var targetingTeam = properties.Get<int>("TargetingTeam");
            string tribeName;
            if (!creatureObject.IsInCryo && !string.IsNullOrWhiteSpace(creatureObject.TribeName))
                tribeName = creatureObject.TribeName;
            else if (teamIdToTribeName.TryGetValue(targetingTeam, out var mappedTribeName))
                tribeName = mappedTribeName;
            else if (teamIdToTribeName.TryGetValue(properties.Get<int>("TamingTeamID"), out mappedTribeName))
                tribeName = mappedTribeName;
            else if (!string.IsNullOrWhiteSpace(creatureObject.TamerString) && playerNameToTribeName.TryGetValue(creatureObject.TamerString, out var tamerTribeName))
                tribeName = tamerTribeName; // e.g. unclaimed babies without a TamingTeamID
            else
                tribeName = creatureObject.IsInCryo ? null : creatureObject.TribeName;

            // prefer the current owning player of the save. Cryo'd creatures only store their owner's name in TribeName.
            string owner = new[]
                {
                    properties.Get<string>("OwningPlayerName"),
                    imprinterName,
                    creatureObject.TamerString,
                    creatureObject.IsInCryo ? creatureObject.TribeName : null
                }
                .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));

            int[] wildLevels = Enumerable.Repeat(-1, Stats.StatsCount).ToArray(); // -1 is unknown
            int[] tamedLevels = new int[Stats.StatsCount];
            int[] mutatedLevels = new int[Stats.StatsCount];

            for (int i = 0; i < Stats.StatsCount; i++)
            {
                wildLevels[i] = creatureObject.WildLevels[i] ?? 0;
            }
            wildLevels[Stats.Torpidity] = (creatureObject.BaseLevel ?? 1) - 1; // torpor

            for (int i = 0; i < Stats.StatsCount; i++)
            {
                tamedLevels[i] = creatureObject.TamedLevelsApplied[i] ?? 0;
                mutatedLevels[i] = creatureObject.MutationLevelsApplied[i] ?? 0;
            }

            if (!creatureObject.Record.Properties.TryGet("TamedIneffectivenessModifier", out float ti))
            {
                ti = creatureObject.Record.Properties.Get<float>("TameIneffectivenessModifier");
            }
            double te = 1f / (1 + ti);

            long arkId = creatureObject.DinoId ?? Utils.ConvertCreatureGuidToArkId(creatureObject.Id);
            Guid creatureGuid = Utils.ConvertArkIdToGuid(arkId);
            Creature creature = new Creature(species,
                    creatureObject.TamedName, owner, tribeName,
                    creatureObject.IsFemale ? Sex.Female : Sex.Male,
                    wildLevels, tamedLevels, mutatedLevels, te,
                    !string.IsNullOrWhiteSpace(creatureObject.ImprinterName),
                    creatureObject.ImprintQuality,
                    levelStep
            )
            {
                imprinterName = creatureObject.ImprinterName,
                guid = creatureGuid,
                ArkId = arkId,
                ArkIdImported = true,
                ArkIdInGame = Utils.ConvertImportedArkIdToIngameVisualization(arkId),
                domesticatedAt = DateTime.Now,
                addedToLibrary = DateTime.Now,
                mutationsMaternal = creatureObject.MutationsFemale,
                mutationsPaternal = creatureObject.MutationsMale,
                flags = (creatureObject.Record.Properties.Get<bool>("bNeutered") ? CreatureFlags.Neutered : CreatureFlags.None)
                      | (creatureObject.Record.Properties.Get<bool>("MutagenApplied") ? CreatureFlags.MutagenApplied : CreatureFlags.None)
            };

            bool isDead = properties.Get<bool>("bIsDead") || deathCacheCreatureIds.Contains(creatureObject.Id);

            // If it's a baby and still growing, work out growingUntil
            float babyAge = creatureObject.BabyAge ?? 1;
            if (babyAge < 1)
            {
                double maturationDuration = species.breeding?.maturationTimeAdjusted ?? 0;
                float bornSecondsAgo = (float)maturationDuration * babyAge;
                if (bornSecondsAgo < maturationDuration - 120) // there seems to be a slight offset of one of these saved values, so don't display a creature as being in cooldown if it is about to leave it in the next 2 minutes
                    creature.growingUntil = DateTime.Now.Add(TimeSpan.FromSeconds(maturationDuration - bornSecondsAgo));
            }
            else if (!creatureObject.IsInCryo && !isDead)
            {
                // Cryopodded creatures can store a stale NextAllowedMatingTime from a different time base,
                // and dead creatures cannot breed anyway.
                creature.cooldownUntil = GetCooldownUntil(properties.Get<double>("NextAllowedMatingTime"));
            }

            // Ancestor linking is done later after entire collection is formed - here we just set the guids
            DinoAncestorsEntryRecord femaleAncestor = creatureObject.Record.Properties.Get<object[]>("DinoAncestors")?.OfType<DinoAncestorsEntryRecord>().LastOrDefault();
            if (femaleAncestor != null)
            {
                creature.motherGuid = Utils.ConvertArkIdToGuid(CreateDinoId(femaleAncestor.FemaleId1, femaleAncestor.FemaleId2));
                creature.motherName = femaleAncestor.FemaleName;
                creature.isBred = true;
            }
            DinoAncestorsEntryRecord maleAncestor = creatureObject.Record.Properties.Get<object[]>("DinoAncestorsMale")?.OfType<DinoAncestorsEntryRecord>().LastOrDefault();
            if (maleAncestor != null)
            {
                creature.fatherGuid = Utils.ConvertArkIdToGuid(CreateDinoId(maleAncestor.MaleId1, maleAncestor.MaleId2));
                creature.fatherName = maleAncestor.MaleName;
                creature.isBred = true;
            }

            creature.colors = new byte[Ark.ColorRegionCount];
            for (int i = 0; i < 6; i++)
            {
                creature.colors[i] = creatureObject.ColorRegions[i] ?? 0;
            }

            // set all statuses via the property, it also updates the status flags
            creature.Status = isDead ? CreatureStatus.Dead
                : creatureObject.IsInCryo ? CreatureStatus.Cryopod
                : CreatureStatus.Available;

            creature.RecalculateCreatureValues(levelStep);

            return creature;
        }

        private static long CreateDinoId(uint id1, uint id2) => ((long)id1 << 32) | (id2 & 0xFFFFFFFFL);
    }
}
