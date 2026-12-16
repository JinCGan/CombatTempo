using System;

namespace CombatTempo
{
    internal enum Rate : byte { Normal = 0, OneHalf = 1, Double = 2 }
    internal enum Phase { Waiting, Exploring, Split, Battle }

    internal struct Encounter
    {
        public Phase Phase;
        public byte Id;
        public ushort ActiveTeam;
        public bool Host;
        public int PartySize;
        public Marker Signal;
        public int Marked;
        public bool Ready { get { return Phase == Phase.Battle && Id != 0; } }

        public static Encounter Classify(byte[] members, bool host, bool inTable, ushort active)
        {
            var e = new Encounter { Host = host, PartySize = members.Length };
            if (members.Length == 0 || members.Length > 16) return e;
            e.Phase = Phase.Exploring;
            foreach (byte id in members) {
                if (id != members[0]) { e.Phase = Phase.Split; return e; }
            }
            if (members[0] != 0 && inTable) {
                e.Id = members[0];
                e.Phase = Phase.Battle;
                e.ActiveTeam = active;
            }
            return e;
        }
    }

    internal static class Tempo
    {
        public static long Divisor(long ticks, Rate speed)
        {
            switch (speed) {
                case Rate.Normal: return ticks;
                case Rate.OneHalf: return (2 * ticks + 1) / 3;
                case Rate.Double: return (ticks + 1) / 2;
                default: throw new ArgumentOutOfRangeException("speed");
            }
        }

        public static string Label(Rate rate)
        {
            return rate == Rate.Double ? "2×" : rate == Rate.OneHalf ? "1.5×" : "1×";
        }

        public static Rate Choose(Encounter battle, bool enabled, Rate requested)
        {
            if (!battle.Ready || !enabled) return Rate.Normal;
            return requested == Rate.OneHalf || requested == Rate.Double ? requested : Rate.Normal;
        }
    }
}
