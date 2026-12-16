using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CombatTempo
{
    // Own the game handle outside the form. Closing/killing the form closes its pipe.
    // A hung UI also stops sending heartbeats, so the next timeout restores normal speed.
    internal static class Engine
    {
        public static int Run()
        {
            if (!Console.IsInputRedirected || !Console.IsOutputRedirected) return 2;
            using (var mutex = new Mutex(true, @"Local\CombatTempo.Clock.1", out bool first)) {
                if (!first) return 3;
                using (var input = new StreamReader(Console.OpenStandardInput(), Encoding.ASCII))
                using (var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true }) {
                    Game game = null;
                    long retryAt = 0;
                    string note = "";
                    var timer = Stopwatch.StartNew();
                    try {
                        while (true) {
                            var line = Task.Run(() => input.ReadLine());
                            bool late = false;
                            while (!line.Wait(750)) {
                                if (game != null) game.Reset();
                                late = true;
                            }
                            string cmd = line.Result;
                            if (cmd == null || cmd == "exit") break;
                            if (!int.TryParse(cmd, out int code) || code < 0 || code > 0x1ff02) return 4;
                            try {
                                if (game != null && !game.Alive) {
                                    game.Dispose(); game = null; note = ""; retryAt = 0;
                                }
                                if (game == null && timer.ElapsedMilliseconds >= retryAt) {
                                    retryAt = timer.ElapsedMilliseconds + 1500;
                                    game = Game.Find();
                                    note = "";
                                }
                                if (game == null) { output.WriteLine("!" + note); continue; }
                                Encounter e = game.Observe();
                                Rate rate = !late && (code >> 8) == Key(e) ? (Rate)(code & 255) : Rate.Normal;
                                rate = Tempo.Choose(e, rate == Coop.Requested(e.Signal), rate);
                                game.Apply(e, rate);
                                output.WriteLine(string.Format(CultureInfo.InvariantCulture,
                                    "{0},{1},{2},{3},{4},{5},{6},{7},{8}", game.Pid, (int)e.Phase, e.Id, e.PartySize,
                                    e.Host ? 1 : 0, (int)rate, e.ActiveTeam, (int)e.Signal, e.Marked));
                            } catch (Exception err) {
                                note = err is IOException || err is InvalidOperationException ?
                                    err.Message : "暂时无法连接游戏，请在与游戏相同的用户权限下运行。";
                                if (game != null) {
                                    try { game.Dispose(); } catch { note = "计时器恢复失败，请重启游戏。"; }
                                    game = null;
                                }
                                retryAt = timer.ElapsedMilliseconds + 1600;
                                output.WriteLine("!" + note.Replace('\n',' ').Replace('\r',' '));
                            }
                        }
                    } finally { if (game != null) game.Dispose(); }
                }
            }
            return 0;
        }

        public static int Key(Encounter e) { return e.Id + (e.Host ? 256 : 0); }
    }

    internal sealed class Link : IDisposable
    {
        Process child;
        volatile string received;
        bool pending;
        long last;
        readonly Stopwatch timer = Stopwatch.StartNew();
        public Encounter Battle;
        public int Pid;
        public Rate Applied;
        public string Notice = "";

        public Link()
        {
            child = new Process {
                StartInfo = new ProcessStartInfo(System.Windows.Forms.Application.ExecutablePath, "--clock") {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true,
                    StandardOutputEncoding = Encoding.UTF8
                }
            };
            child.OutputDataReceived += (s,e) => { if (e.Data != null) received = e.Data; };
            child.Start();
            child.StandardInput.AutoFlush = true;
            child.BeginOutputReadLine();
        }

        void Idle(string notice)
        {
            Notice = notice;
            Pid = 0;
            Battle = default(Encounter);
            Applied = Rate.Normal;
        }

        public void Poll()
        {
            if (child.HasExited) { Idle("计时进程已停止，请重新打开控制器。"); return; }
            var reply = received;
            if (reply == null) {
                if (pending && timer.ElapsedMilliseconds - last > 900) Idle("正在等待计时器…");
                return;
            }
            received = null;
            pending = false;
            if (reply.StartsWith("!")) { Idle(reply.Substring(1)); return; }
            var f = reply.Split(',');
            if (f.Length != 9) { Idle("状态无效，已暂停。"); return; }
            Notice = "";
            Pid = int.Parse(f[0]);
            Battle = new Encounter { Phase = (Phase)int.Parse(f[1]), Id = byte.Parse(f[2]),
                PartySize = int.Parse(f[3]), Host = f[4] == "1", ActiveTeam = ushort.Parse(f[6]),
                Signal=(Marker)byte.Parse(f[7]), Marked=int.Parse(f[8]) };
            Applied = (Rate)int.Parse(f[5]);
        }

        public void Request(Rate desired)
        {
            if (pending || child.HasExited) return;
            pending = true;
            last = timer.ElapsedMilliseconds;
            child.StandardInput.WriteLine((Engine.Key(Battle) << 8) | (int)desired);
        }

        public void Dispose()
        {
            if (child == null) return;
            try { child.StandardInput.Close(); child.WaitForExit(1800); }
            finally { child.Dispose(); child = null; }
        }
    }
}
