using System;
using System.IO;
using System.Text;

namespace CombatTempo
{
    internal enum Marker : byte { Missing, Normal, Half, Double, Changing }

    // The game owns replication. No second socket, peer identifier or relay is needed.
    internal static class Coop
    {
        const string Prefix = "Shout_CT20_";
        static readonly long FirstWord = BitConverter.ToInt64(Encoding.ASCII.GetBytes(Prefix),0);
        static readonly string[] Names = { Prefix+"Normal", Prefix+"Half", Prefix+"Double" };

        public static Rate Requested(Marker marker)
        {
            return marker == Marker.Half ? Rate.OneHalf : marker == Marker.Double ? Rate.Double : Rate.Normal;
        }

        public static Marker Merge(Marker left, Marker right)
        {
            if (left == Marker.Missing) return right;
            if (right == Marker.Missing || left == right) return left;
            return Marker.Changing;
        }

        // Read only the bound skill map. Stop if it changes while being traversed.
        public static Marker ReadSkills(long manager, Func<long,int,long> read)
        {
            if (manager==0) return Marker.Missing;
            int slots = (int)read(manager+16,4);
            long table = read(manager+24,8);
            int count = (int)read(manager+32,4);
            if (count==0) return Marker.Missing;
            if (slots<=0 || slots>4096 || count<0 || count>1024 || table<65536) return Marker.Changing;
            int seen=0;
            Marker result=Marker.Missing;
            for (int i=0; i<slots; i++) {
                long node=read(table+8*i,8);
                while (node!=0) {
                    if (node<65536 || ++seen>count) return Marker.Changing;
                    long key=read(node+8,8);
                    if (key>=65536 && read(key,8)==FirstWord) {
                        Marker m=Match(key,read);
                        if (m!=Marker.Missing) {
                            long skill=read(node+16,8);
                            if (skill<65536 || read(skill+32,8)!=key) return Marker.Changing;
                            result=Merge(result,m);
                        }
                    }
                    node=read(node,8);
                }
            }
            return seen==count && read(manager+24,8)==table && (int)read(manager+32,4)==count
                && (int)read(manager+16,4)==slots ? result : Marker.Changing;
        }

        static Marker Match(long key, Func<long,int,long> read)
        {
            for (int i=0; i<Names.Length; ++i) {
                string expected=Names[i];
                int j=8;
                while (j<expected.Length && (byte)read(key+j,1)==expected[j]) ++j;
                if (j==expected.Length && (byte)read(key+j,1)==0) return (Marker)(i+1);
            }
            return Marker.Missing;
        }
    }
}
