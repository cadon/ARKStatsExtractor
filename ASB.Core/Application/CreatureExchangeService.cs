using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using ARKBreedingStats;
using ARKBreedingStats.importExportGun;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ARKBreedingStats.values;
using Newtonsoft.Json;
using static ARKBreedingStats.Library.ExportImportCreatures;
using Settings = ARKBreedingStats.Properties.Settings;

namespace ASB.Application
{
    /// <param name="Text">Readable text.</param>
    /// <param name="Creatures">Complete data of the creatures, in the format of the original application.</param>
    public sealed record ClipboardContent(string Text, string Creatures = null)
    {
        /// <summary>
        /// Name of the clipboard format with the data of creatures.
        /// </summary>
        public const string CreatureFormat = "ASBCreature";
    }

    /// <summary>
    /// Creatures as text, table or console command, in the formats of the original application.
    /// </summary>
    public sealed class CreatureExchangeService
    {
        public static readonly IReadOnlyList<TableExportFields> DefaultTableFields = new[]
        {
            TableExportFields.SpeciesLongName, TableExportFields.Name, TableExportFields.Sex, TableExportFields.Owner, TableExportFields.Tribe, TableExportFields.ServerName,
            TableExportFields.CreatureStatus, TableExportFields.WildLevels, TableExportFields.MutationLevels, TableExportFields.DomLevels, TableExportFields.BreedingValues,
            TableExportFields.ParentNames, TableExportFields.MutationCount, TableExportFields.Fertility, TableExportFields.ColorIds, TableExportFields.Notes
        };

        private const int MaximumFileName = 100;

        public ClipboardContent Write(IReadOnlyCollection<Creature> creatures)
        {
            ExportToClipboard(false, false, creatures.ToArray());
            return Content();
        }

        /// <summary>
        /// Readable text with the values the offspring inherits.
        /// </summary>
        public string WriteBreedingValues(IReadOnlyCollection<Creature> creatures)
        {
            ExportToClipboard(true, false, creatures.ToArray());
            return Content().Text;
        }

        /// <summary>
        /// Creates a file in the format of the mod Export Gun for each creature.
        /// </summary>
        /// <returns>Number of created files.</returns>
        /// <exception cref="IOException"/>
        /// <exception cref="UnauthorizedAccessException"/>
        public static int SaveExportGunFiles(IEnumerable<Creature> creatures, string folder)
        {
            var saved = 0;
            foreach (var creature in creatures)
            {
                if (ImportExportGun.ConvertCreatureToExportGunFile(creature, out _) is not { } content) continue;
                File.WriteAllText(FreePath(folder, creature, ".sav.json"), JsonConvert.SerializeObject(content, Formatting.Indented));
                saved++;
            }
            return saved;
        }

        /// <summary>
        /// Path of a file that doesn't exist yet, with the name of the creature.
        /// </summary>
        public static string FreePath(string folder, Creature creature, string extension)
        {
            var name = string.Concat($"{creature.Species.name} {creature.name}".Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim(' ', '.');
            if (name.Length > MaximumFileName) name = name[..MaximumFileName].TrimEnd();
            for (var i = 1; ; i++)
            {
                var path = Path.Combine(folder, (i == 1 ? name : $"{name} ({i})") + extension);
                if (!File.Exists(path)) return path;
            }
        }

        /// <summary>
        /// Table with tabs that can be pasted in a spreadsheet.
        /// </summary>
        public string WriteTable(IReadOnlyCollection<Creature> creatures)
        {
            var chosen = Settings.Default.CreatureTableExportFields;
            if (chosen is not { Length: > 0 }) Settings.Default.CreatureTableExportFields = DefaultTableFields.Select(f => (int)f).ToArray();
            try
            {
                ExportTable(creatures.ToArray());
                return Content().Text;
            }
            finally
            {
                Settings.Default.CreatureTableExportFields = chosen;
            }
        }

        /// <returns>Null if the content is not a creature.</returns>
        public Creature Read(ClipboardContent content)
        {
            if (string.IsNullOrWhiteSpace(content?.Text) && string.IsNullOrEmpty(content?.Creatures)) return null;
            var data = new DataObject();
            data.SetData(DataFormats.UnicodeText, content.Text);
            if (!string.IsNullOrEmpty(content.Creatures)) data.SetData(ClipboardContent.CreatureFormat, content.Creatures);
            Clipboard.SetDataObject(data, true);

            var creature = ImportFromClipboard(out _)?.FirstOrDefault();
            if (creature == null) return null;
            creature.Species ??= Values.V.SpeciesByBlueprint(creature.speciesBlueprint);
            if (creature.guid == Guid.Empty) creature.guid = Guid.NewGuid();
            return creature.Species == null || creature.levelsWild == null ? null : creature;
        }

        /// <param name="problem">Description of the lines that could not be read.</param>
        public IReadOnlyList<Creature> ReadTable(string path, out string problem)
        {
            ImportCreaturesFromTsvFile(path, out var creatures, out problem);
            return creatures ?? new List<Creature>();
        }

        /// <summary>
        /// Command that spawns a copy of the creature. The game can crash if the values are not possible.
        /// </summary>
        public string SpawnCommand(Creature creature, string game) => Command(() => ArkConsoleCommands.UnstableSpawnCommandToClipboard(creature, game));

        /// <summary>
        /// Command for servers with the mod Dino Storage v2.
        /// </summary>
        public string DinoStorageCommand(Creature creature) => Command(() => ArkConsoleCommands.DinoStorageV2CommandToClipboard(creature));

        /// <returns>Null if the creature has no mutation levels.</returns>
        public string MutationCommand(Creature creature) => Command(() => ArkConsoleCommands.MutationLevelCommandToClipboard(creature));

        public string ColorCommand(byte[] colors, Species species) => Command(() => ArkConsoleCommands.AdminCommandToSetColors(colors, species));

        public string WildSpawnCommand(Species species, int level) => Command(() => ArkConsoleCommands.WildSpawnToClipboard(species, level));

        private static string Command(Action create)
        {
            ArkConsoleCommands.SetMessageLabelText = (_, _) => { };
            Clipboard.SetDataObject(new DataObject(), true);
            create();
            return Content().Text;
        }

        private static ClipboardContent Content()
        {
            var data = Clipboard.GetDataObject();
            return new ClipboardContent(data.GetData(DataFormats.UnicodeText), data.GetData(ClipboardContent.CreatureFormat));
        }
    }
}
