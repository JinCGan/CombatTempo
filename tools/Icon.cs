using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// Original dial and double-chevron mark, supplied in standard Windows icon sizes.
static class IconBuilder
{
    static byte[] Draw(int side)
    {
        using (var b = new Bitmap(side,side))
        using (var g = Graphics.FromImage(b))
        using (var dial = new SolidBrush(Color.FromArgb(21,27,36)))
        using (var gold = new Pen(Color.FromArgb(244,196,114), 5))
        using (var mint = new Pen(Color.FromArgb(126,224,190), 5.5f))
        using (var s = new MemoryStream()) {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(side/64f,side/64f);
            g.FillEllipse(dial,1,1,62,62);
            gold.StartCap = gold.EndCap = LineCap.Round;
            g.DrawArc(gold,6,6,52,52,30,300);
            mint.StartCap = mint.EndCap = LineCap.Round;
            mint.LineJoin = LineJoin.Round;
            foreach (var x in new [] {21,34}) g.DrawLines(mint,new []{
                new Point(x,22),new Point(x+10,32),new Point(x,42)
            });
            b.Save(s, ImageFormat.Png);
            return s.ToArray();
        }
    }
    public static void Main()
    {
        var sizes = new [] {16,24,32,48,64,128,256};
        using (var file = new BinaryWriter(File.Create("build/CombatTempo.ico"))) {
            file.Write((short)0);
            file.Write((short)1);
            file.Write((short)sizes.Length);
            int offset = 6 + sizes.Length*16;
            var frames = Array.ConvertAll(sizes,Draw);
            for(int j=0; j<sizes.Length; j++){
                file.Write((byte)sizes[j]); file.Write((byte)sizes[j]);
                file.Write((short)0); file.Write((short)1); file.Write((short)32);
                file.Write(frames[j].Length); file.Write(offset);
                offset += frames[j].Length;
            }
            foreach (var data in frames) file.Write(data);
        }
    }
}
