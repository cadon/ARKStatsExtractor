using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ASB.Application;
using ASB.UI.Localization;

namespace ASB.UI.Services
{
    public enum StatusFilter { All, Available, Cryopod, NotUsable }

    /// <summary>
    /// Column the table is sorted by.
    /// </summary>
    public readonly record struct SortKey(string Column, int Stat = -1)
    {
        public const string Name = "name", Level = "level", Potential = "potential", Records = "records";

        public static SortKey OfStat(int stat) => new("stat", stat);
    }

    public sealed record Sort(SortKey Key, bool Descending);

    /// <summary>
    /// Search, filters, order and selection of the library. They are kept when the user visits another page.
    /// </summary>
    public sealed class LibraryView
    {
        /// <summary>
        /// Columns the user can show additionally.
        /// </summary>
        public static readonly string[] ExtraColumns = { "mutation", "generation", "max", "cooldown", "colors", "owner", "tribe", "server", "tags", "status" };

        private readonly LibraryService _library;
        private readonly AppState _state;
        private readonly Texts _texts;
        private readonly Display _display;

        public LibraryView(LibraryService library, AppState state, Texts texts, Display display)
        {
            _library = library;
            _state = state;
            _texts = texts;
            _display = display;
        }

        /// <summary>
        /// Null: all species.
        /// </summary>
        public Species Species { get; set; }
        public Sex? Sex { get; set; }
        public StatusFilter Status { get; set; }
        public string Tag { get; set; }
        public SortedDictionary<int, int> StatMinimums { get; } = new();
        public List<Sort> Sorts { get; private set; } = new();

        /// <summary>
        /// Stat displayed if there is not enough space for all.
        /// </summary>
        public int FocusStat { get; set; } = Display.MainStats[0];

        public Guid Selected { get; private set; }

        /// <summary>
        /// Creatures checked for an action with several creatures, null if this mode is not active.
        /// </summary>
        public HashSet<Guid> Checked { get; set; }

        public bool IsActive => _state.Query.Length > 0 || Species != null || Sex != null || Status != StatusFilter.All || Tag != null || StatMinimums.Count > 0;

        public void Select(Guid guid) => Selected = guid;

        public void Clear()
        {
            (Species, Sex, Status, Tag) = (null, null, StatusFilter.All, null);
            StatMinimums.Clear();
            _state.Search(string.Empty);
        }

        /// <param name="name">Name for the filters that are active now.</param>
        public SavedFilter Save(string name) => new()
        {
            Name = name, Query = _state.Query, Species = Species?.blueprintPath, Sex = Sex, Status = Status.ToString(), Tag = Tag, StatMinimums = new Dictionary<int, int>(StatMinimums)
        };

        /// <summary>
        /// Uses saved filters. A species that is not in this library is ignored.
        /// </summary>
        public void Use(SavedFilter filter)
        {
            Clear();
            Species = _library.Creatures.FirstOrDefault(c => c.speciesBlueprint == filter.Species)?.Species;
            (Sex, Tag) = (filter.Sex, filter.Tag);
            Status = Enum.TryParse<StatusFilter>(filter.Status, out var status) ? status : StatusFilter.All;
            foreach (var (stat, minimum) in filter.StatMinimums) StatMinimums[stat] = minimum;
            _state.Search(filter.Query ?? string.Empty);
        }

