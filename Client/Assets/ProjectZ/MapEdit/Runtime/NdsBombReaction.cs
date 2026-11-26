using System;

namespace ProjectZ.MapEdit
{
    /// <summary>Original actor state15 (0x02115B18/0x02115E7C).
    /// Signed Q12 kinematics and native update count; rendering/map collision are adapters.</summary>
    public sealed class NdsBombReaction
    {
        public bool Active { get; private set; }
        public int Phase { get; private set; }
        public int Counter { get; private set; }
        public int XQ12 { get; private set; }
        public int YQ12 { get; private set; }
        public int HeightQ12 { get; private set; }
        public int VelocityX { get; private set; }
        public int VelocityY { get; private set; }
        public int VelocityZ { get; private set; }
        public bool Grounded { get; private set; }
        int resistanceClass;

        public void Begin(int xQ12, int yQ12, int originXQ12, int originYQ12,
            int bombResistanceClass, int heightQ12 = 0)
        {
            unchecked
            {
                XQ12 = xQ12; YQ12 = yQ12; HeightQ12 = heightQ12;
                resistanceClass = Math.Max(0, Math.Min(3, bombResistanceClass));
                int dx = xQ12-originXQ12, dy = yQ12-originYQ12;
                int force = 128-(Magnitude(dx,dy,0)>>12);
                Normalize(dx,dy,0,out int nx,out int ny,out _);
                if (force<0) force=1;
                VelocityX=nx*(force>>4); VelocityY=ny*(force>>4);
                VelocityZ=(force/128)<<12;
                Phase=0; Grounded=false; Active=true;
                // State15 entry does not clear its ushort counter. Phase0 exit does.
            }
        }
        /// <summary>One original transition update. true only when state15 finishes.
        /// blocked receives the proposed absolute Q12 plane position, only below20pixels.</summary>
        public bool Step(Func<int,int,bool> blocked = null)
        {
            if (!Active) return false;
            unchecked
            {
                switch (Phase)
                {
                    case 0:
                        if (Magnitude(VelocityX,VelocityY,VelocityZ)>0)
                        {
                            Normalize(VelocityX,VelocityY,VelocityZ,out int nx,out int ny,out _);
                            VelocityX-=nx>>2; VelocityY-=ny>>2;
                        }
                        VelocityZ-=2048;
                        int nextX=XQ12+VelocityX, nextY=YQ12+VelocityY, nextZ=HeightQ12+VelocityZ;
                        if (nextZ<=0)
                        {
                            nextZ=0; VelocityZ=-(VelocityZ>>1);
                            if (VelocityX!=0 || VelocityY!=0 || VelocityZ!=0)
                            {
                                Normalize(VelocityX,VelocityY,VelocityZ,out int nx,out int ny,out _);
                                VelocityX-=nx>>1; VelocityY-=ny>>1;
                            }
                            Grounded=true;
                        }
                        else Grounded=false;
                        if (nextZ<81920 && blocked!=null && blocked(nextX,nextY))
                        {
                            VelocityX=-VelocityX; VelocityY=-VelocityY;
                            nextX=XQ12; nextY=YQ12;
                        }
                        XQ12=nextX; YQ12=nextY; HeightQ12=nextZ;
                        if (VelocityX>-2048 && VelocityX<2048) VelocityX=0;
                        if (VelocityY>-2048 && VelocityY<2048) VelocityY=0;
                        if (VelocityZ>-1229 && VelocityZ<1229) VelocityZ=0;
                        if (VelocityX==0 && VelocityY==0 && VelocityZ==0 && Grounded)
                        { Phase=1; Counter=0; }
                        break;
                    case 1:
                        Grounded=false;
                        Phase=resistanceClass<2 ? 2 : resistanceClass==2 ? 3 : 4;
                        Counter=0;
                        break;
                    case 2:
                        Counter=(ushort)(Counter+1);
                        if (Counter>180) Phase=4;
                        break;
                    case 3:
                        Counter=(ushort)(Counter+1);
                        if (Counter>60) Phase=4;
                        break;
                    case 4:
                        Active=false; return true;
                }
                return false;
            }
        }
        public void Clear() { Active=false; Grounded=false; }
        static int Magnitude(int x,int y,int z)
        {
            unchecked
            {
                ulong square=(ulong)((long)x*x+(long)y*y+(long)z*z);
                int root=(int)IntegerSqrt(square<<2);
                return (root+1)>>1;
            }
        }
        static void Normalize(int x,int y,int z,out int nx,out int ny,out int nz)
        {
            unchecked
            {
                ulong square=(ulong)((long)x*x+(long)y*y+(long)z*z);
                if (square==0) { nx=ny=nz=0; return; }
                long quotient=(1L<<56)/(long)square;
                int root=(int)IntegerSqrt(square<<2);
                long factor=quotient*root;
                nx=((int)((factor*x)>>32)+4096)>>13;
                ny=((int)((factor*y)>>32)+4096)>>13;
                nz=((int)((factor*z)>>32)+4096)>>13;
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
