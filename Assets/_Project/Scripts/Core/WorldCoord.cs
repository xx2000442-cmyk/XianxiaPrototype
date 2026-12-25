using System;

namespace Xianxia.Core
{
    /// <summary>
    /// Double-precision logical world coordinate decoupled from Unity's floating origin.
    /// </summary>
    public readonly struct WorldCoord : IEquatable<WorldCoord>
    {
        public const int MicroCellSize = 64;
        public const int MacroChunkSize = 256;

        public readonly double X;
        public readonly double Y;
        public readonly double Z;

        public WorldCoord(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public int MicroCellX => (int)Math.Floor(X / MicroCellSize);
        public int MicroCellZ => (int)Math.Floor(Z / MicroCellSize);
        public int MacroChunkX => (int)Math.Floor(X / MacroChunkSize);
        public int MacroChunkZ => (int)Math.Floor(Z / MacroChunkSize);

        public double DistanceXZ(WorldCoord other)
        {
            double dx = X - other.X;
            double dz = Z - other.Z;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        public static WorldCoord operator +(WorldCoord a, WorldCoord b) =>
            new WorldCoord(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

        public static WorldCoord operator -(WorldCoord a, WorldCoord b) =>
            new WorldCoord(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        public bool Equals(WorldCoord other) =>
            X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);

        public override bool Equals(object obj) => obj is WorldCoord other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);
        public override string ToString() => $"({X:F2}, {Y:F2}, {Z:F2})";
    }

    /// <summary>
    /// Pure C# tracker that computes floating-origin rebase deltas when leaving safe bounds.
    /// </summary>
    public sealed class FloatingOriginTracker
    {
        public double Threshold { get; }
        public WorldCoord OriginOffset { get; private set; }

        public FloatingOriginTracker(double threshold = 1000.0)
        {
            Threshold = threshold > 64.0 ? threshold : 64.0;
            OriginOffset = new WorldCoord(0, 0, 0);
        }

        public WorldCoord ToRenderOffset(WorldCoord logicalPos) => logicalPos - OriginOffset;

        public WorldCoord ToLogical(double renderX, double renderY, double renderZ) =>
            OriginOffset + new WorldCoord(renderX, renderY, renderZ);

        public bool TryComputeRebaseDelta(double renderX, double renderY, double renderZ, out WorldCoord shiftDelta)
        {
            double distSq = renderX * renderX + renderZ * renderZ;
            if (distSq < Threshold * Threshold)
            {
                shiftDelta = new WorldCoord(0, 0, 0);
                return false;
            }

            shiftDelta = new WorldCoord(-renderX, 0, -renderZ);
            OriginOffset = OriginOffset + new WorldCoord(renderX, 0, renderZ);
            return true;
        }
    }
}
