using System;
using System.IO;

namespace CombatTempo
{
    // All writes are compare-before-change. Never undo changes owned by another program.
    internal sealed class ClockPair
    {
        readonly long original;
        readonly Func<bool,long> get;
        readonly Action<bool,long> put;
        long local, server;

        public ClockPair(long frequency, Func<bool,long> read, Action<bool,long> write)
        {
            original = local = server = frequency;
            get = read;
            put = write;
            if (get(false) != original || get(true) != original)
                throw new IOException("检测到其他计时修改。请先关闭变速工具，并重新启动游戏。");
        }

        void Update(bool simulation, ref long owned, long next)
        {
            long before = get(simulation);
            if (before != owned && before != original)
                throw new IOException("计时器受到外部修改，已停止加速。");
            if (before == next) { owned = next; return; }
            put(simulation, next);
            owned = next;
            if (get(simulation) != next) throw new IOException("无法确认计时器状态。");
        }

        public void Set(Rate speed, bool host)
        {
            try {
                long target = Tempo.Divisor(original, speed);
                Update(false, ref local, target);
                if (host || server != original)
                    Update(true, ref server, host ? target : original);
            } catch {
                Restore();
                throw;
            }
        }

        void Revert(bool simulation, ref long owned)
        {
            if (owned == original) return;
            if (get(simulation) == owned) {
                put(simulation, original);
                if (get(simulation) != original) throw new IOException("计时恢复失败。请重启游戏。");
            }
            owned = original;
        }

        public void Restore()
        {
            try { Revert(true, ref server); }
            finally { Revert(false, ref local); }
        }
    }
}
