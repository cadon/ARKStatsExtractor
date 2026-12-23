using System;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ARKBreedingStats.Tests
{
    [TestClass]
    public class CreatureCollectionMergeTests
    {
        private static Creature CreateCreature(Guid guid, DateTime? cooldownUntil)
        {
            var species = new Species { blueprintPath = "test", name = "Test" };
            return new Creature(species, "Test", "owner", "tribe", Sex.Female,
                new int[Stats.StatsCount], new int[Stats.StatsCount], new int[Stats.StatsCount])
            {
                guid = guid,
                cooldownUntil = cooldownUntil
            };
        }

        [TestMethod]
        public void MergeCreatureList_ClearingCooldown_ReportsChange()
        {
            var guid = Guid.NewGuid();
            var collection = new CreatureCollection();
            collection.MergeCreatureList(new[] { CreateCreature(guid, DateTime.Now.AddYears(47)) });

            var updated = CreateCreature(guid, null);
            Assert.IsTrue(collection.MergeCreatureList(new[] { updated }), "Clearing a cooldown should count as an update.");
            Assert.IsNull(collection.creatures[0].cooldownUntil);
        }

        [TestMethod]
        public void MergeCreatureList_UnchangedCooldownWithSmallDrift_DoesNotReportChange()
        {
            var guid = Guid.NewGuid();
            var cooldown = DateTime.Now.AddHours(2);
            var collection = new CreatureCollection();
            collection.MergeCreatureList(new[] { CreateCreature(guid, cooldown) });

            var updated = CreateCreature(guid, cooldown.AddSeconds(5));
            Assert.IsFalse(collection.MergeCreatureList(new[] { updated }), "Tiny drift in a recalculated cooldown should not count as a change.");
        }
    }
}
