using System;
using System.Threading;

namespace CombatTempo
{
    // Optional observer, separate from the release. Do not launch alongside
    // any controller. This program never requests a speed change.
    static class Live
    {
        static void Main()
        {
            using (var game=Game.Find()) {
                if (game==null) throw new Exception("Game not running");
                for (int i=0;i<120 && game.Alive;++i) {
                    var e=game.Observe();
                    Console.WriteLine("{0} {1} {2}/{3} {4}",e.Phase,e.Id,e.Marked,e.PartySize,e.Signal);
                    Thread.Sleep(250);
                }
            }
        }
    }
}
