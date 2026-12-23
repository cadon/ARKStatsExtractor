using ARKBreedingStats.BreedingPlanning;
using ARKBreedingStats.Library;
using ARKBreedingStats.mods;
using ARKBreedingStats.species;
using ARKBreedingStats.values;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using static ARKBreedingStats.Library.LevelColorStatusFlags;

namespace ARKBreedingStats.Library
{
    [JsonObject(MemberSerialization.OptIn)]
    public class CreatureCollection
    {
        public const string CurrentLibraryFormatVersion = "1.13";

        public const int MaxDomLevelDefault = 88;
        public const int MaxDomLevelSinglePlayerDefault = 88;

        /// <summary>
        /// The currently loaded creature collection.
        /// </summary>
        [JsonIgnore]
        public static CreatureCollection CurrentCreatureCollection;
        [JsonProperty]
        public string FormatVersion = CurrentLibraryFormatVersion;
        [JsonProperty]
        public List<Creature> creatures = new List<Creature>();
        [JsonProperty]
        public List<CreatureValues> creaturesValues = new List<CreatureValues>();
        [JsonProperty]
        public List<TimerListEntry> timerListEntries = new List<TimerListEntry>();
        [JsonProperty]
        public List<IncubationTimerEntry> incubationListEntries = new List<IncubationTimerEntry>();
        [JsonProperty]
        public int maxDomLevel = MaxDomLevelDefault;
        [JsonProperty]
        public int maxWildLevel = Ark.MaxWildLevelDefault;
        [JsonProperty]
        public int minChartLevel;
        [JsonProperty]
        public int maxChartLevel = Ark.MaxWildLevelDefault / 3;
        [JsonProperty]
        public int maxBreedingSuggestions = 10;
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool considerWildLevelSteps;
        [JsonProperty]
        public int wildLevelStep = Ark.WildLevelStepDefault;
        /// <summary>
        /// On official servers a creature with more than 450 total levels will be deleted
        /// </summary>
        [JsonProperty]
        public int maxServerLevel = 450;
        /// <summary>
        /// Contains a list of creature's guids that are deleted. This is needed for synced libraries.
        /// </summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public List<Guid> DeletedCreatureGuids;

        [JsonProperty]
        public ServerMultipliers serverMultipliers;

        /// <summary>
        /// Only the taming and breeding multipliers of this are used.
        /// </summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public ServerMultipliers serverMultipliersEvents;

        /// <summary>
        /// Deprecated setting, remove on 2025-01-01
        /// </summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool singlePlayerSettings;

        /// <summary>
        /// Indicates the game the library is used for. Possible values are "ASE" (default) for ARK: Survival Evolved or "ASA" for ARK: Survival Ascended.
        /// </summary>
        [JsonProperty("Game")]
        private string _game = Properties.Settings.Default.NewLibraryGame == Ark.Game.Ase ? Ark.Ase : Ark.Asa;

        /// <summary>
        /// Used for the exportGun mod.
        /// This hash is used to determine if an imported creature file is using the current server multipliers.
        /// </summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public string ServerMultipliersHash;

        /// <summary>
        /// Allow more than 100% imprinting, can happen with mods, e.g. S+ Nanny
        /// </summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool allowMoreThanHundredImprinting;

        [JsonProperty]
        public bool changeCreatureStatusOnSavegameImport = true;

        [JsonProperty]
        public List<string> modIDs;

        private List<Mod> _modList = new List<Mod>();

        /// <summary>
        /// Hash-Code that represents the loaded mod-values and their order
        /// </summary>
        public int modListHash;

        [JsonProperty]
        public List<Player> players = new List<Player>();
        [JsonProperty]
        public List<Tribe> tribes = new List<Tribe>();
        [JsonProperty]
        public List<Note> noteList = new List<Note>();
        public List<string> tags = new List<string>();
        /// <summary>
        /// Which tags are checked for including in the breeding plan
        /// </summary>
        [JsonProperty]
        public List<string> tagsInclude = new List<string>();
        /// <summary>
        /// Which tags are checked for excluding in the breeding plan
        /// </summary>
        [JsonProperty]
        public List<string> tagsExclude = new List<string>();

