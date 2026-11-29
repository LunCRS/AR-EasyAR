using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CityBuilder.Editor
{
    public static class NpcDialogueChecks
    {
        private static int assertions;
        [MenuItem("Tools/City Builder/Run NPC Dialogue Checks")]
        public static void Run()
        {
            assertions = 0;
            var clips = NpcDialogueCorpus.Load();
            Check(clips.Count == 81, "all 81 corpus clips load");
            Check(clips.Select(c => c.id).Distinct().Count() == 81, "corpus IDs are unique");
            var population = new CityResidentPopulation(0, 6, 17);
            Check(population.Count == CityResidentPopulation.StartingPopulation, "starting population exists");
            Check(population.Records.Select(r => r.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == population.Count, "resident names are unique");
            var save = new CitySaveData { HasCity = true };
            var shown = 0;
            var service = new NpcDialogueService(population, save, bubble => shown++ , 23);
            service.PlayGroupIdle(population.Records.Take(2).ToList());
            Check(service.Log.Cards.Count == 1 && service.Log.Cards[0].bubbles.Count > 0, "group dialogue creates a log card");
            var move = service.BeginTileMove("move-check", 7, "the plaza", population.Records.Take(2).ToList());
            service.CompleteTileMove(move, "small_shift", "move-check", 7, "the plaza", population.Records.Take(2).ToList(), "from (0,0,0) to (1,0,0)");
            Check(move.bubbles.Count == 3 && move.bubbles[0].corpusId == "T07", "small shift selects T07");
            Check(move.bubbles.All(b => !b.text.Contains("{tile.name}") && !b.text.Contains("{A.name}")), "runtime tokens are resolved");
            service.SaveTo(save);
            var restored = new NpcObservationLogStore(save);
            Check(restored.Cards.Count == service.Log.Cards.Count, "observation log round trips through extension JSON");
            Check(shown == service.Log.Cards.Sum(c => c.bubbles.Count), "every saved line was presented");
            Debug.Log("[NpcDialogueChecks] PASS: " + assertions + " assertions.");
        }
        private static void Check(bool condition, string name)
        { assertions++; if (!condition) throw new InvalidOperationException("NPC dialogue check failed: " + name); }
    }
}
