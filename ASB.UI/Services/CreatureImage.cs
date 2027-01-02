using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security;
using System.Text;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ASB.Application;
using ASB.UI.Localization;

namespace ASB.UI.Services
{
    /// <summary>
    /// Picture of a creature to share it, e.g. in a chat. Contains no owner, tribe or server.
    /// </summary>
    public sealed class CreatureImage
    {
        public const int Width = 480;
        private const int MaximumColumns = 5;
        private const int Margin = 28;
        private const int RowHeight = 34;

        private static readonly Palette Light = new("#ffffff", "#0a0a0a", "#5f5f5f", "#ededed", "#00786f");
        private static readonly Palette Dark = new("#171717", "#fafafa", "#ababab", "#2e2e2e", "#00d5be");

        private readonly Texts _texts;
        private readonly Display _display;
        private readonly LibraryService _library;

        private sealed record Palette(string Background, string Text, string Muted, string Line, string Primary);

        public CreatureImage(Texts texts, Display display, LibraryService library)
        {
            _texts = texts;
            _display = display;
            _library = library;
        }

        /// <returns>SVG and its height.</returns>
        public (string svg, int height) Create(Creature creature, bool dark)
        {
            var colors = dark ? Dark : Light;
            var content = new StringBuilder();
            var species = creature.Species;

            Text(Margin, 48, 24, colors.Text, Short(creature.name, 32), 600);
            Text(Margin, 76, 16, colors.Muted, $"{Display.Species(species)}, {_display.Sex(creature.sex).ToLower(_texts.Culture)}, {_texts["nível {0}", _display.Number(creature.Level)]}");

            var stats = Display.InheritableStats(species).ToArray();
            var maximum = Math.Max(Math.Max(1, _library.Current.maxChartLevel), stats.Max(s => Display.InheritableLevel(creature, s)));
            var y = 100;
            foreach (var s in stats)
            {
                var (wild, mutated) = (creature.levelsWild[s], creature.levelsMutated?[s] ?? 0);
                Text(Margin, y + 21, 16, colors.Text, _display.Stat(s, species));
                Rectangle(170, y + 11, 190, 10, 5, colors.Line);
                Rectangle(170, y + 11, 190d * Display.InheritableLevel(creature, s) / maximum, 10, 5, colors.Primary);
                Text(Width - Margin, y + 21, 17, colors.Text, wild < 0 ? "?" : Display.SplitLevel(wild, mutated), 600, "end");
                y += RowHeight;
            }

            var regions = Enumerable.Range(0, creature.colors?.Length ?? 0).Where(r => species.EnabledColorRegions?.ElementAtOrDefault(r) != false).ToArray();
            if (regions.Any(r => creature.colors[r] != 0))
            {
                Text(Margin, y + 29, 16, colors.Text, _texts["Cores"]);
                foreach (var (region, i) in regions.Select((r, i) => (r, i)))
                {
                    var color = CreatureColors.CreatureColor(creature.colors[region]);
                    Rectangle(170 + i * 48, y + 10, 40, 28, 6, $"rgb({color.R},{color.G},{color.B})", colors.Muted);
                    Text(190 + i * 48, y + 29, 13, ReadableColor.On(color), creature.colors[region].ToString(CultureInfo.InvariantCulture), 400, "middle");
                }
                y += 48;
            }

            var details = new[]
            {
                creature.isBred ? $"{_texts["Imprinting"]}: {_display.Percent(creature.imprintingBonus)}" : null,
                creature.Mutations > 0 ? $"{_texts["Mutações"]}: {_display.Number(creature.Mutations)}" : null,
                creature.generation > 0 ? $"{_texts["Geração"]}: {creature.generation}" : null
            }.Where(d => d != null).ToArray();
            if (details.Length > 0)
            {
                Text(Margin, y + 27, 15, colors.Muted, string.Join(", ", details));
                y += 34;
            }

            var height = y + 20;
            return ($"""
                     <svg xmlns="http://www.w3.org/2000/svg" width="{Width}" height="{height}" viewBox="0 0 {Width} {height}" font-family="Segoe UI, sans-serif"><rect width="{Width}" height="{height}" fill="{colors.Background}"/>{content}</svg>
                     """, height);

            void Text(double x, double top, int size, string color, string text, int weight = 400, string anchor = "start") =>
                content.Append(CultureInfo.InvariantCulture, $"""<text x="{x}" y="{top}" font-size="{size}" font-weight="{weight}" text-anchor="{anchor}" fill="{color}">{SecurityElement.Escape(WithoutControls(text))}</text>""");

            void Rectangle(double x, double top, double width, double boxHeight, int radius, string color, string border = "none") =>
                content.Append(CultureInfo.InvariantCulture, $"""<rect x="{x}" y="{top}" width="{width:0.#}" height="{boxHeight}" rx="{radius}" fill="{color}" stroke="{border}"/>""");
        }

        /// <summary>
        /// One picture with several creatures next to each other.
        /// </summary>
        public (string svg, int width, int height) CreateSheet(IReadOnlyList<Creature> creatures, bool dark)
        {
            var pictures = creatures.Select(c => Create(c, dark)).ToArray();
            if (pictures.Length == 1) return (pictures[0].svg, Width, pictures[0].height);

            var columns = Math.Min(MaximumColumns, (int)Math.Ceiling(Math.Sqrt(pictures.Length)));
            var content = new StringBuilder();
            var top = 0;
            foreach (var row in pictures.Chunk(columns))
            {
                for (var i = 0; i < row.Length; i++) content.Append(CultureInfo.InvariantCulture, $"""<svg x="{i * Width}" y="{top}" width="{Width}" height="{row[i].height}">{row[i].svg}</svg>""");
                top += row.Max(p => p.height);
            }
            var width = columns * Width;
            return ($"""<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{top}"><rect width="{width}" height="{top}" fill="{(dark ? Dark : Light).Background}"/>{content}</svg>""", width, top);
        }

        private static string Short(string text, int length) => text == null || text.Length <= length ? text : text[..(length - 1)].TrimEnd() + "…";

        /// <summary>
        /// Names can contain characters that are not allowed in XML.
        /// </summary>
        private static string WithoutControls(string text) => string.Concat((text ?? string.Empty).EnumerateRunes().Where(r => r != Rune.ReplacementChar && !Rune.IsControl(r)));
    }
}
