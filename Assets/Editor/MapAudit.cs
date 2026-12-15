using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using Aeternal.Core;
using Aeternal.Encounters;

namespace Aeternal.EditorTools
{
    /// <summary>
    /// Generates each region's branching map many times and reports what came out: whether every
    /// map is sound (all nodes reachable, all paths end at the boss), whether a merchant and a
    /// rest are always on offer, and how often each enemy appears and where. Observations only:
    /// it prints counts, it does not judge them.
    /// </summary>
    public static class MapAudit
    {
        /// <summary>Menu entry: audits 1000 maps per region and logs the report.</summary>
        [MenuItem("Aeternal/Audit Generated Maps")]
        public static void RunFromMenu() => UnityEngine.Debug.Log(Run(1000));

        /// <summary>Audits this many generated maps per branching region; returns the report as Markdown.</summary>
        public static string Run(int samples)
        {
            var report = new StringBuilder();
            var maps = AssetDatabase.FindAssets("t:MapData")
                .Select(g => AssetDatabase.LoadAssetAtPath<MapData>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(m => m != null && m.branchingMap).OrderBy(m => m.name);
            foreach (var data in maps)
            {
                int unsound = 0, noShop = 0, noRest = 0, sameOpening = 0, openingFights = 0, fewestFights = int.MaxValue, mostShops = 0;
                var seen = new Dictionary<string, int>();
                var firstFloor = new Dictionary<string, int>();
                var types = new Dictionary<MapNodeType, int>();
                int nodes = 0;
                for (int seed = 0; seed < samples; seed++)
                {
                    var map = RunMap.Generate(data, new System.Random(seed));
                    if (!map.IsSound()) unsound++;
                    if (!map.nodes.Any(n => n.type == MapNodeType.Shop)) noShop++;
                    if (!map.nodes.Any(n => n.type == MapNodeType.Rest)) noRest++;
                    fewestFights = System.Math.Min(fewestFights, FewestFights(map));
                    mostShops = System.Math.Max(mostShops, map.nodes.Count(n => n.type == MapNodeType.Shop));
                    var opening = map.Floor(0).Where(n => n.type == MapNodeType.Enemy).Select(n => n.encounter).ToList();
                    if (opening.Count > 1) { openingFights++; if (opening.Distinct().Count() == 1) sameOpening++; }
                    foreach (var node in map.nodes)
                    {
                        nodes++;
                        types[node.type] = types.TryGetValue(node.type, out int t) ? t + 1 : 1;
                        if (node.encounter == null) continue;
                        Count(seen, node.encounter.displayName);
                        if (node.floor == 0) Count(firstFloor, node.encounter.displayName);
                    }
                }
                report.AppendLine($"## {data.name} ({samples} maps, seeds 0-{samples - 1})");
                report.AppendLine($"- Maps where a node is unreachable or a path misses the boss: {unsound}");
                report.AppendLine($"- Maps with no merchant: {noShop}; with no rest: {noRest}");
                report.AppendLine($"- First floors with two or more enemy nodes: {openingFights}; of those, all the same enemy: {sameOpening}");
                report.AppendLine($"- Fewest fights on any route to the boss (boss not counted), over all maps: {fewestFights}; most merchants in one map: {mostShops}");
                report.AppendLine($"- Node types per map: {string.Join(", ", types.OrderBy(p => p.Key).Select(p => $"{p.Key} {p.Value / (float)samples:0.00}"))}");
                var intended = data.normalEncounters.Concat(data.eliteEncounters).Append(data.bossEncounter).Where(e => e != null);
                report.AppendLine("| Enemy | Appearances per map | On the first floor (share of maps' first-floor fights) |");
                report.AppendLine("|---|---|---|");
                int firstTotal = firstFloor.Values.Sum();
                foreach (var enemy in intended.Select(e => e.displayName).Distinct())
                {
                    seen.TryGetValue(enemy, out int total);
                    firstFloor.TryGetValue(enemy, out int first);
                    report.AppendLine($"| {enemy} | {total / (float)samples:0.00} | {(firstTotal > 0 ? 100f * first / firstTotal : 0f):0}% |");
                }
                report.AppendLine();
            }
            return report.ToString();
        }

        /// <summary>The fewest enemy and elite nodes a route from the first floor to the boss passes.</summary>
        static int FewestFights(RunMap map)
        {
            var best = new Dictionary<int, int>();
            for (int f = map.FloorCount - 1; f >= 0; f--)
                foreach (var node in map.Floor(f))
                {
                    int here = node.type == MapNodeType.Enemy || node.type == MapNodeType.Elite ? 1 : 0;
                    best[node.id] = here + (node.next.Count > 0 ? node.next.Min(id => best[id]) : 0);
                }
            return map.Floor(0).Min(n => best[n.id]);
        }

        static void Count(Dictionary<string, int> counts, string key) =>
            counts[key] = counts.TryGetValue(key, out int n) ? n + 1 : 1;
    }
}
