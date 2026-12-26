namespace Aura;

// Tarjan strongly connected components in sink-first order.
internal static class EffectComponents
{
    internal static List<List<Effect>> Find(Effect[] nodes, Func<Effect,Effect,bool> edge)
    {
        var assigned = new HashSet<Effect>();
        var index = new Dictionary<Effect,int>();
        var low = new Dictionary<Effect,int>();
        var stack = new Stack<Effect>();
        var groups = new List<List<Effect>>();
        void Visit(Effect v)
        {
            index[v] = low[v] = index.Count;
            stack.Push(v);
            foreach (var w in nodes)
            {
                if (!edge(v, w)) continue;
                if (!index.ContainsKey(w))
                {
                    Visit(w);
                    low[v] = Math.Min(low[v], low[w]);
                }
                else if (!assigned.Contains(w)) low[v] = Math.Min(low[v], index[w]);
            }
            if (low[v] != index[v]) return;
            var group = new List<Effect>();
            Effect member;
            do
            {
                member = stack.Pop();
                assigned.Add(member);
                group.Add(member);
            } while (member != v);
            groups.Add(group);
        }
        foreach (var node in nodes) if (!index.ContainsKey(node)) Visit(node);
        return groups;
    }
}
