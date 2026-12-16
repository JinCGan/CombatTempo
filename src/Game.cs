using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace CombatTempo
{
    // Only the Steam x64 executable against which the timing and party fields were checked.
    internal sealed class Game : IDisposable
    {
        internal const string Fingerprint = "1AEE02C91C599B7F92307209A6EAB2C19A4A71EF64A50F0DA6FA7178ADA807BA";
        const long App = 0x12D9820, Client = 0x134E828, Server = 0x134E848;
        const long Party = 0x134E8F8, Levels = 0x134E918;
        const long AppType = 0x1067388, WorkerType = 0x1068FE0, CharacterType = 0x106D4C0;
        const int RunningClient = 18, RunningServer = 13;

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadProcessMemory(SafeProcessHandle h, IntPtr address, out long value, IntPtr length, out IntPtr read);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteProcessMemory(SafeProcessHandle h, IntPtr address, ref long value, IntPtr length, out IntPtr written);
        [DllImport("kernel32.dll")]
        static extern bool QueryPerformanceFrequency(out long hz);
        [DllImport("kernel32.dll")]
        static extern uint WaitForSingleObject(SafeProcessHandle h, uint timeout);

        readonly SafeProcessHandle handle;
        readonly long image, app, worker, hz;
        readonly ClockPair clocks;
        public readonly int Pid;

        public static bool Supported(string path)
        {
            if (!string.Equals(Path.GetFileName(path), "EoCApp.exe", StringComparison.OrdinalIgnoreCase)) return false;
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            using (var sha = SHA256.Create()) {
                return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "") == Fingerprint;
            }
        }

        public static Game Find()
        {
            var ps = Process.GetProcessesByName("EoCApp");
            try {
                if (ps.Length == 0) return null;
                if (ps.Length != 1) throw new InvalidOperationException("检测到多个游戏进程，请只保留一个。");
                return new Game(ps[0]);
            } finally { foreach (var p in ps) p.Dispose(); }
        }

        Game(Process p)
        {
            Pid = p.Id;
            var module = p.MainModule;
            if (!Supported(module.FileName)) throw new InvalidOperationException("游戏文件不匹配。仅支持一代增强版 Steam 2.0.119.430。");
            image = module.BaseAddress.ToInt64();
            if (p.HasExited) throw new IOException("游戏已退出。");
            // Synchronize, query, read/write and operate on VM data. Never execute or allocate game code.
            handle = OpenProcess(0x100000 | 0x1000 | 0x10 | 0x20 | 0x08, false, Pid);
            if (handle.IsInvalid) throw new Win32Exception();
            try {
                if (p.HasExited || !QueryPerformanceFrequency(out hz) || hz < 1000 || hz > 100000000000L)
                    throw new IOException("等待游戏初始化计时器。");
                app = Ptr(image + App);
                worker = Ptr(app + 0x208);
                if (!SameObjects()) throw new IOException("正在等待游戏的两处计时器。");
                clocks = new ClockPair(hz, ReadClock, WriteClock);
            } catch { handle.Dispose(); throw; }
        }

        public bool Alive { get { return !handle.IsClosed && WaitForSingleObject(handle, 0) == 0x102; } }

        long Read(long address, int size = 8)
        {
            long v;
            IntPtr n;
            if (address < 0x10000 || !ReadProcessMemory(handle, (IntPtr)address, out v, (IntPtr)size, out n)
                || n.ToInt64() != size) throw new IOException("等待游戏状态稳定。");
            return v;
        }
        long Ptr(long address)
        {
            long p = Read(address);
            if (p < 65536 || p > 0x7ffffffff000L || (p & 7) != 0) throw new IOException("等待游戏对象就绪。");
            return p;
        }
        int I32(long a) { return unchecked((int)Read(a, 4)); }
        byte U8(long a) { return (byte)Read(a, 1); }

        bool SameObjects()
        {
            return Ptr(image + App) == app && Ptr(app) == image + AppType
                && Ptr(app + 0x208) == worker && Ptr(worker) == image + WorkerType;
        }
        // The game divides its last frame's counter delta by these two local copies.
        // No change to the Windows clock, executable, session rules or character data.
        long Clock(bool simulation) { return simulation ? worker + 0x58 : app + 0xB0; }
        long ReadClock(bool simulation) { return Read(Clock(simulation)); }
        void WriteClock(bool simulation, long value)
        {
            IntPtr written;
            if (!SameObjects() || !WriteProcessMemory(handle, (IntPtr)Clock(simulation), ref value, (IntPtr)8, out written)
                || written.ToInt64() != 8) throw new IOException("游戏计时器写入失败。");
        }

        public Encounter Observe()
        {
            long client = Ptr(image + Client);
            long clientState = Ptr(client + 0x48);
            if (I32(clientState + 8) != RunningClient) return default(Encounter);
            long server = Ptr(image + Server);
            bool host = I32(Ptr(server + 0x88) + 8) == RunningServer;
            long party = Ptr(image + Party);
            int count = I32(party + 0x184);
            if (count <= 0 || count > 16) return default(Encounter);
            long list = Ptr(party + 0x178);
            var ids = new byte[count];
            Marker signal=Marker.Missing;
            int marked=0;
            for (int i = 0; i < count; ++i) {
                long character = Ptr(list + i * 8);
                if (Read(character) != image + CharacterType) return default(Encounter);
                ids[i] = U8(character + 0x179);
                try {
                    long manager=Read(character+0x158);
                    var skill=Coop.ReadSkills(manager,Read);
                    if (manager!=Read(character+0x158) || character!=Read(list+i*8)) return default(Encounter);
                    if (skill!=Marker.Missing) ++marked;
                    signal=Coop.Merge(signal,skill);
                } catch (IOException) { signal=Marker.Changing; }
            }
            ushort team = 0;
            bool found = ids[0] != 0 && ActiveBattle(ids[0], out team);
            if (I32(clientState + 8) != RunningClient || Ptr(party + 0x178) != list || I32(party + 0x184) != count)
                return default(Encounter);
            Encounter state=Encounter.Classify(ids, host, found, team);
            state.Signal=signal;
            state.Marked=marked;
            return state;
        }

        bool ActiveBattle(byte id, out ushort team)
        {
            team = 0;
            long level = Ptr(Ptr(image + Levels) + 8);
            long turns = Ptr(level + 0xC0);
            int buckets = I32(turns + 0x18);
            if (buckets <= 0 || buckets > 4096) return false;
            ulong key = unchecked((ulong)(sbyte)id);
            long node = Read(Ptr(turns + 0x20) + (long)(key % (ulong)buckets) * 8);
            for (int k = 0; k < 32 && node >= 65536; ++k) {
                if (U8(node + 8) == id) {
                    team = (ushort)Read(node + 0x4A, 2);
                    return true;
                }
                node = Read(node);
            }
            return false;
        }

        public void Apply(Encounter state, Rate speed)
        {
            if (!SameObjects()) throw new IOException("游戏初始化已变化。");
            Rate actual = Tempo.Choose(state, speed == Coop.Requested(state.Signal), speed);
            clocks.Set(actual, state.Host);
        }
        internal double Elapsed(bool simulation)
        {
            return BitConverter.Int64BitsToDouble(Read(simulation ? worker + 0x78 : app + 0xD0));
        }
        public void Reset()
        {
            if (Alive) clocks.Restore();
        }
        public void Dispose()
        {
            try { Reset(); }
            finally { handle.Dispose(); }
        }
    }
}
