using System;
namespace ProjectZ.MapEdit
{
    // 0x02114578: two raw stream-179 draws; row-major scan with independently wrapped axes.
    public static class NdsRefugeSelection
    {
        public static bool TrySelect(bool[] eligible, int width, int height, int sourceX, int sourceY,
            int rawX, int rawY, out int selectedX, out int selectedY)
        {
            selectedX = sourceX; selectedY = sourceY;
            if (width <= 0 || height <= 0 || eligible == null || eligible.LongLength != (long)width * height)
                throw new ArgumentException("Invalid refuge grid");
            if (rawX < 0 || rawY < 0) throw new ArgumentOutOfRangeException("raw");
            bool interiorSource = sourceX > 0 && sourceX < width && sourceY > 0 && sourceY < height;
            int startX = rawX % width, startY = rawY % height;
            for (int row = 0; row < height; row++)
            {
                int y = (startY + row) % height;
                for (int column = 0; column < width; column++)
                {
                    int x = (startX + column) % width;
                    if (interiorSource && (x == 0 || x == width - 1 || x == sourceX ||
                        y == 0 || y == height - 1 || y == sourceY)) continue;
                    if (!eligible[y * width + x]) continue;
                    selectedX = x; selectedY = y; return true;
                }
            }
            return false;
        }
    }
}
