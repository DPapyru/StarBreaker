#nullable enable

using System.Runtime.InteropServices;

namespace StarBreaker.Tiles;

[StructLayout(LayoutKind.Sequential, Pack = 2)]
public struct Tile
{
        public short Id;
        public short Z;

        public Tile(short id, short z)
        {
                Id = id;
                Z = z;
        }
}
