using System;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;
using Xianxia.Core;

namespace Xianxia.Runtime
{
    [StructLayout(LayoutKind.Sequential)]
    public struct ChunkVertex
    {
        public Vector3 pos;
        public Vector3 normal;
        public Color32 color; // R=Meadow, G=Bamboo, B=Peak, A=Marsh; Snow = 1 - sum
        public Vector2 uv0;   // x=pathMask, y=detailMask
    }

    /// <summary>
    /// Burst-friendly IJob building a single seamless chunk mesh directly into Mesh.MeshData.
    /// Features analytical border normals, T-junction edge snapping across LODs, and downward skirts.
    /// </summary>
    public struct ChunkMeshJob : IJob
    {
        public double chunkOriginX;
        public double chunkOriginZ;
        public float chunkSize;
        public int gridRes;
        public byte stitchMask; // bit0=+Z, bit1=-Z, bit2=+X, bit3=-X
        public float skirtDepth;
        public WorldGenConfig config;
        public Mesh.MeshData meshData;
        public NativeArray<Bounds> outBounds;

        public void Execute()
        {
            int side = gridRes + 1;
            int gridVertCount = side * side;
            int totalVertCount = gridVertCount + side * 4;
            int gridTriCount = gridRes * gridRes * 6;
            int totalIndexCount = gridTriCount + gridRes * 4 * 6;

            var attrs = new NativeArray<VertexAttributeDescriptor>(4, Allocator.Temp);
            attrs[0] = new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3);
            attrs[1] = new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3);
            attrs[2] = new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4);
            attrs[3] = new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2);
            meshData.SetVertexBufferParams(totalVertCount, attrs);
            attrs.Dispose();
            meshData.SetIndexBufferParams(totalIndexCount, IndexFormat.UInt16);

            var verts = meshData.GetVertexData<ChunkVertex>();
            var indices = meshData.GetIndexData<ushort>();

            float step = chunkSize / gridRes;
            float normEps = 1.0f;
            float minY = float.MaxValue, maxY = float.MinValue;

            if (Mathf.Abs(step - 1.0f) < 1e-4f)
            {
                int pSide = side + 2;
                var hPad = new NativeArray<float>(pSide * pSide, Allocator.Temp);
                for (int iz = 0; iz <= gridRes; iz++)
                {
                    float lz = iz * step; double wz = chunkOriginZ + lz;
                    int row = iz * side, pRow = (iz + 1) * pSide;
                    for (int ix = 0; ix <= gridRes; ix++)
                    {
                        float lx = ix * step; double wx = chunkOriginX + lx;
                        WorldSample s = XianxiaWorldGen.Evaluate(wx, wz, in config);
                        hPad[pRow + ix + 1] = s.height;
                        verts[row + ix] = new ChunkVertex { pos = new Vector3(lx, s.height, lz), color = PackWeights(s), uv0 = new Vector2(s.pathMask, s.detailMask) };
                        if (s.height < minY) minY = s.height;
                        if (s.height > maxY) maxY = s.height;
                    }
                }
                for (int i = 0; i <= gridRes; i++)
                {
                    double o = i * step;
                    hPad[i + 1] = XianxiaWorldGen.EvaluateHeight(chunkOriginX + o, chunkOriginZ - 1.0, in config);
                    hPad[(side + 1) * pSide + i + 1] = XianxiaWorldGen.EvaluateHeight(chunkOriginX + o, chunkOriginZ + chunkSize + 1.0, in config);
                    hPad[(i + 1) * pSide] = XianxiaWorldGen.EvaluateHeight(chunkOriginX - 1.0, chunkOriginZ + o, in config);
                    hPad[(i + 1) * pSide + side + 1] = XianxiaWorldGen.EvaluateHeight(chunkOriginX + chunkSize + 1.0, chunkOriginZ + o, in config);
                }
                for (int iz = 0; iz <= gridRes; iz++)
                {
                    int row = iz * side, pRow = (iz + 1) * pSide;
                    for (int ix = 0; ix <= gridRes; ix++)
                    {
                        float hL = hPad[pRow + ix], hR = hPad[pRow + ix + 2];
                        float hD = hPad[pRow - pSide + ix + 1], hU = hPad[pRow + pSide + ix + 1];
                        Vector3 n = new Vector3(hL - hR, 2.0f, hD - hU).normalized;
                        ChunkVertex v = verts[row + ix]; v.normal = n; verts[row + ix] = v;
                    }
                }
                hPad.Dispose();
            }
            else
            {
                for (int iz = 0; iz <= gridRes; iz++)
                {
                    float lz = iz * step; double wz = chunkOriginZ + lz;
                    int row = iz * side;
                    for (int ix = 0; ix <= gridRes; ix++)
                    {
                        float lx = ix * step; double wx = chunkOriginX + lx;
                        WorldSample s = XianxiaWorldGen.Evaluate(wx, wz, in config);
                        XianxiaWorldGen.EvaluateNormal(wx, wz, in config, normEps, out float nx, out float ny, out float nz);
                        verts[row + ix] = new ChunkVertex { pos = new Vector3(lx, s.height, lz), normal = new Vector3(nx, ny, nz), color = PackWeights(s), uv0 = new Vector2(s.pathMask, s.detailMask) };
                        if (s.height < minY) minY = s.height;
                        if (s.height > maxY) maxY = s.height;
                    }
                }
            }

            // Edge snapping eliminates T-junction cracks against coarser neighboring LOD chunks
            if ((stitchMask & 1) != 0) // +Z edge (iz = gridRes)
                for (int ix = 1; ix < gridRes; ix += 2)
                    SnapVert(verts, gridRes * side + ix, gridRes * side + ix - 1, gridRes * side + ix + 1);
            if ((stitchMask & 2) != 0) // -Z edge (iz = 0)
                for (int ix = 1; ix < gridRes; ix += 2)
                    SnapVert(verts, ix, ix - 1, ix + 1);
            if ((stitchMask & 4) != 0) // +X edge (ix = gridRes)
                for (int iz = 1; iz < gridRes; iz += 2)
                    SnapVert(verts, iz * side + gridRes, (iz - 1) * side + gridRes, (iz + 1) * side + gridRes);
            if ((stitchMask & 8) != 0) // -X edge (ix = 0)
                for (int iz = 1; iz < gridRes; iz += 2)
                    SnapVert(verts, iz * side, (iz - 1) * side, (iz + 1) * side);

            int idx = 0;
            for (int iz = 0; iz < gridRes; iz++)
            {
                int row = iz * side;
                for (int ix = 0; ix < gridRes; ix++)
                {
                    ushort i00 = (ushort)(row + ix);
                    ushort i10 = (ushort)(i00 + 1);
                    ushort i01 = (ushort)(i00 + side);
                    ushort i11 = (ushort)(i01 + 1);
                    indices[idx++] = i00; indices[idx++] = i01; indices[idx++] = i11;
                    indices[idx++] = i00; indices[idx++] = i11; indices[idx++] = i10;
                }
            }

            // Downward boundary skirts guarantee zero sky pinholes at steep cliff LOD transitions
            float sd = Mathf.Max(skirtDepth, step >= 4f ? 5.0f : 2.2f);
            int sBase = gridVertCount;
            BuildSkirt(verts, indices, ref sBase, ref idx, side, gridRes, sd, 0); // +Z
            BuildSkirt(verts, indices, ref sBase, ref idx, side, gridRes, sd, 1); // -Z
            BuildSkirt(verts, indices, ref sBase, ref idx, side, gridRes, sd, 2); // +X
            BuildSkirt(verts, indices, ref sBase, ref idx, side, gridRes, sd, 3); // -X

            float bMinY = minY - sd;
            Bounds bounds = new Bounds(
                new Vector3(chunkSize * 0.5f, (bMinY + maxY) * 0.5f, chunkSize * 0.5f),
                new Vector3(chunkSize, Mathf.Max(maxY - bMinY, 1f), chunkSize));
            if (outBounds.IsCreated && outBounds.Length > 0)
                outBounds[0] = bounds;

            meshData.subMeshCount = 1;
            meshData.SetSubMesh(0, new SubMeshDescriptor(0, totalIndexCount, MeshTopology.Triangles)
            {
                bounds = bounds,
                vertexCount = totalVertCount
            }, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
        }

        private static void SnapVert(NativeArray<ChunkVertex> v, int dst, int a, int b)
        {
            ChunkVertex va = v[a], vb = v[b], vc = v[dst];
            vc.pos.y = (va.pos.y + vb.pos.y) * 0.5f;
            vc.normal = (va.normal + vb.normal).normalized;
            vc.color = new Color32(
                (byte)((va.color.r + vb.color.r) >> 1),
                (byte)((va.color.g + vb.color.g) >> 1),
                (byte)((va.color.b + vb.color.b) >> 1),
                (byte)((va.color.a + vb.color.a) >> 1));
            vc.uv0 = (va.uv0 + vb.uv0) * 0.5f;
            v[dst] = vc;
        }

        private static void BuildSkirt(NativeArray<ChunkVertex> v, NativeArray<ushort> indices,
            ref int sBase, ref int idx, int side, int res, float sd, int edge)
        {
            for (int i = 0; i <= res; i++)
            {
                int src = edge switch
                {
                    0 => res * side + i,          // +Z
                    1 => i,                       // -Z
                    2 => i * side + res,          // +X
                    _ => i * side                 // -X
                };
                ChunkVertex cv = v[src];
                cv.pos.y -= sd;
                v[sBase + i] = cv;
            }
            for (int i = 0; i < res; i++)
            {
                int t0 = edge switch { 0 => res * side + i, 1 => i, 2 => i * side + res, _ => i * side };
                int t1 = edge switch { 0 => t0 + 1, 1 => t0 + 1, 2 => t0 + side, _ => t0 + side };
                ushort b0 = (ushort)(sBase + i), b1 = (ushort)(sBase + i + 1);
                bool flip = edge == 1 || edge == 2;
                if (!flip) { indices[idx++] = (ushort)t0; indices[idx++] = b0; indices[idx++] = (ushort)t1; indices[idx++] = (ushort)t1; indices[idx++] = b0; indices[idx++] = b1; }
                else { indices[idx++] = (ushort)t0; indices[idx++] = (ushort)t1; indices[idx++] = b0; indices[idx++] = (ushort)t1; indices[idx++] = b1; indices[idx++] = b0; }
            }
            sBase += side;
        }

        private static Color32 PackWeights(in WorldSample s) => new Color32(
            (byte)Mathf.Clamp(Mathf.RoundToInt(s.wMeadow * 255f), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(s.wBamboo * 255f), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(s.wPeak * 255f), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(s.wMarsh * 255f), 0, 255));
    }

    /// <summary>
    /// Background PhysX cooking job eliminating main-thread MeshCollider hitching during sword flight.
    /// </summary>
    public struct BakeChunkColliderJob : IJob
    {
        public EntityId meshEntityId;
        public void Execute() => Physics.BakeMesh(meshEntityId, false);
    }
}