        /// <summary>
        /// Temporary list of all owners (used in autocomplete / dropdowns)
        /// </summary>
        public string[] ownerList;
        /// <summary>
        /// Temporary list of all servers (used in autocomplete / dropdowns)
        /// </summary>
        public string[] serverList;
        /// <summary>
        /// Count of creatures that have a specific color in a specific region, dictionary key is species blueprint path.
        /// The value is an int[][]. First index is the color region, second index is the color id, the value is the count of the creature with that color in that region.
        /// The index 6 is all color regions combined, i.e. counts color ids in all regions (i.e. a[6][i] = a[0][i] + ... + a[5][i])
        /// </summary>
        private readonly Dictionary<string, int[][]> _existingColors = new Dictionary<string, int[][]>();

        /// <summary>
        /// Some mods allow to change stat values of species in an extra ini file. These overrides are stored here.
        /// The last item (i.e. index StatNames.StatsCount) is an array of possible imprintingMultiplier overrides.
        /// </summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public Dictionary<string, double?[][]> CustomSpeciesStats;

        private Dictionary<string, int> _creatureCountBySpecies;
        private int _totalCreatureCount;

        /// <summary>
        /// ServerMultipliers uri on the server to pull the settings.
        /// </summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public string ServerSettingsUriSource;

        /// <summary>
        /// List of pairs currently breeding.
        /// </summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public CurrentBreedingPair[] CurrentBreedingPairs;

        /// <summary>
        /// List of all top stats per species.
        /// </summary>
        public readonly Dictionary<Species, TopLevels> TopLevels = new Dictionary<Species, TopLevels>();

        /// <summary>
        /// Calculates a hashcode for a list of mods and their order. Can be used to check for changes.
        /// </summary>
        public static int CalculateModListHash(IEnumerable<Mod> modList)
        {
            if (modList == null) { return 0; }

            return CalculateModListHash(modList.Select(m => m.Id));
        }

        /// <summary>
        /// Calculates a hashcode for a list of mods and their order. Can be used to check for changes.
        /// </summary>
        public static int CalculateModListHash(IEnumerable<string> modIdList)
        {
            if (modIdList == null) { return 0; }
            return string.Join(",", modIdList).GetHashCode();
        }

        /// <summary>
        /// Recalculates the modListHash for comparison and sets the mod-IDs of the modValues for the library.
        /// Should be called after the loaded mods are changed.
        /// </summary>
        public void UpdateModList()
        {
            modIDs = ModList?.Select(m => m.Id).ToList() ?? new List<string>();
            modListHash = CalculateModListHash(ModList);
        }

        /// <summary>
        /// Mods currently loaded to this collection.
        /// </summary>
        public List<Mod> ModList
        {
            set
            {
                _modList = value;
                UpdateModList();
            }
            get => _modList;
        }

        /// <summary>
        /// Returns true if the currently loaded modValues differ from the listed modValues of the library-file.
        /// </summary>
        public bool ModValueReloadNeeded => modListHash == 0 || modListHash != Values.V.loadedModsHash;

        private Dictionary<string, Creature[]> _creaturesByBlueprint;

        /// <summary>
        /// Compares optional timestamps which are recalculated on each savegame import.
        /// A small tolerance avoids treating tiny clock jitter as a change.
        /// </summary>
        private static bool TimestampChanged(DateTime? existing, DateTime? updated, double toleranceSeconds = 60)
        {
            if (!existing.HasValue) return updated.HasValue;
            if (!updated.HasValue) return true;
            return Math.Abs((existing.Value - updated.Value).TotalSeconds) > toleranceSeconds;
        }

