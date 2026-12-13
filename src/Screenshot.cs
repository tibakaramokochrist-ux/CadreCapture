using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace CadreCapture
{
    public static class Screenshot
    {
        public static void Save(RectI r, int outW, int outH, string file)
        {
            using (Bitmap bmp = new Bitmap(r.W, r.H, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                    g.CopyFromScreen(r.X, r.Y, 0, 0, new Size(r.W, r.H), CopyPixelOperation.SourceCopy);
                if (outW == r.W && outH == r.H) { Write(bmp, file); return; }
                using (Bitmap big = new Bitmap(outW, outH, PixelFormat.Format24bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(big))
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ia.SetWrapMode(WrapMode.TileFlipXY); // évite un liseré sombre au bord
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(bmp, new Rectangle(0, 0, outW, outH), 0, 0, r.W, r.H, GraphicsUnit.Pixel, ia);
                    }
                    Write(big, file);
                }
            }
        }

        static void Write(Bitmap b, string file)
        {
            if (!file.EndsWith(".jpg")) { b.Save(file, ImageFormat.Png); return; }
            foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders())
                if (c.MimeType == "image/jpeg")
                    using (EncoderParameters p = new EncoderParameters(1))
                    {
                        p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 95L);
                        b.Save(file, c, p);
                        return;
                    }
        }
    }
}
