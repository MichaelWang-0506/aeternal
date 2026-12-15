using System.Collections.Generic;
using System.Linq;
using Aeternal.Encounters;

namespace Aeternal.Core
{
    /// <summary>What a map node holds.</summary>
    public enum MapNodeType { None, Enemy, Elite, Event, Rest, Treasure, Boss, Shop }

    /// <summary>One node of a region's branching map.</summary>
    public class RunMapNode
    {
        public int id;
        public int floor;
        public int order;                       // left-to-right position within the floor
        public MapNodeType type;
        public EncounterData encounter;         // for Enemy, Elite and Boss nodes
        public readonly List<int> next = new List<int>();
        public bool visited;

        public bool IsFight => type == MapNodeType.Enemy || type == MapNodeType.Elite || type == MapNodeType.Boss;
    }

    /// <summary>
    /// A Slay-the-Spire-style map for one region, generated per run from MapData: floors of
    /// 2-3 nodes climbing to a single boss. Each floor's node types follow MapData.floorPlan;
    /// nodes connect only to the floor above, without crossing, and every node is reachable.
    /// </summary>
    public class RunMap
    {
        public readonly List<RunMapNode> nodes = new List<RunMapNode>();
        public int FloorCount { get; private set; }

        public IEnumerable<RunMapNode> Floor(int floor) => nodes.Where(n => n.floor == floor).OrderBy(n => n.order);
        public RunMapNode Get(int id) => id >= 0 && id < nodes.Count ? nodes[id] : null;

        /// <summary>Rebuilds a saved map. Nodes must be in id order.</summary>
        public static RunMap Restore(int floorCount, IEnumerable<RunMapNode> nodes)
        {
            var map = new RunMap { FloorCount = floorCount };
            map.nodes.AddRange(nodes);
            return map;
        }

        public static RunMap Generate(MapData data, System.Random rng)
        {
            var map = new RunMap();
            var plan = data.floorPlan != null && data.floorPlan.Count > 0 ? data.floorPlan : MapFloorRule.DefaultPlan();
            map.FloorCount = plan.Count + 1; // + the boss floor

            for (int f = 0; f < plan.Count; f++)
            {
                var rule = plan[f];
                int count = rng.Next(rule.minNodes, rule.maxNodes + 1);
                var types = new List<MapNodeType>();
                for (int i = 0; i < count; i++) types.Add(rule.Pick(rng));
                // A floor's guaranteed types replace random nodes if they weren't rolled.
                Guarantee(types, rule.guaranteed, rule, rng);
                Guarantee(types, rule.alsoGuaranteed, rule, rng);
                Balance(types, rule);

                // Enemies already met on this floor: a floor shows different enemies while it can,
                // so picking a route is also picking an opponent.
                var met = new List<EncounterData>();
                for (int i = 0; i < count; i++)
                {
                    var node = new RunMapNode { id = map.nodes.Count, floor = f, order = i, type = types[i] };
                    node.encounter = PickEncounter(data, node.type, f, plan.Count, rng, met);
                    if (node.encounter != null) met.Add(node.encounter);
                    map.nodes.Add(node);
                }
            }
            map.nodes.Add(new RunMapNode
            {
                id = map.nodes.Count, floor = plan.Count, order = 0,
                type = MapNodeType.Boss, encounter = data.bossEncounter,
            });

            for (int f = 0; f < map.FloorCount - 1; f++) Connect(map.Floor(f).ToList(), map.Floor(f + 1).ToList(), rng);
            return map;
        }

        /// <summary>
        /// Makes sure the floor holds this type, replacing a random node. The first node of each
        /// of the floor's guaranteed types is kept, but a second copy of one can be replaced
        /// (two rolled Rests must still leave room for the guaranteed merchant).
        /// </summary>
        static void Guarantee(List<MapNodeType> types, MapNodeType type, MapFloorRule rule, System.Random rng)
        {
            if (type == MapNodeType.None || types.Contains(type)) return;
            var free = new List<int>();
            for (int i = 0; i < types.Count; i++)
            {
                bool keep = (types[i] == rule.guaranteed || types[i] == rule.alsoGuaranteed)
                            && types.IndexOf(types[i]) == i;
                if (!keep) free.Add(i);
            }
            if (free.Count > 0) types[free[rng.Next(free.Count)]] = type;
        }