        /// <summary>
        /// Adds creatures to the current library.
        /// </summary>
        /// <param name="creaturesToMerge">List of creatures to add</param>
        /// <param name="addPreviouslyDeletedCreatures">If true creatures will be added even if they were just deleted.</param>
        /// <returns>True if creatures were added or updated</returns>
        public bool MergeCreatureList(IEnumerable<Creature> creaturesToMerge, bool addPreviouslyDeletedCreatures = false, List<Guid> removeCreatures = null)
        {
            bool creaturesWereAddedOrUpdated = false;
            string onlyThisSpeciesBlueprintAdded = null;
            bool onlyOneSpeciesAdded = true;

            if (removeCreatures != null)
            {
                creaturesWereAddedOrUpdated = creatures.RemoveAll(c => removeCreatures.Contains(c.guid)) > 0;
            }

            var guidDict = creatures.ToDictionary(c => c.guid);

            foreach (Creature creatureNew in creaturesToMerge)
            {
                if (!addPreviouslyDeletedCreatures && DeletedCreatureGuids != null && DeletedCreatureGuids.Contains(creatureNew.guid)) continue;

                if (onlyOneSpeciesAdded)
                {
                    if (onlyThisSpeciesBlueprintAdded == null)
                        onlyThisSpeciesBlueprintAdded = creatureNew.speciesBlueprint;
                    else if (onlyThisSpeciesBlueprintAdded != creatureNew.speciesBlueprint)
                        onlyOneSpeciesAdded = false;
                }

                if (!guidDict.TryGetValue(creatureNew.guid, out var creatureExisting))
                {
                    if (creatureNew.addedToLibrary == null)
                        creatureNew.addedToLibrary = DateTime.Now;
                    creatures.Add(creatureNew);
                    creaturesWereAddedOrUpdated = true;
                    continue;
                }
                // creature already exists, a placeholder doesn't add more info
                if (creatureNew.flags.HasFlag(CreatureFlags.Placeholder)) continue;

                // creature is already in the library. Update its properties.
                if (creatureExisting.Species == null
                    || creatureExisting.speciesBlueprint != creatureNew.speciesBlueprint)
                {
                    creatureExisting.Species = creatureNew.Species;
                    creaturesWereAddedOrUpdated = true;
                }

                if (creatureNew.Mother != null)
                    creatureExisting.Mother = creatureNew.Mother;
                else if (creatureNew.motherGuid != Guid.Empty)
                    creatureExisting.motherGuid = creatureNew.motherGuid;
                if (creatureNew.Father != null)
                    creatureExisting.Father = creatureNew.Father;
                else if (creatureNew.fatherGuid != Guid.Empty)
                    creatureExisting.fatherGuid = creatureNew.fatherGuid;

                if (!string.IsNullOrEmpty(creatureNew.motherName))
                    creatureExisting.motherName = creatureNew.motherName;
                if (!string.IsNullOrEmpty(creatureNew.fatherName))
                    creatureExisting.fatherName = creatureNew.fatherName;

                // if the new ArkId is imported, use that
                if (creatureExisting.ArkId != creatureNew.ArkId && Utils.IsArkIdImported(creatureNew.ArkId, creatureNew.guid))
                {
                    creatureExisting.ArkId = creatureNew.ArkId;
                    creatureExisting.ArkIdImported = true;
                    creatureExisting.ArkIdInGame = Utils.ConvertImportedArkIdToIngameVisualization(creatureNew.ArkId);
                }

                if (!(creatureExisting.colors ?? Array.Empty<byte>()).SequenceEqual(creatureNew.colors ?? Array.Empty<byte>()))
                    creaturesWereAddedOrUpdated = true;
                creatureExisting.colors = creatureNew.colors;
                if (creatureExisting.Status != creatureNew.Status)
                    creaturesWereAddedOrUpdated = true;
                creatureExisting.Status = creatureNew.Status;
                if (creatureExisting.sex != creatureNew.sex)
                    creaturesWereAddedOrUpdated = true;
                creatureExisting.sex = creatureNew.sex;
                if (TimestampChanged(creatureExisting.cooldownUntil, creatureNew.cooldownUntil))
                {
                    creaturesWereAddedOrUpdated = true;
                    creatureExisting.cooldownUntil = creatureNew.cooldownUntil;
                }
                if (!creatureExisting.domesticatedAt.HasValue || creatureExisting.domesticatedAt.Value.Year < 2000
                    || (creatureNew.domesticatedAt.HasValue && creatureNew.domesticatedAt.Value.Year > 2000 && creatureExisting.domesticatedAt > creatureNew.domesticatedAt))
                    creatureExisting.domesticatedAt = creatureNew.domesticatedAt;
                creatureExisting.generation = creatureNew.generation;
                if (TimestampChanged(creatureExisting.growingUntil, creatureNew.growingUntil))
                {
                    creaturesWereAddedOrUpdated = true;
                    creatureExisting.growingUntil = creatureNew.growingUntil;
                }
                creatureExisting.imprintingBonus = creatureNew.imprintingBonus;
                if (creatureExisting.isBred != creatureNew.isBred)
                    creaturesWereAddedOrUpdated = true;
                creatureExisting.isBred = creatureNew.isBred;
                if (!string.IsNullOrEmpty(creatureNew.note))
                    creatureExisting.note = creatureNew.note;
                creatureExisting.Traits = creatureNew.Traits;

                UpdateString(ref creatureExisting.name, ref creatureNew.name);
                UpdateString(ref creatureExisting.owner, ref creatureNew.owner);
                UpdateString(ref creatureExisting.tribe, ref creatureNew.tribe);
                UpdateString(ref creatureExisting.server, ref creatureNew.server);
                UpdateString(ref creatureExisting.imprinterName, ref creatureNew.imprinterName);

                void UpdateString(ref string oldCreatureValue, ref string newCreatureValue)
                {
                    if (oldCreatureValue != newCreatureValue)
                    {
                        oldCreatureValue = newCreatureValue;
                        creaturesWereAddedOrUpdated = true;
                    }
                }

                bool recalculate = false;
                if (creatureExisting.flags.HasFlag(CreatureFlags.Placeholder) ||
                    (creatureExisting.Status == CreatureStatus.Unavailable && creatureNew.Status == CreatureStatus.Available))
                {
                    creatureExisting.levelFound = creatureNew.levelFound;
                    creatureExisting.levelsWild = creatureNew.levelsWild;
                    creatureExisting.levelsMutated = creatureNew.levelsMutated;
                    creatureExisting.levelsDom = creatureNew.levelsDom;
                    creatureExisting.mutationsMaternal = creatureNew.mutationsMaternal;
                    creatureExisting.mutationsPaternal = creatureNew.mutationsPaternal;
                    creatureExisting.tamingEff = creatureNew.tamingEff;
                    creatureExisting.Traits = creatureNew.Traits;
                    creaturesWereAddedOrUpdated = true;
                    recalculate = true;
                }
                else
                {
                    if (!creatureExisting.levelsWild.SequenceEqual(creatureNew.levelsWild))
                    {
                        creatureExisting.levelsWild = creatureNew.levelsWild;
                        recalculate = true;
                        creaturesWereAddedOrUpdated = true;
                    }

                    if ((creatureExisting.levelsMutated == null && creatureNew.levelsMutated != null)
                        || (creatureExisting.levelsMutated != null && creatureNew.levelsMutated != null && !creatureExisting.levelsMutated.SequenceEqual(creatureNew.levelsMutated)))
                    {
                        creatureExisting.levelsMutated = creatureNew.levelsMutated;
                        recalculate = true;
                        creaturesWereAddedOrUpdated = true;
                    }

                    if (!creatureExisting.levelsDom.SequenceEqual(creatureNew.levelsDom))
                    {
                        creatureExisting.levelsDom = creatureNew.levelsDom;
                        recalculate = true;
                        creaturesWereAddedOrUpdated = true;
                    }

                    if (creatureExisting.imprintingBonus != creatureNew.imprintingBonus)
                    {
                        creatureExisting.imprintingBonus = creatureNew.imprintingBonus;
                        recalculate = true;
                        creaturesWereAddedOrUpdated = true;
                    }

                    if (creatureExisting.tamingEff != creatureNew.tamingEff)
                    {
                        creatureExisting.tamingEff = creatureNew.tamingEff;
                        recalculate = true;
                        creaturesWereAddedOrUpdated = true;
                    }
                    // usually not necessary, mutations will not change, but if in ARK before exporting the ancestors screen was not opened, 0 will be assumed by ARK.
                    if (creatureNew.mutationsMaternal != 0 || creatureNew.mutationsPaternal != 0)
                    {
                        creatureExisting.mutationsMaternal = creatureNew.mutationsMaternal;
                        creatureExisting.mutationsPaternal = creatureNew.mutationsPaternal;
                    }
                }
                if (creatureExisting.flags != creatureNew.flags)
                    creaturesWereAddedOrUpdated = true;
                creatureExisting.flags = creatureNew.flags;

                if (recalculate)
                    creatureExisting.RecalculateCreatureValues(getWildLevelStep());
            }

            if (creaturesWereAddedOrUpdated)
            {
                ResetExistingColors(onlyOneSpeciesAdded ? onlyThisSpeciesBlueprintAdded : null);
                _creatureCountBySpecies = null;
                _totalCreatureCount = -1;
                _creaturesByBlueprint = null;
            }

            return creaturesWereAddedOrUpdated;
        }