        /// <summary>
        /// Creatures that match all filters except the status, so the number per status can be displayed.
        /// </summary>
        public IReadOnlyList<Creature> WithoutStatusFilter()
        {
            var words = Plain(_state.Query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return _library.Creatures.Where(c =>
                (Species == null || c.Species == Species) && (Sex == null || c.sex == Sex) && (Tag == null || c.tags?.Contains(Tag) == true)
                && StatMinimums.All(m => Display.InheritableLevel(c, m.Key) >= m.Value)
                && (words.Length == 0 || Plain($"{c.name} {c.Species.DescriptiveNameAndMod} {c.owner} {c.tribe} {(c.tags == null ? null : string.Join(" ", c.tags))}") is var text && words.All(text.Contains))).ToArray();
        }

        public static bool Matches(Creature c, StatusFilter filter) => filter switch
        {
            StatusFilter.Available => c.Status == CreatureStatus.Available,
            StatusFilter.Cryopod => c.Status is CreatureStatus.Cryopod or CreatureStatus.Obelisk,
            StatusFilter.NotUsable => c.Status is CreatureStatus.Unavailable or CreatureStatus.Dead,
            _ => true
        };

        public IReadOnlyList<(Species species, Creature[] creatures)> Group(IEnumerable<Creature> creatures) => creatures.Where(c => Matches(c, Status))
            .GroupBy(c => c.Species).OrderBy(g => Display.Species(g.Key), StringComparer.CurrentCultureIgnoreCase).Select(g => (g.Key, Order(g).ToArray())).ToArray();

        /// <summary>
        /// Sorts by a column, the column used before is the second criterion.
        /// </summary>
        public void SortBy(SortKey key, bool reverseIfSame = true)
        {
            var first = Sorts.FirstOrDefault();
            if (first?.Key == key)
            {
                if (reverseIfSame) Sorts[0] = first with { Descending = !first.Descending };
                return;
            }
            Sorts = Sorts.Where(s => s.Key != key).Prepend(new Sort(key, key.Column != SortKey.Name)).Take(2).ToList();
        }

        /// <summary>
        /// e.g. "Vida (maior primeiro), depois Dano (maior primeiro)"
        /// </summary>
        public string SortText => string.Join(_texts[", depois "], Sorts.Select(s =>
            $"{NameOf(s.Key)} ({(s.Key.Column == SortKey.Name ? s.Descending ? _texts["Z a A"] : _texts["A a Z"] : s.Descending ? _texts["maior primeiro"] : _texts["menor primeiro"])})"));

        public string NameOf(SortKey key) => key.Column switch
        {
            SortKey.Name => _texts["Nome"],
            SortKey.Level => _texts["Nível"],
            SortKey.Potential => _texts["Potencial"],
            SortKey.Records => _texts["Recordes"],
            _ => _display.Stat(key.Stat)
        };

        public string ColumnName(string column) => column switch
        {
            "mutation" => _texts["Mutações"],
            "generation" => _texts["Geração"],
            "max" => _texts["Nível máximo"],
            "cooldown" => _texts["Cooldown"],
            "colors" => _texts["Cores"],
            "owner" => _texts["Dono"],
            "tribe" => _texts["Tribo"],
            "server" => _texts["Servidor"],
            "tags" => _texts["Etiquetas"],
            _ => _texts["Situação"]
        };

        /// <summary>
        /// Stats in which the creature is the best of its species. Empty if there is nothing to compare with.
        /// </summary>
        public int[] RecordsOf(Creature c) => HasOthers(c) ? Display.MainStats.Where(s => c.IsTopStat(s) && c.levelsWild[s] > 0).ToArray() : Array.Empty<int>();

        /// <summary>
        /// Levels compared with a creature that has all records, in percent. Null if there is nothing to compare with.
        /// </summary>
        public int? PotentialOf(Creature c) => HasOthers(c) ? c.topness / 10 : null;

        private bool HasOthers(Creature c)
        {
            if (_countedFor != _library.Creatures)
            {
                _counts = _library.Creatures.CountBy(x => x.Species).ToDictionary();
                _countedFor = _library.Creatures;
            }
            return _counts.GetValueOrDefault(c.Species) > 1;
        }

        private Dictionary<Species, int> _counts;
        private IReadOnlyList<Creature> _countedFor;

        private IEnumerable<Creature> Order(IEnumerable<Creature> creatures)
        {
            IOrderedEnumerable<Creature> ordered = null;
            foreach (var (key, descending) in Sorts)
            {
                if (key.Column == SortKey.Name)
                {
                    var comparer = StringComparer.Create(_texts.Culture, true);
                    ordered = ordered == null ? descending ? creatures.OrderByDescending(c => c.name, comparer) : creatures.OrderBy(c => c.name, comparer)
                        : descending ? ordered.ThenByDescending(c => c.name, comparer) : ordered.ThenBy(c => c.name, comparer);
                    continue;
                }
                Func<Creature, int> value = key.Column switch
                {
                    SortKey.Level => c => c.Level,
                    SortKey.Potential => c => c.topness,
                    SortKey.Records => c => RecordsOf(c).Length,
                    _ => c => Display.InheritableLevel(c, key.Stat)
                };
                ordered = ordered == null ? descending ? creatures.OrderByDescending(value) : creatures.OrderBy(value)
                    : descending ? ordered.ThenByDescending(value) : ordered.ThenBy(value);
            }
            return ordered ?? creatures;
        }

        /// <summary>
        /// Without accents and case.
        /// </summary>
        private static string Plain(string text) =>
            string.Concat(text.Normalize(System.Text.NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).ToLowerInvariant();
    }
}
