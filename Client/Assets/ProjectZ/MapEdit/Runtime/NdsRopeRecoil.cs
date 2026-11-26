using System;

namespace ProjectZ.MapEdit
{
    /// <summary>Planar Q12 actor state10 entry/update (0x02114CB8/0x02114D74).
    /// The actor owns the 15-tick parent timer and saved next state.</summary>
    public sealed class NdsRopeRecoil
    {
        public int XQ12 { get; private set; }
        public int YQ12 { get; private set; }
        public int VelocityX { get; private set; }
        public int VelocityY { get; private set; }

        public void Begin(int xQ12, int yQ12, int storedXQ12, int storedYQ12)
        {
            unchecked
            {
                XQ12=xQ12; YQ12=yQ12;
                VelocityX=(xQ12-storedXQ12)*3;
                VelocityY=(yQ12-storedYQ12)*3;
                if (Magnitude(VelocityX,VelocityY)>30*4096)
                {
                    Normalize(VelocityX,VelocityY,out int nx,out int ny);
                    VelocityX=nx*5; VelocityY=ny*5;
                }
            }
        }
        /// <summary>One update, including the entry frame. Rejected movement still decelerates.
        /// blocked receives proposed absolute planar Q12 coordinates.</summary>
        public void Step(Func<int,int,bool> blocked=null)
        {
            unchecked
            {
                int nx=XQ12+VelocityX, ny=YQ12+VelocityY;
                VelocityX/=2; VelocityY/=2;
                if (blocked==null || !blocked(nx,ny)) { XQ12=nx; YQ12=ny; }
            }
        }
        public void Clear() { VelocityX=VelocityY=0; }
        static int Magnitude(int x,int y)
        {
            unchecked
            {
                ulong square=(ulong)((long)x*x+(long)y*y);
                int root=(int)IntegerSqrt(square<<2);
                return (root+1)>>1;
            }
        }
        static void Normalize(int x,int y,out int nx,out int ny)
        {
            unchecked
            {
                ulong square=(ulong)((long)x*x+(long)y*y);
                if (square==0) { nx=ny=0; return; }
                long quotient=(1L<<56)/(long)square;
                int root=(int)IntegerSqrt(square<<2);
                long factor=quotient*root;
                nx=((int)((factor*x)>>32)+4096)>>13;
                ny=((int)((factor*y)>>32)+4096)>>13;
            }
        }
        static ulong IntegerSqrt(ulong value)
        {
            ulong root=(ulong)Math.Sqrt(value);
            while (root>0 && root>value/root) root--;
            while (root<uint.MaxValue && root+1<=value/(root+1)) root++;
            return root;
        }
    }
}
