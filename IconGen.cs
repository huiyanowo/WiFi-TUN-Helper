using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

class IconGen {
    static byte[] Paint(int size, bool paused) {
        using (var b = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(b))
        using (var rounded = new GraphicsPath())
        using (var white = new Pen(Color.White, 10)) {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.ScaleTransform(size/128f,size/128f);
            rounded.AddArc(3,3,54,54,180,90);
            rounded.AddArc(71,3,54,54,270,90);
            rounded.AddArc(71,71,54,54,0,90);
            rounded.AddArc(3,71,54,54,90,90);
            rounded.CloseFigure();
            using(var fill = new LinearGradientBrush(new Rectangle(0,0,128,128),
                paused ? Color.FromArgb(117,130,151):Color.FromArgb(12,176,152),
                paused ? Color.FromArgb(60,73,94):Color.FromArgb(0,84,104), 60f))
                g.FillPath(fill,rounded);
            white.StartCap = white.EndCap = LineCap.Round;
            if(paused) {
                white.Width=16;
                g.DrawLine(white,46,40,46,88);
                g.DrawLine(white,82,40,82,88);
            } else {
                g.DrawArc(white,2,30,124,124,230,80);
                g.DrawArc(white,25,53,78,78,230,80);
                g.FillEllipse(Brushes.White,53,81,22,22);
            }
            using(var output = new MemoryStream()) {
                b.Save(output, ImageFormat.Png);
                return output.ToArray();
            }
        }
    }
    static void Main() {
        foreach(bool paused in new[]{false,true}) {
            int[] sizes = {16,20,24,32,40,48,64,96,128,256};
            int n=sizes.Length, offset = 6+16*n;
            byte[][] pngs = new byte[n][];
            using(var writer=new BinaryWriter(File.Create(paused ? "idle.ico":"wifi.ico"))) {
                writer.Write((short)0); writer.Write((short)1); writer.Write((short)n);
                for(int i=0;i<n;i++) {
                    byte[] data = pngs[i] = Paint(sizes[i],paused);
                    writer.Write((byte)sizes[i]); writer.Write((byte)sizes[i]);
                    writer.Write((short)0); writer.Write((short)1); writer.Write((short)32);
                    writer.Write(data.Length); writer.Write(offset); offset+=data.Length;
                }
                foreach(var data in pngs) writer.Write(data);
            }
        }
    }
}
