using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;

namespace ASB.Application
{
    /// <summary>
    /// Timers and incubations of the library. The clocks of the original classes are not used, because these need their list control.
    /// </summary>
    public sealed class TrackingService
    {
        private readonly LibraryService _library;
        private readonly RaisingService _raising;

        public TrackingService(LibraryService library, RaisingService raising)
        {
            _library = library;
            _raising = raising;
        }

        public IEnumerable<TimerListEntry> Timers => (_library.Current.timerListEntries ?? new List<TimerListEntry>()).OrderBy(Remaining);

        public IEnumerable<IncubationTimerEntry> Incubations => (_library.Current.incubationListEntries ?? new List<IncubationTimerEntry>()).OrderBy(Remaining);

        public static TimeSpan Remaining(TimerListEntry timer) => timer.timerIsRunning ? timer.time - DateTime.Now : timer.leftTime;

        public static TimeSpan Remaining(IncubationTimerEntry entry) => entry.timerIsRunning ? entry.incubationEnd - DateTime.Now : entry.incubationDuration;

        public void AddTimer(string name, TimeSpan duration, Creature creature = null) => _library.Update(l => (l.timerListEntries ??= new List<TimerListEntry>()).Add(
            new TimerListEntry { name = name, time = DateTime.Now + duration, leftTime = duration, creature = creature, group = "Custom" }));

        public void Remove(TimerListEntry timer) => _library.Update(l => l.timerListEntries.Remove(timer));

        public void Restore(TimerListEntry timer) => _library.Update(l => l.timerListEntries.Add(timer));

        public void Toggle(TimerListEntry timer) => _library.Update(_ =>
        {
            var remaining = Remaining(timer);
            timer.timerIsRunning = !timer.timerIsRunning;
            timer.leftTime = remaining;
            if (timer.timerIsRunning) timer.time = DateTime.Now + remaining;
        });

        /// <param name="by">Negative: the timers end earlier.</param>
        public void ExtendAll(TimeSpan by) => _library.Update(l =>
        {
            foreach (var timer in l.timerListEntries.Where(t => Remaining(t) > TimeSpan.Zero))
            {
                timer.leftTime = Remaining(timer) + by;
                timer.time = DateTime.Now + timer.leftTime;
            }
        });

        /// <returns>The removed timers.</returns>
        public IReadOnlyList<TimerListEntry> RemoveEnded()
        {
            var ended = Timers.Where(t => Remaining(t) <= TimeSpan.Zero).ToArray();
            _library.Update(l => l.timerListEntries.RemoveAll(ended.Contains));
            return ended;
        }

        public void Extend(TimerListEntry timer, TimeSpan by) => _library.Update(_ =>
        {
            var remaining = Remaining(timer);
            if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
            timer.leftTime = remaining + by;
            timer.time = DateTime.Now + timer.leftTime;
        });

        /// <summary>
        /// Starts the incubation or pregnancy. The mother cannot mate until the cooldown is over.
        /// </summary>
        public void StartIncubation(Creature mother, Creature father)
        {
            var times = _raising.TimesOf(mother.Species);
            if (times == null) return;
            _library.Update(l => (l.incubationListEntries ??= new List<IncubationTimerEntry>()).Add(new IncubationTimerEntry(mother, father, times.Incubation, true)));
            // a pregnant creature can mate again after the birth
            _library.Update(new[] { mother }, c => c.cooldownUntil = DateTime.Now + times.CooldownMin + (times.IsPregnancy ? times.Incubation : TimeSpan.Zero));
        }

        public void Toggle(IncubationTimerEntry entry) => _library.Update(_ => entry.StartStopTimer(!entry.timerIsRunning));

        public void Remove(IncubationTimerEntry entry) => _library.Update(l => l.incubationListEntries.Remove(entry));

        public void Restore(IncubationTimerEntry entry) => _library.Update(l => l.incubationListEntries.Add(entry));

        /// <summary>
        /// Creatures that are not adult, the first to be adult first.
        /// </summary>
        public IEnumerable<Creature> Growing => _library.Creatures.Where(c => c.Status != CreatureStatus.Dead && _raising.IsGrowing(c)).OrderBy(_raising.Remaining);

        public void PauseGrowing(Creature creature, bool pause) => _library.Update(new[] { creature }, c => c.StartStopMatureTimer(!pause));

        /// <param name="maturation">0 to 1</param>
        public void SetMaturation(Creature creature, double maturation) => _library.Update(new[] { creature }, c =>
        {
            c.growingPaused = false;
            c.growingUntil = maturation >= 1 ? null : _raising.GrownAt(c.Species, maturation);
        });
    }
}