        /// <summary>
        /// Keeps a rolled floor worth choosing from: a second merchant on the same floor becomes an
        /// enemy, and a floor that can hold enemies but rolled none gets one in place of a node that
        /// isn't guaranteed. Without this a run could reach the elites after a single fight.
        /// </summary>
        static void Balance(List<MapNodeType> types, MapFloorRule rule)
        {
            if (rule.enemyWeight <= 0f || types.Count < 2) return;
            for (int i = types.IndexOf(MapNodeType.Shop) + 1; i > 0 && i < types.Count; i++)
                if (types[i] == MapNodeType.Shop) types[i] = MapNodeType.Enemy;
            if (types.Contains(MapNodeType.Enemy) || types.Contains(MapNodeType.Elite)) return;
            for (int i = types.Count - 1; i >= 0; i--)
            {
                bool kept = (types[i] == rule.guaranteed || types[i] == rule.alsoGuaranteed) && types.IndexOf(types[i]) == i;
                if (kept) continue;
                types[i] = MapNodeType.Enemy;
                return;
            }
        }

        /// <summary>
        /// Links each node to the node(s) above it at the same relative position, sometimes a
        /// neighbour too, then gives any unreached node a link from its nearest neighbour below.
        /// Positions only ever increase together, so paths don't cross.
        /// </summary>
        static void Connect(List<RunMapNode> below, List<RunMapNode> above, System.Random rng)
        {
            var reached = new HashSet<int>();
            for (int i = 0; i < below.Count; i++)
            {
                float t = below.Count == 1 ? 0.5f : (float)i / (below.Count - 1);
                int j = (int)System.Math.Round(t * (above.Count - 1));
                Link(below[i], above[j], reached);
                // Branch to the right neighbour now and then, for a choice of route.
                if (j + 1 < above.Count && rng.NextDouble() < 0.45 && (i + 1 >= below.Count || NextTarget(i + 1, below.Count, above.Count) > j))
                    Link(below[i], above[j + 1], reached);
            }
            foreach (var node in above)
            {
                if (reached.Contains(node.id)) continue;
                var nearest = below.OrderBy(b => System.Math.Abs(Relative(b.order, below.Count) - Relative(node.order, above.Count))).First();
                Link(nearest, node, reached);
            }
        }

        static int NextTarget(int i, int belowCount, int aboveCount)
        {
            float t = belowCount == 1 ? 0.5f : (float)i / (belowCount - 1);
            return (int)System.Math.Round(t * (aboveCount - 1));
        }

        static float Relative(int order, int count) => count == 1 ? 0.5f : (float)order / (count - 1);

        static void Link(RunMapNode from, RunMapNode to, HashSet<int> reached)
        {
            if (!from.next.Contains(to.id)) from.next.Add(to.id);
            reached.Add(to.id);
        }

        /// <summary>
        /// Normal enemies are listed easiest first; the first floor draws from the easiest
        /// MapData.openingEnemyPool of them, later floors from more of the list. An enemy already
        /// on the floor (met) is passed over while another is in reach.
        /// </summary>
        static EncounterData PickEncounter(MapData data, MapNodeType type, int floor, int floors, System.Random rng,
            List<EncounterData> met)
        {
            List<EncounterData> pool;
            if (type == MapNodeType.Enemy) pool = data.normalEncounters;
            else if (type == MapNodeType.Elite) pool = data.eliteEncounters;
            else return null;
            if (pool == null || pool.Count == 0) return null;
            int reach = pool.Count;
            if (type == MapNodeType.Enemy)
            {
                int opening = System.Math.Max(1, data.openingEnemyPool);
                reach = System.Math.Min(pool.Count, opening + floor * pool.Count / System.Math.Max(1, floors - 1));
            }
            var fresh = pool.Take(reach).Where(e => !met.Contains(e)).ToList();
            return fresh.Count > 0 ? fresh[rng.Next(fresh.Count)] : pool[rng.Next(reach)];
        }

        /// <summary>
        /// Whether every node can be reached from the first floor and every node leads on to
        /// the boss. A generated map must always pass; used by the map audit.
        /// </summary>
        public bool IsSound()
        {
            int top = FloorCount - 1;
            var reached = new HashSet<int>(Floor(0).Select(n => n.id));
            for (int f = 0; f < top; f++)
                foreach (var node in Floor(f))
                {
                    if (!reached.Contains(node.id) || node.next.Count == 0) return false;
                    foreach (int id in node.next)
                    {
                        if (Get(id) == null || Get(id).floor != f + 1) return false;
                        reached.Add(id);
                    }
                }
            return Floor(top).Count() == 1 && Floor(top).All(n => n.type == MapNodeType.Boss && reached.Contains(n.id));
        }
    }
}
