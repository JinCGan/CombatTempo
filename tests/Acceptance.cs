using System;
using System.IO;

namespace CombatTempo
{
    static class Acceptance
    {
        const Rate Off = Rate.Normal, Half = Rate.OneHalf, Fast = Rate.Double;
        static int count;
        static void Check(bool condition, string label)
        {
            if (!condition) throw new Exception("FAILED " + label);
            Console.WriteLine("OK  " + label);
            ++count;
        }

        static Encounter Battle(bool host, byte id = 9, ushort team = 2)
        {
            return Encounter.Classify(new byte[]{ id, id }, host, true, team);
        }

        static void CheckClocks()
        {
            const long hz = 10000000;
            long local = hz, server = hz;
            int writes = 0;
            bool fail = false;
            var c = new ClockPair(hz, world => world ? server : local,
                (world, value) => {
                    if (fail && world) throw new IOException();
                    writes++;
                    if (world) server = value; else local = value;
                });
            c.Set(Off,true);
            Check(writes==0, "disabled makes no writes");
            c.Set(Fast,true);
            Check(local==5000000 && server==5000000, "host advances both clocks");
            c.Set(Fast,true);
            Check(writes==2, "no per-frame rewrites");
            c.Set(Half,true);
            Check(local==6666667 && server==6666667, "1.5x rounding");
            c.Set(Fast,false);
            Check(local==5000000 && server==hz, "leaving host role restores server");
            c.Restore();
            int n = writes;
            c.Set(Half,false);
            Check(local==6666667 && writes==n+1 && server==hz, "guest only advances local rendering");
            c.Restore(); c.Restore();
            Check(local==hz && server==hz && writes==n+2, "exit and repeated restore");
            fail = true;
            bool blocked = false;
            try { c.Set(Fast,true); } catch (IOException) { blocked = true; }
            Check(blocked && local==hz && server==hz, "second write failure rolls back first");
            fail = false;
            c.Set(Fast,true);
            server = 8444400;
            blocked = false;
            try { c.Set(Half,true); } catch (IOException) { blocked = true; }
            Check(blocked && local==hz && server==8444400, "preserve another tool's change");
            blocked = false;
            try { new ClockPair(hz, world=>world?server:local,(world,value)=>{throw new Exception();}); }
            catch (IOException) { blocked = true; }
            Check(blocked, "reject unexpected initial frequency");
        }

        static void CheckStates()
        {
            Check(!default(Encounter).Ready && !Encounter.Classify(new byte[0],true,true,0).Ready, "menu and empty party");
            Check(Encounter.Classify(new byte[]{0,0},true,true,0).Phase==Phase.Exploring, "exploration");
            Check(!Encounter.Classify(new byte[]{1,1},true,false,0).Ready, "stale combat id");
            Check(Encounter.Classify(new byte[]{0,1},true,true,0).Phase==Phase.Split, "one player exploring");
            Check(Encounter.Classify(new byte[]{2,1},true,true,0).Phase==Phase.Split, "different combats");
            Check(Tempo.Choose(Battle(true),false,Fast)==Off, "master switch off");
            Check(Tempo.Choose(Battle(true,9,258),true,Fast)==Fast &&
                  Tempo.Choose(Battle(true,9,263),true,Fast)==Fast, "independent of active team");
            Check(Tempo.Choose(Battle(false),true,(Rate)9)==Off, "invalid multiplier");
            Check(Tempo.Choose(Battle(true,0),true,Fast)==Off, "leaving battle");
            Check(Tempo.Choose(Encounter.Classify(new byte[17],true,true,0),true,Fast)==Off, "invalid party length");
        }

        static void CheckBuild()
        {
            Check(!Game.Supported("CombatTempo.exe"), "ignore unrelated filename");
            var fixture = Directory.CreateDirectory(Path.Combine("build", Guid.NewGuid().ToString("N")));
            string path = Path.Combine(fixture.FullName, "EoCApp.exe");
            try {
                File.WriteAllText(path, "invalid game fixture");
                Check(!Game.Supported(path), "reject same filename with unsupported SHA-256");
            } finally {
                File.Delete(path);
                fixture.Delete();
            }
        }

        static void Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--replay") {
                PairedClocks.Replay();
                return;
            }
            CheckBuild();
            CheckStates();
            CheckClocks();
            PairedClocks.Run(Check);
            Console.WriteLine("PASS {0} checks",count);
        }
    }
}
