using System;
using System.Collections.Generic;
using HakoOnna.Art;

namespace HakoOnna.Multiplayer
{
    // Where she starts a match (the user, 2026-11-26; Docs/HakoOnna_UI_Proposal.md 8.4): a random room upstairs that has
    // containers, then a random container in it. Upstairs is the HouseGraph rooms on floor 1, not a list of names.
    // Locked containers count (V1.4 3.1); one she may not hide in now (someone searching it) does not. With nowhere
    // upstairs to go, anywhere in the house. Only the server and her own client ever know which.
    internal static class HiderStarts
    {
        internal const int Upstairs = 1;

        // `roll(n)`: a random whole number from 0 to n - 1.
        internal static int Pick(HouseGraph graph, Func<int, bool> canHide, Func<int, int> roll)
        {
            var rooms = new List<int>();
            for (int room = 0; room < graph.rooms.Length; room++)
                if (graph.rooms[room].floor == Upstairs && Boxes(graph, room, canHide).Count > 0)
                    rooms.Add(room);
            if (rooms.Count > 0)
            {
                var boxes = Boxes(graph, rooms[roll(rooms.Count)], canHide);
                return boxes[roll(boxes.Count)];
            }
            var anywhere = new List<int>();
            for (int box = 0; box < graph.containers.Length; box++)
                if (canHide(box)) anywhere.Add(box);
            return anywhere.Count > 0 ? anywhere[roll(anywhere.Count)] : roll(graph.containers.Length);
        }

        private static List<int> Boxes(HouseGraph graph, int room, Func<int, bool> canHide)
        {
            var boxes = new List<int>();
            for (int box = 0; box < graph.containers.Length; box++)
                if (graph.RoomOf(box) == room && canHide(box)) boxes.Add(box);
            return boxes;
        }
    }
}
