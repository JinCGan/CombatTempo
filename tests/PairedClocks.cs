using System;
using System.Collections.Generic;
using System.Text;

namespace CombatTempo
{
    // Input comes from an isolated simulated skill list, or from a recorded
    // session on one host. No Steam transport or other computer is assumed.
    internal static class PairedClocks
    {
        const long BaseHz=10000000, Manager=0x12000, Table=0x21000, First=0x30000;

        sealed class SkillList
        {
            readonly Dictionary<long,byte> data=new Dictionary<long,byte>();
            public void Put(long addr, long value)
            {
                foreach (byte b in BitConverter.GetBytes(value)) data[addr++]=b;
            }
            long Read(long addr, int bytes)
            {
                long v=0;
                for (int i=0; i<bytes; ++i)
                    if (data.TryGetValue(addr+i,out byte x)) v|=(long)x << (8*i);
                return v;
            }
            public SkillList(params string[] keys)
            {
                Put(Manager+16,37);
                Put(Manager+24,Table);
                Put(Manager+32,keys.Length);
                if (keys.Length>0) Put(Table+8*21, First);
                for (int i=0; i<keys.Length; ++i) {
                    long node=First+0x100*i, name=node+0x40, skill=node+0x80;
                    if (i+1<keys.Length) Put(node,node+0x100);
                    Put(node+8,name);
                    Put(node+16,skill);
                    Put(skill+32,name);
                    foreach (byte c in Encoding.ASCII.GetBytes(keys[i]+"\0")) data[name++]=c;
                }
            }
            public Marker Get() { return Coop.ReadSkills(Manager,Read); }
        }

        sealed class Side
        {
            public long Local=BaseHz, World=BaseHz;
            readonly bool host;
            readonly ClockPair clocks;
            public Side(bool server)
            {
                host=server;
                clocks=new ClockPair(BaseHz,s=>s ? World : Local,
                    (s,hz)=>{ if (s) World=hz; else Local=hz; });
            }

            public void Step(byte a, byte b, Marker signal, bool enabled=true)
            {
                var e=Encounter.Classify(new[]{a,b},host,true,0);
                e.Signal=signal;
                clocks.Set(Tempo.Choose(e,enabled,Coop.Requested(e.Signal)),host);
            }
        }

        public static void Run(Action<bool,string> check)
        {
            const string normal="Shout_CT20_Normal", half="Shout_CT20_Half", fast="Shout_CT20_Double";
            check(Coop.ReadSkills(0,(a,n)=>0)==Marker.Missing,"unavailable skill list");
            check(new SkillList().Get()==Marker.Missing,"empty skill list");
            check(new SkillList("Shout_Fleetfoot").Get()==Marker.Missing,"other mod not recognized");
            check(new SkillList(normal).Get()==Marker.Normal,"normal marker");
            check(new SkillList("Shout_Other",half).Get()==Marker.Half,"skill in linked list");
            check(new SkillList(fast).Get()==Marker.Double,"double marker");
            check(new SkillList(fast+"_Extra").Get()==Marker.Missing,"no prefix match");
            check(new SkillList("Shout_CT20_Doubl").Get()==Marker.Missing,"truncated key");
            check(new SkillList(half,fast).Get()==Marker.Changing,"transient duplicate states");
            var bad=new SkillList(fast);
            bad.Put(First+0x80+32,0);
            check(bad.Get()==Marker.Changing,"skill and map key disagree");
            bad=new SkillList(fast);
            bad.Put(First,First);
            check(bad.Get()==Marker.Changing,"bounded list cycle");
            bad=new SkillList(fast);
            bad.Put(Manager+16,4097);
            check(bad.Get()==Marker.Changing,"unsupported bucket count");
            bad=new SkillList(fast);
            bad.Put(Manager+32,1025);
            check(bad.Get()==Marker.Changing,"unsupported skill count");
            bad=new SkillList(fast);
            bad.Put(Manager+32,2);
            check(bad.Get()==Marker.Changing,"incomplete skill table");
            check(Coop.Merge(Marker.Missing,Marker.Double)==Marker.Double,
                "unmarked companion does not hide marked protagonist");
            check(Coop.Merge(Marker.Double,Marker.Half)==Marker.Changing,"disagreement");
            check(Coop.Requested(Marker.Changing)==Rate.Normal &&
                  Coop.Requested(Marker.Missing)==Rate.Normal,"ambiguous state falls back");
            check(Coop.Requested((Marker)77)==Rate.Normal,"unknown signal ignored");
            var h=new Side(true);
            var g=new Side(false);
            h.Step(0,0,Marker.Double); g.Step(0,0,Marker.Double);
            check(h.Local==BaseHz && g.Local==BaseHz && h.World==BaseHz,"exploration unchanged");
            h.Step(1,1,Marker.Double); g.Step(1,1,Marker.Normal);
            check(g.Local==BaseHz && h.World==5000000,"late guest stays at 1x until its own signal");
            g.Step(1,1,Marker.Double);
            check(h.Local==5000000 && g.Local==h.Local && g.World==BaseHz,"guest follows locally only");
            g.Step(1,1,Coop.Merge(Marker.Half,Marker.Double));
            check(g.Local==BaseHz && g.World==BaseHz,"temporary mismatch restores guest");
            h.Step(1,1,Marker.Half); g.Step(1,1,Marker.Half);
            check(h.Local==6666667 && h.World==6666667 && g.Local==6666667 && g.World==BaseHz,"1.5x on both sides");
            g.Step(1,1,Marker.Half,false);
            check(h.World==6666667 && g.Local==BaseHz,"local pause has no peer acknowledgement");
            g.Step(1,1,Marker.Half);
            check(g.Local==h.World,"local resume");
            h.Step(1,0,Marker.Double);
            check(h.World==BaseHz && h.Local==BaseHz,"split party");
            h.Step(2,2,Marker.Double); h.Step(2,2,Marker.Missing);
            check(h.World==BaseHz && h.Local==BaseHz,"skill removed");
            h.Step(2,2,Marker.Double); h.Step(2,2,Marker.Normal);
            check(h.World==BaseHz && h.Local==BaseHz,"switch to 1x in combat");
            h.Step(3,3,Marker.Half); g.Step(3,3,Marker.Half);
            h.Step(0,0,Marker.Half); g.Step(0,0,Marker.Half);
            check(h.Local==BaseHz && h.World==BaseHz && g.World==BaseHz && g.Local==BaseHz,"end combat");
        }

        public static void Replay()
        {
            var h=new Side(true);
            var g=new Side(false);
            string line;
            while ((line=Console.ReadLine())!=null) {
                var parts=line.Split(',');
                var m=Coop.Merge((Marker)Enum.Parse(typeof(Marker),parts[0]),
                    (Marker)Enum.Parse(typeof(Marker),parts[1]));
                byte a=byte.Parse(parts[2]),b=byte.Parse(parts[3]);
                h.Step(a,b,m,parts[4]=="1");
                g.Step(a,b,m);
                Console.WriteLine("{0},{1},{2},{3}",h.Local,h.World,g.Local,g.World);
            }
        }
    }
}