        /// <summary>
        /// Removes creature from library and adds its guid to the deleted creatures.
        /// </summary>
        internal void DeleteCreature(Creature c)
        {
            if (!creatures.Remove(c)) return;

            if (DeletedCreatureGuids == null)
                DeletedCreatureGuids = new List<Guid>();
            DeletedCreatureGuids.Add(c.guid);
            ResetExistingColors(c.Species.blueprintPath);
            _creatureCountBySpecies = null;
            _totalCreatureCount = -1;
            _creaturesByBlueprint = null;
        }

        public int? getWildLevelStep()
        {
            return considerWildLevelSteps ? wildLevelStep : default(int?);
        }

        /// <summary>
        /// Checks if an existing creature has the given ARK-ID
        /// </summary>
        /// <param name="arkId">ARK-ID to check</param>
        /// <param name="concerningCreature">the creature with that id (if already in the collection it will be ignored)</param>
        /// <param name="creatureWithSameId">null if the Ark-Id is not yet in the collection, else the creature with the same Ark-Id</param>
        /// <returns>True if there is a creature with the given Ark-Id</returns>
        public bool ArkIdAlreadyExist(long arkId, Creature concerningCreature, out Creature creatureWithSameId)
        {
            // ArkId is not always unique. ARK uses ArkId = id1.ToString() + id2.ToString(); internally. If id2 has less decimal digits than int.MaxValue, the ids will differ. TODO handle this correctly
            creatureWithSameId = null;
            bool exists = false;
            foreach (var c in creatures)
            {
                if (c.ArkId == arkId && c != concerningCreature)
                {
                    creatureWithSameId = c;
                    exists = true;
                    break;
                }
            }
            return exists;
        }

