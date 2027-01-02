using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.species;
using ASB.Application;

namespace ASB.UI.Services
{
    public enum CompareState { First, Above, Same, Below, Unknown }

    /// <summary>
    /// A stat of a creature compared with the best of the library.
    /// </summary>
    /// <param name="Best">Wild and mutation levels of the best creature, -1 if there is none.</param>
    /// <param name="BestMutated">The part of the best level that is from mutations.</param>
    public sealed record StatComparison(int Stat, string Name, string Value, int Wild, int Mutated, int Dom, int Best, int BestMutated, bool IsAmbiguous)
    {
        public int Difference => Wild + Mutated - Best;

        public CompareState State => Wild < 0 ? CompareState.Unknown : Best < 0 ? CompareState.First : Difference switch
        {
            > 0 => CompareState.Above,
            0 => CompareState.Same,
            _ => CompareState.Below
        };

        public static IReadOnlyList<StatComparison> Of(Display display, LibraryService library, CreatureDraft draft)
        {
            var others = library.Creatures.Where(c => c.Species == draft.Species && c != draft.Existing).ToArray();
            return Display.StatOrder.Where(s => s != Stats.Torpidity && draft.Species.UsesStat(s)).Select(s =>
            {
                var levels = draft.Levels[s];
                var best = others.Where(c => c.levelsWild[s] >= 0).MaxBy(c => Display.InheritableLevel(c, s));
                return new StatComparison(s, display.Stat(s, draft.Species), display.StatValue(s, draft.Values[s]), levels.Wild, levels.Mutated, levels.Dom,
                    best == null ? -1 : Display.InheritableLevel(best, s), best == null ? 0 : Display.MutationLevel(best, s), levels.State == StatState.Ambiguous);
            }).ToArray();
        }
    }
}
