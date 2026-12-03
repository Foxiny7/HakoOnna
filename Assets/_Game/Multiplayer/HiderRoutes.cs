using HakoOnna.Art;

namespace HakoOnna.Multiplayer
{
    internal static class HiderRoutes
    {
        internal static int TransferKind(this HouseGraph graph, int from, int to)
        {
            int a = graph.RoomOf(from), b = graph.RoomOf(to);
            if (a == b) return 0;
            graph.TryGetLink(a, b, out var kind);
            return 1 + (int)kind;
        }
    }
}
