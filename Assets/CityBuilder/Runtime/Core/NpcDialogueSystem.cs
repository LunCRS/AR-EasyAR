using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace CityBuilder
{
    [Serializable] public sealed class NpcDialogueLine { public string speaker; public string text; }
    [Serializable] public sealed class NpcDialogueClip { public string id; public string trigger; public string when; public NpcDialogueLine[] lines; }

    [Serializable] public sealed class NpcBubbleRecord
    {
        public int lineIndex; public string corpusId; public int npcId; public string displayName; public string text;
    }
    [Serializable] public sealed class NpcObservationCard
    {
        public string interactionId; public string category; public string timestampUtc;
        public string moveId; public int tileId; public string tileName; public string operationStage; public string worldChange;
        public List<NpcBubbleRecord> bubbles = new List<NpcBubbleRecord>();
    }
    [Serializable] public sealed class NpcObservationState { public List<NpcObservationCard> cards = new List<NpcObservationCard>(); }

    public sealed class NpcObservationLogStore
    {
        public const string ExtensionKey = "npc.observation.log";
        private readonly List<NpcObservationCard> cards = new List<NpcObservationCard>();
        public IReadOnlyList<NpcObservationCard> Cards => cards;
        public NpcObservationLogStore(CitySaveData save)
        {
            if (save == null) return;
            var extension = save.FindExtension(ExtensionKey);
            if (extension == null || string.IsNullOrEmpty(extension.Json)) return;
            try { var state = JsonUtility.FromJson<NpcObservationState>(extension.Json); if (state?.cards != null) cards.AddRange(state.cards.Where(c => c != null)); }
            catch (Exception e) { Debug.LogWarning("[NPC] Failed to load observation log: " + e.Message); }
        }
        public NpcObservationCard Begin(string category, string moveId = null, int tileId = 0, string tileName = null, string stage = null)
        {
            var card = new NpcObservationCard { interactionId = Guid.NewGuid().ToString("N"), category = category ?? "town-life",
                timestampUtc = DateTime.UtcNow.ToString("o"), moveId = moveId ?? "", tileId = tileId, tileName = tileName ?? "",
                operationStage = stage ?? "" };
            cards.Insert(0, card); return card;
        }
        public void Append(NpcObservationCard card, NpcBubbleRecord bubble)
        {
            if (card == null || bubble == null || card.bubbles.Any(b => b.lineIndex == bubble.lineIndex && b.corpusId == bubble.corpusId)) return;
            card.bubbles.Add(bubble);
        }
        public void UpdateMove(NpcObservationCard card, string stage, string change)
        { if (card == null) return; card.operationStage = stage ?? card.operationStage; card.worldChange = change ?? card.worldChange; }
        public void WriteTo(CitySaveData save)
        {
            if (save == null) return;
            save.SetExtension(ExtensionKey, JsonUtility.ToJson(new NpcObservationState { cards = new List<NpcObservationCard>(cards) }));
        }
    }

    public sealed class NpcBubble
    {
        public string CorpusId; public int LineIndex; public int NpcId; public string DisplayName; public string Text;
    }

    public sealed class NpcDialogueService
    {
        private static readonly Regex Token = new Regex(@"\{([ABC])\.name\}|\{tile\.name\}", RegexOptions.Compiled);
        private readonly List<NpcDialogueClip> clips;
        private readonly CityResidentPopulation population;
        private readonly System.Random random;
        private readonly HashSet<string> recent = new HashSet<string>();
        private readonly Action<NpcBubble> bubbleShown;
        private readonly Action changed;
        public NpcObservationLogStore Log { get; }

        public NpcDialogueService(CityResidentPopulation population, CitySaveData save, Action<NpcBubble> bubbleShown = null, int seed = 0, Action changed = null)
        {
            this.population = population; this.bubbleShown = bubbleShown; this.changed = changed; random = new System.Random(seed == 0 ? Environment.TickCount : seed);
            Log = new NpcObservationLogStore(save); clips = NpcDialogueCorpus.Load();
        }
        public void SaveTo(CitySaveData save) => Log.WriteTo(save);
        public void PlayAmbientSolo(ResidentRecord resident)
        {
            if (resident == null) return;
            var clip = Pick("ambient_solo", "idle_or_wandering", 1); if (clip == null) return;
            Play(clip, new[] { resident }, null, null, "town-life");
        }
        public void PlayGroupIdle(IList<ResidentRecord> residents)
        {
            if (residents == null || residents.Count < 2) return;
            var clip = Pick("group_idle", "group_formed", residents.Count); if (clip == null) return;
            Play(clip, residents, null, null, "town-life");
        }
        public NpcObservationCard BeginTileMove(string moveId, int tileId, string tileName, IList<ResidentRecord> residents)
        {
            var card = Log.Begin("tile-move", moveId, tileId, tileName, "lifted"); changed?.Invoke(); return card;
        }
        public void CompleteTileMove(NpcObservationCard card, string condition, string moveId, int tileId, string tileName, IList<ResidentRecord> residents, string change)
        {
            if (card == null) return;
            var clip = Pick("group_tile_move", condition, residents == null ? 0 : residents.Count);
            if (clip != null) Play(clip, residents, tileName, card, "tile-move");
            Log.UpdateMove(card, "落下", change);
            changed?.Invoke();
        }
        public void RecordLiftOnly(NpcObservationCard card) => Log.UpdateMove(card, "提起", "");

        private NpcDialogueClip Pick(string trigger, string when, int participantCount)
        {
            var candidates = clips.Where(c => c != null && c.trigger == trigger && c.when == when &&
                c.lines != null && c.lines.Select(l => l.speaker).Distinct().Count() <= participantCount &&
                !recent.Contains(c.id)).ToList();
            if (candidates.Count == 0) candidates = clips.Where(c => c != null && c.trigger == trigger && c.when == when &&
                c.lines != null && c.lines.Select(l => l.speaker).Distinct().Count() <= participantCount).ToList();
            if (candidates.Count == 0) return null;
            var clip = candidates[random.Next(candidates.Count)]; recent.Add(clip.id);
            if (recent.Count > 12) recent.Remove(recent.First());
            if (clip.id == "M15" || clip.id == "M21") { recent.Add("M15"); recent.Add("M21"); }
            return clip;
        }
        private void Play(NpcDialogueClip clip, IList<ResidentRecord> residents, string tileName, NpcObservationCard card, string category)
        {
            if (clip == null || residents == null || residents.Count == 0) return;
            if (card == null) card = Log.Begin(category);
            var speakers = clip.lines.Select(l => l.speaker).Distinct().ToList();
            var bound = new Dictionary<string, ResidentRecord>();
            for (int i = 0; i < speakers.Count && i < residents.Count; i++) bound[speakers[i]] = residents[i];
            for (int i = 0; i < clip.lines.Length; i++)
            {
                var line = clip.lines[i]; if (line == null || !bound.TryGetValue(line.speaker, out var npc)) continue;
                if (line.text.Contains("{tile.name}") && string.IsNullOrEmpty(tileName)) continue;
                string text = Token.Replace(line.text, m => m.Value == "{tile.name}" ? tileName :
                    (bound.TryGetValue(m.Groups[1].Value, out var target) ? target.Name : m.Value));
                var bubble = new NpcBubble { CorpusId = clip.id, LineIndex = i, NpcId = npc.Id, DisplayName = npc.Name, Text = text };
                Log.Append(card, new NpcBubbleRecord { corpusId = clip.id, lineIndex = i, npcId = npc.Id, displayName = npc.Name, text = text });
                bubbleShown?.Invoke(bubble);
            }
            changed?.Invoke();
        }
    }

    public static class NpcDialogueCorpus
    {
        private static readonly string[] FallbackNames = { "Pip", "Dot", "Bean", "Momo", "Lulu", "Nori", "Kip", "Pebble", "Tilly", "Bo", "Poppy", "Coco" };
        private static string[] names;
        public static string[] NamePool
        {
            get
            {
                if (names != null) return names;
                var text = Resources.Load<TextAsset>("CityBuilderDialogue/names");
                if (text != null)
                {
                    var values = Regex.Matches(text.text, "\\\"([^\\\"]+)\\\"");
                    var parsed = new List<string>();
                    for (int i = 0; i < values.Count; i++) if (!string.IsNullOrEmpty(values[i].Groups[1].Value)) parsed.Add(values[i].Groups[1].Value);
                    if (parsed.Count > 0) names = parsed.ToArray();
                }
                return names ?? (names = (string[])FallbackNames.Clone());
            }
        }
        public static List<NpcDialogueClip> Load()
        {
            var result = new List<NpcDialogueClip>();
            var text = Resources.Load<TextAsset>("CityBuilderDialogue/corpus");
            if (text == null) return result;
            using (var reader = new StringReader(text.text))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    try { var clip = JsonUtility.FromJson<NpcDialogueClip>(line); if (clip != null && !string.IsNullOrEmpty(clip.id)) result.Add(clip); }
                    catch (Exception e) { Debug.LogWarning("[NPC] Invalid corpus line: " + e.Message); }
                }
            }
            return result;
        }
    }
}

