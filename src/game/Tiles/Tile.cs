#nullable enable

using System.Runtime.InteropServices;

namespace StarBreaker.Tiles;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct Tile
{
        public int Id;
        public int X;
        public int Y;
        public int Z;

        public Tile(int id, int x, int y, int z)
        {
                Id = id;
                X = x;
                Y = y;
                Z = z;
        }
}