        /// <summary>
        /// Returns a creature based on the guid or ArkId.
        /// </summary>
        public bool CreatureById(Guid guid, long arkId, out Creature foundCreature)
        {
            foundCreature = null;
            if (guid == Guid.Empty && arkId == 0) return false;

            if (guid != Guid.Empty)
            {
                foreach (var c in creatures)
                {
                    if (c.guid == guid)
                    {
                        foundCreature = c;
                        return true;
                    }
                }
            }

            if (arkId != 0)
            {
                foreach (var c in creatures)
                {
                    if (c.ArkIdImported && c.ArkId == arkId)
                    {
                        foundCreature = c;
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Removes all placeholder creatures that have no other creature linked to them.
        /// Call this method after creatures were deleted
        /// </summary>
        public void RemoveUnlinkedPlaceholders()
        {
            var unusedPlaceHolders = creatures.Where(c => c.flags.HasFlag(CreatureFlags.Placeholder)).ToList();

            foreach (Creature c in creatures)
            {
                if (c.flags.HasFlag(CreatureFlags.Placeholder)) continue;

                var usedPlaceholder = unusedPlaceHolders.FirstOrDefault(p => p.guid == c.motherGuid || p.guid == c.fatherGuid);
                if (usedPlaceholder != null) unusedPlaceHolders.Remove(usedPlaceholder);

                if (unusedPlaceHolders.Count == 0) break;
            }

            foreach (var p in unusedPlaceHolders)
                creatures.Remove(p);
        }

        [OnDeserialized]
        private void InitializeProperties(StreamingContext ct)
        {
            if (tags == null) tags = new List<string>();

            // backwards compatibility, remove 10 lines below in 2025-01-01
            if (singlePlayerSettings && serverMultipliers != null)
            {
                serverMultipliers.SinglePlayerSettings = singlePlayerSettings;
                singlePlayerSettings = false;
            }

            // convert DateTimes to local times
            foreach (var tle in timerListEntries)
                tle.time = tle.time.ToLocalTime();

            foreach (var ile in incubationListEntries)
                ile.incubationEnd = ile.incubationEnd.ToLocalTime();

            foreach (var c in creatures)
            {
                c.cooldownUntil = c.cooldownUntil?.ToLocalTime();
                c.growingUntil = c.growingUntil?.ToLocalTime();
                c.domesticatedAt = c.domesticatedAt?.ToLocalTime();
                c.addedToLibrary = c.addedToLibrary?.ToLocalTime();
            }

            if (CurrentBreedingPairs != null)
            {
                var guids = creatures.ToDictionary(c => c.guid);
                foreach (var pair in CurrentBreedingPairs)
                {
                    if (guids.TryGetValue(pair.GuidMother, out var m))
                        pair.Mother = m;
                    if (guids.TryGetValue(pair.GuidFather, out var f))
                        pair.Father = f;
                }
            }
        }

        /// <summary>
        /// Reset the lists of available color ids. Call this method after a creature was added or removed from the collection.
        /// <param name="speciesBlueprintPath">If null, the color info of all species is cleared, else only the matching one.</param>
        /// </summary>
        internal void ResetExistingColors(string speciesBlueprintPath = null)
        {
            if (speciesBlueprintPath == null)
                _existingColors.Clear();
            else if (!string.IsNullOrEmpty(speciesBlueprintPath))
                _existingColors.Remove(speciesBlueprintPath);
        }

        /// <summary>
        /// Returns a tuple that indicates if a color id is already available in that species
        /// (inTheRegion, inAnyRegion).
        /// </summary>
        /// <param name="creaturesWithColorsInRegion">For each region an array with creature count with this color, i.e. int[regionId][colorId]</param>
        internal ColorStatus[] DetermineColorStatus(Species species, byte[] colorIds, out string infoText, out int[][] creaturesWithColorsInRegion, out bool[] desiredColors)
        {
            infoText = null;
            creaturesWithColorsInRegion = null;
            desiredColors = null;
            if (string.IsNullOrEmpty(species?.blueprintPath) || colorIds == null) return null;

            var usedColorRegionIndices = Enumerable.Range(0, Ark.ColorRegionCount).Where(i => species.EnabledColorRegions[i]).ToArray();
            var usedColorRegionsCount = usedColorRegionIndices.Length;

            // create data if not available in the cache
            if (!_existingColors.TryGetValue(species.blueprintPath, out creaturesWithColorsInRegion))
            {
                // count of each color id in each region. The last index contains the count of color ids of all regions
                creaturesWithColorsInRegion = new int[Ark.ColorRegionCount + 1][];
                foreach (var ri in usedColorRegionIndices)
                    creaturesWithColorsInRegion[ri] = new int[byte.MaxValue + 1];
                creaturesWithColorsInRegion[Ark.ColorRegionCount] = new int[byte.MaxValue + 1];

                foreach (var c in creatures)
                {
                    if (c.flags.HasFlag(CreatureFlags.Placeholder)
                        || c.flags.HasFlag(CreatureFlags.Dead)
                        || c.speciesBlueprint != species.blueprintPath
                        || c.Species == null)
                        continue;

                    foreach (var ri in usedColorRegionIndices)
                    {
                        var cColorId = c.colors[ri];
                        creaturesWithColorsInRegion[ri][cColorId]++;
                        creaturesWithColorsInRegion[Ark.ColorRegionCount][cColorId]++;
                    }
                }

                _existingColors[species.blueprintPath] = creaturesWithColorsInRegion;
            }

            var newSpeciesColorsString = new List<string>(usedColorRegionsCount);
            var newRegionColorsStrings = new List<string>(usedColorRegionsCount);

            var regionsColorStatus = new ColorStatus[Ark.ColorRegionCount];
            var anyColorNewInRegion = false;
            var anyColorNew = false;
            foreach (var ri in usedColorRegionIndices)
            {
                var colorId = colorIds[ri];
                var creaturesWithColorIdInRegion = creaturesWithColorsInRegion[ri][colorId];
                var creaturesWithColorIdInAnyRegion = creaturesWithColorsInRegion[Ark.ColorRegionCount][colorId];
                var colorStatus = creaturesWithColorIdInRegion > 0 ? ColorStatus.ExistsInRegion
                               : creaturesWithColorIdInAnyRegion > 0 ? ColorStatus.NewRegionColor
                               : ColorStatus.NewColor;
                regionsColorStatus[ri] = colorStatus;
                switch (colorStatus)
                {
                    case ColorStatus.NewColor:
                        var description = ColorDescription();
                        if (!newSpeciesColorsString.Contains(description))
                            newSpeciesColorsString.Add(description);
                        anyColorNew = true;
                        break;
                    case ColorStatus.NewRegionColor:
                        newRegionColorsStrings.Add($"{ColorDescription()} in region {ri}");
                        anyColorNewInRegion = true;
                        break;
                }

                string ColorDescription()
                {
                    var color = CreatureColors.CreatureArkColor(colorId);
                    return $"{color.Name} ({color.Id})";
                }
            }

            //LevelColorStatusFlags.ColorFlags

            // desired colors
            desiredColors = new bool[Ark.ColorRegionCount];
            var colorSpeciesOptions = Form1.ColorOptionsWantedRegions.GetOptions(species);
            for (var ci = 0; ci < Ark.ColorRegionCount; ci++)
                desiredColors[ci] = colorSpeciesOptions.Options[ci].IsColorWanted(colorIds[ci]);

            LevelColorStatusFlags.ColorFlagsCombined = LevelColorStatusFlags.ColorStatus.None;
            if (anyColorNew) LevelColorStatusFlags.ColorFlagsCombined |= LevelColorStatusFlags.ColorStatus.NewColor;
            if (anyColorNewInRegion) LevelColorStatusFlags.ColorFlagsCombined |= LevelColorStatusFlags.ColorStatus.NewRegionColor;
            if (desiredColors.Any(ci => ci)) LevelColorStatusFlags.ColorFlagsCombined |= LevelColorStatusFlags.ColorStatus.DesiredColor;

            // text output
            var infoTextSb = new StringBuilder();
            if (newSpeciesColorsString.Any())
            {
                infoTextSb.AppendLine($"These colors are new for the {species.name}: {string.Join(", ", newSpeciesColorsString)}.");
            }
            if (newRegionColorsStrings.Any())
            {
                infoTextSb.AppendLine($"These colors are new in their region: {string.Join(", ", newRegionColorsStrings)}.");
            }

            infoTextSb.AppendLine();
            infoTextSb.AppendLine("Library analysis");
            infoText = infoTextSb.ToString();
            return regionsColorStatus;
        }

        public string Game
        {
            get => _game;
            set
            {
                _game = value;
                switch (value)
                {
                    case Ark.Asa:
                        if (modIDs == null) modIDs = new List<string>();
                        if (!modIDs.Contains(Ark.Asa))
                        {
                            modIDs.Insert(0, Ark.Asa);
                            modListHash = 0; // making sure the mod values are reloaded when checked
                        }
                        break;
                    default:
                        // non ASA
                        if (modIDs == null) return;
                        ModList.RemoveAll(m => m.Id == Ark.Asa);
                        if (modIDs.Remove(Ark.Asa))
                            modListHash = 0;
                        break;
                }
            }
        }

        public Dictionary<string, int> GetCreatureCountBySpecies(bool recalculate = false)
        {
            if (_creatureCountBySpecies == null || recalculate)
            {
                _creatureCountBySpecies = creatures.Where(c => !c.flags.HasFlag(CreatureFlags.Placeholder)).GroupBy(c => c.speciesBlueprint)
                    .ToDictionary(g => g.Key, g => g.Count());
            }

            return _creatureCountBySpecies;
        }

        /// <summary>
        /// Returns total creature count. Ignoring placeholders.
        /// </summary>
        /// <returns></returns>
        public int GetTotalCreatureCount()
        {
            if (_totalCreatureCount == -1)
                _totalCreatureCount = creatures.Count(c => !c.flags.HasFlag(CreatureFlags.Placeholder));
            return _totalCreatureCount;
        }

        /// <summary>
        /// Returns all creatures of a species and if available all creatures of mating compatible species. Ignores placeholder creatures.
        /// </summary>
        public List<Creature> GetSpeciesCompatibleCreatures(Species species)
        {
            if (species == null) return null;
            if (_creaturesByBlueprint == null) ReGroupCreaturesByBp();

            var creaturesResult = new List<Creature>();
            var bpList = new List<string> { species.blueprintPath };

            if (species.matesWith?.Any() == true)
                bpList.AddRange(species.matesWith);

            foreach (var bp in bpList)
            {
                _creaturesByBlueprint.TryGetValue(bp, out var creatures);
                if (creatures != null) creaturesResult.AddRange(creatures);
            }

            return creaturesResult;
        }

        private void ReGroupCreaturesByBp()
        {
            _creaturesByBlueprint = creatures
                 .Where(c => !c.flags.HasFlag(CreatureFlags.Placeholder))
                 .GroupBy(c => c.speciesBlueprint)
                 .ToDictionary(g => g.Key, g => g.ToArray());
        }
    }
}
