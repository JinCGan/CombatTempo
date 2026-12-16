using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Reflection;

[assembly: AssemblyTitle("CombatTempo 2 战斗倍速")]
[assembly: AssemblyProduct("CombatTempo 2")]
[assembly: AssemblyVersion("2.0.0.0")]

namespace CombatTempo
{
    internal static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--clock") {
                try { return Engine.Run(); } catch { return 5; }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var mutex = new Mutex(true, @"Local\CombatTempo.Form.1", out bool first)) {
                if (!first) {
                    MessageBox.Show("已有战斗倍速控制器，请先关闭旧窗口。", "CombatTempo");
                    return 0;
                }
                try {
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                    using (var link = new Link())
                    using (var form = new PanelWindow(link)) Application.Run(form);
                } catch (Exception err) {
                    MessageBox.Show("控制器停止运行，请重新启动。\n" + err.Message,"CombatTempo");
                    return 1;
                }
            }
            return 0;
        }
    }

    internal sealed class PanelWindow : Form
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr w, int id, uint mods, uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr w, int id);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w, out uint pid);

        static readonly Color Ink = Color.FromArgb(21,27,36), Panel = Color.FromArgb(33,42,55);
        static readonly Color Pale = Color.FromArgb(240,240,232), Muted = Color.FromArgb(174,186,202);
        static readonly Color Gold = Color.FromArgb(244,196,114), Teal = Color.FromArgb(126,224,190);
        readonly Link link;
        readonly System.Windows.Forms.Timer pulse = new System.Windows.Forms.Timer { Interval = 80 };
        readonly HotkeyNotice notice = new HotkeyNotice();
        readonly Label status, actual, note, team, target, hotkey;
        readonly Button pause;
        bool enabledHere=true, watching, registered;

        Label Caption(string text, int x, int y, int w, int h, float size, Color color, bool bold=false, bool card=false)
        {
            var label=new Label {
                Text=text, Bounds=new Rectangle(x,y,w,h), ForeColor=color,
                TextAlign=ContentAlignment.MiddleLeft, BackColor=card ? Panel : Ink,
                Font=new Font("Microsoft YaHei UI",size,bold ? FontStyle.Bold : FontStyle.Regular),
                UseMnemonic=false
            };
            Controls.Add(label);
            return label;
        }

        public PanelWindow(Link connection)
        {
            link=connection;
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Text="CombatTempo 2";
            ClientSize=new Size(510,370);
            FormBorderStyle=FormBorderStyle.FixedSingle;
            MaximizeBox=false;
            StartPosition=FormStartPosition.CenterScreen;
            BackColor=Ink;
            ForeColor=Pale;
            Font=new Font("Microsoft YaHei UI",9);
            DoubleBuffered=true;
            Caption("战斗倍速",24,16,212,40,19,Pale,true);
            Caption("神界：原罪 增强版     /     COMBAT TEMPO  2.0",25,56,408,22,9,Muted);
            Caption("技能同步",397,22,90,30,11,Gold,true).TextAlign=ContentAlignment.MiddleRight;
            status=Caption("",42,103,311,36,13,Teal,true,true);
            note=Caption("",42,141,313,49,9,Muted,false,true);
            actual=Caption("1×",354,101,111,62,23,Pale,true,true);
            actual.TextAlign=ContentAlignment.MiddleRight;
            Caption("本机实际倍率",348,160,117,22,9,Muted,false,true).TextAlign=ContentAlignment.MiddleRight;
            team=Caption("",25,206,310,27,10,Pale,true);
            target=Caption("",333,206,151,27,10,Gold,true);
            target.TextAlign=ContentAlignment.MiddleRight;
            Caption("在游戏中使用「战斗倍速」技能     1×    →    1.5×    →    2×    →    1×",25,236,466,27,9,Muted);
            pause=new Button {
                Bounds=new Rectangle(24,280,210,50), FlatStyle=FlatStyle.Flat,
                Font=new Font("Microsoft YaHei UI",11,FontStyle.Bold), Cursor=Cursors.Hand
            };
            pause.FlatAppearance.BorderSize=0;
            pause.Click+=(s,e)=>Toggle();
            Controls.Add(pause);
            hotkey=Caption("",255,282,236,44,9,Pale);
            Caption("本机暂停不会通知伙伴。全队关闭请在游戏中切回 1×。",25,338,464,22,9,Muted);
            Shown+=(s,e)=>{ UpdateState(); pulse.Start(); };
            pulse.Tick+=(s,e)=>UpdateState();
            FormClosed+=(s,e)=>{ pulse.Stop(); pulse.Dispose(); Watch(false); notice.Dispose(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var fill=new SolidBrush(Panel)) e.Graphics.FillRectangle(fill,24,92,460,106);
        }

        void Watch(bool on)
        {
            if (watching==on) return;
            watching=on;
            if (on) registered=RegisterHotKey(Handle,1,0x4002,(uint)Keys.F10);
            else { if (registered) UnregisterHotKey(Handle,1); registered=false; }
        }

        bool FocusedHere(IntPtr active)
        {
            GetWindowThreadProcessId(active,out uint pid);
            return active==Handle || (link.Pid!=0 && pid==link.Pid);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg==0x0312 && registered && m.WParam.ToInt32()==1) {
                var active=GetForegroundWindow();
                if (FocusedHere(active)) {
                    Toggle();
                    if (active!=Handle)
                        notice.Flash(active,enabledHere ? "本机已恢复跟随技能" : "本机暂停   ·   1×",enabledHere);
                }
                return;
            }
            base.WndProc(ref m);
        }

        void Toggle() { enabledHere=!enabledHere; UpdateState(); }

        void UpdateState()
        {
            link.Poll();
            var active=GetForegroundWindow();
            Watch(FocusedHere(active));
            if (notice.Visible && (!watching || active==Handle)) notice.Hide();
            Encounter e=link.Battle;
            Rate choice=Coop.Requested(e.Signal);
            link.Request(Tempo.Choose(e, enabledHere, choice));
            bool found=e.Signal!=Marker.Missing && e.Signal!=Marker.Changing;
            bool fast=link.Applied!=Rate.Normal;
            actual.Text=Tempo.Label(link.Applied);
            actual.ForeColor=fast ? Teal : Pale;
            status.ForeColor=fast ? Teal : Gold;
            team.Text=e.PartySize==0 ? "等待队伍" : (e.Host ? "单人或房主" : "客机")+
                "   ·   "+e.PartySize+" 人   ·   "+e.Marked+" 人有技能";
            target.Text=found ? "技能  "+Tempo.Label(choice) : "技能  —";
            if (link.Notice!="") {
                status.Text="暂未接入"; note.Text=link.Notice;
            } else if (link.Pid==0) {
                status.Text="等待游戏启动"; note.Text="正常启动游戏，在附加组件中启用 CombatTempo 2。";
            } else if (e.Phase==Phase.Waiting) {
                status.Text="等待进入游戏"; note.Text="菜单、角色创建和读档期间保持原速。";
            } else if (!enabledHere) {
                status.Text="本机已暂停"; note.Text="其他玩家不受影响。恢复后将跟随游戏内技能。";
            } else if (e.Signal==Marker.Changing) {
                status.Text="等待技能状态一致"; note.Text="角色状态暂时不一致，保持原速。";
            } else if (!found) {
                status.Text="未检测到倍速技能"; note.Text="检查是否启用了 2.0 模组。旧档可能没有技能，请用新局验证。";
            } else if (e.Phase==Phase.Split) {
                status.Text="等待全队参战"; note.Text="检测到队伍分散，暂时保持原速。";
            } else if (choice==Rate.Normal) {
                status.Text="技能已就绪   ·   原速"; note.Text="任一主角使用「战斗倍速」技能即可切换队伍倍率。";
            } else if (!e.Ready) {
                status.Text="探索中   ·   等待开战"; note.Text="全队进入同一场战斗后自动加速，脱战恢复原速。";
            } else {
                status.Text=fast ? "战斗中   ·   加速生效" : "战斗中   ·   正在切换";
                note.Text="战斗 #"+e.Id+"    敌我回合共用倍率。再次施放技能切档。";
            }
            Text="CombatTempo 2  ·  "+actual.Text+"  "+status.Text;
            pause.Text=enabledHere ? "暂停本机倍速" : "恢复跟随技能";
            pause.BackColor=enabledHere ? Teal : Gold;
            pause.ForeColor=Ink;
            hotkey.Text=watching && !registered ? "快捷键被占用，请点击左侧按钮。" : "Ctrl + F10   暂停或恢复本机";
        }
    }
}
