using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.Traits;
using ASB.Application;

namespace ASB.UI.Services
{
    /// <summary>
    /// Editable copy of a creature.
    /// </summary>
    public sealed class CreatureForm
    {
        public string Name { get; set; }
        public Sex Sex { get; set; }
        public CreatureStatus Status { get; set; }
        public string Owner { get; set; }
        public string Tribe { get; set; }
        public string Server { get; set; }
        public string Note { get; set; }
        public string Tags { get; set; }
        public Creature Mother { get; set; }
        public Creature Father { get; set; }
        public int MutationsMaternal { get; set; }
        public int MutationsPaternal { get; set; }
        public CreatureOrigin Origin { get; set; }
        public double TamingEffectiveness { get; set; }
        public double Imprinting { get; set; }
        public bool Neutered { get; set; }
        public bool Mutagen { get; set; }
        public int[] Wild { get; private set; }
        public int[] Mutated { get; private set; }
        public int[] Dom { get; private set; }
        public byte[] Colors { get; private set; }
        public List<CreatureTrait> Traits { get; private set; }

        public static CreatureForm Of(Creature c) => new()
        {
            Name = c.name,
            Sex = c.sex,
            Status = c.Status,
            Owner = c.owner,
            Tribe = c.tribe,
            Server = c.server,
            Note = c.note,
            Tags = c.tags == null ? null : string.Join(", ", c.tags),
            Mother = c.Mother,
            Father = c.Father,
            MutationsMaternal = c.mutationsMaternal,
            MutationsPaternal = c.mutationsPaternal,
            Origin = Display.OriginOf(c),
            TamingEffectiveness = c.tamingEff,
            Imprinting = c.imprintingBonus,
            Neutered = c.flags.HasFlag(CreatureFlags.Neutered),
            Mutagen = c.flags.HasFlag(CreatureFlags.MutagenApplied),
            Wild = c.levelsWild.ToArray(),
            Mutated = c.levelsMutated?.ToArray() ?? new int[Stats.StatsCount],
            Dom = c.levelsDom?.ToArray() ?? new int[Stats.StatsCount],
            Colors = c.colors?.ToArray() ?? new byte[Ark.ColorRegionCount],
            Traits = c.Traits?.ToList() ?? new List<CreatureTrait>()
        };

        /// <summary>
        /// Changes the creature. The parents are set by <see cref="LibraryService.SetParents"/>.
        /// </summary>
        public void ApplyTo(Creature c)
        {
            c.name = Name?.Trim();
            c.sex = Sex;
            c.Status = Status;
            c.owner = Owner;
            c.tribe = Tribe;
            c.server = Server;
            c.note = Note;
            c.tags = CreatureEdit.ParseTags(Tags);
            c.mutationsMaternal = MutationsMaternal;
            c.mutationsPaternal = MutationsPaternal;
            c.isBred = Origin == CreatureOrigin.Bred;
            // a negative effectiveness marks wild creatures
            c.tamingEff = Origin switch { CreatureOrigin.Bred => 1, CreatureOrigin.Wild => -3, _ => Math.Max(0, TamingEffectiveness) };
            c.imprintingBonus = Origin == CreatureOrigin.Bred ? Imprinting : 0;
            c.flags = c.flags & ~(CreatureFlags.Neutered | CreatureFlags.MutagenApplied) | (Neutered ? CreatureFlags.Neutered : 0) | (Mutagen ? CreatureFlags.MutagenApplied : 0);
            c.levelsWild = Wild.ToArray();
            c.levelsMutated = c.levelsMutated == null && Mutated.All(l => l == 0) ? null : Mutated.ToArray();
            c.levelsDom = Dom.ToArray();
            c.colors = c.colors == null && Colors.All(id => id == 0) ? null : Colors.ToArray();
            c.Traits = Traits.Count == 0 ? null : Traits.ToArray();
            c.InitializeFlags();
        }

        /// <summary>
        /// The torpor level is the sum of all wild and mutation levels.
        /// </summary>
        public void SetWild(int stat, int level)
        {
            Wild[Stats.Torpidity] += Math.Max(0, level) - Math.Max(0, Wild[stat]);
            Wild[stat] = level;
        }

        public void SetMutated(int stat, int level)
        {
            Wild[Stats.Torpidity] += level - Mutated[stat];
            Mutated[stat] = level;
        }

        public int Level => 1 + Math.Max(0, Wild[Stats.Torpidity]) + Dom.Sum();

        /// <summary>
        /// Used to recognize changes.
        /// </summary>
        public string Fingerprint => string.Join("|", Name, Sex, Status, Owner, Tribe, Server, Note, Tags, Mother?.guid, Father?.guid, MutationsMaternal, MutationsPaternal, Origin, TamingEffectiveness,
            Imprinting, Neutered, Mutagen, string.Join(",", Wild), string.Join(",", Mutated), string.Join(",", Dom), string.Join(",", Colors), string.Join(",", Traits.Select(t => t.ToDefinitionString())));
    }
}
