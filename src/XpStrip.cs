using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PobOverlay
{
    static class XpStrip
    {
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out Native.RECT rect);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd,ref Native.POINT pt);
        public static double? Read(IntPtr game)
        {
            if(game==IntPtr.Zero || Native.GetForegroundWindow()!=game || !GetClientRect(game,out var bounds)) return null;
            int h=bounds.Bottom,w=bounds.Right;
            if(h<720 || h>9000 || w<h) return null;
            var pt=new Native.POINT();
            if(!ClientToScreen(game,ref pt)) return null;
            int width=(int)Math.Round(h*1536.0/2160);
            int a=(int)Math.Round(h*19.0/2160),b=(int)Math.Round(h*14.0/2160);
            int c=(int)Math.Round(h*13.0/2160),d=(int)Math.Round(h*9.0/2160);
            int left=pt.X+(w-width)/2,top=pt.Y+h-a;
            if(Native.GetCursorPos(out var mouse) && mouse.X>=left-15 && mouse.X<=left+width+15 && mouse.Y>=top-24) return null;
            try
            {
                using(var strip=new Bitmap(width,a-d,PixelFormat.Format32bppRgb))
                {
                    using(var g=Graphics.FromImage(strip)) g.CopyFromScreen(left,top,0,0,strip.Size);
                    if(Native.GetForegroundWindow()!=game) return null;
                    var light=new double[width];var warmth=new double[width];var marks=new double[width];
                    for(int x=0;x<width;x++)
                    {
                        for(int y=0;y<a-b;y++)
                        {
                            var pixel=strip.GetPixel(x,y);
                            light[x]+=(pixel.R+pixel.G+pixel.B)/(3.0*(a-b));
                            warmth[x]+=(pixel.R-pixel.B)/(double)Math.Max(1,(int)pixel.R)/(a-b);
                        }
                        for(int y=a-c;y<a-d;y++) marks[x]+=strip.GetPixel(x,y).G/(double)(c-d);
                    }
                    return BarRead.Fraction(light,warmth,marks);
                }
            }
            catch(System.ComponentModel.Win32Exception){return null;}
            catch(ExternalException){return null;}
            catch(ArgumentException){return null;}
        }
    }
}
