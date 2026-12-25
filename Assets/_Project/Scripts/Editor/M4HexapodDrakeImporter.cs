using System;
using System.IO;
using Newtonsoft.Json.Linq;
using ProceduralControl;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Xianxia.Editor
{
    /// <summary>
    /// Direct glTF 2.0 JSON + embedded base64 importer for procedural_hexapod_drake_rigged.glb.
    /// Preserves verified Three.js->Unity handedness, CW winding, vertex colors, rigid node matrices,
    /// inverseBindMatrices, and wires ProceduralCreatureController onto the resulting prefab.
    /// </summary>
    public static class M4HexapodDrakeImporter
    {
        public const string SourcePath = "Assets/_Project/Art/Models/Creatures/procedural_hexapod_drake_rigged.gltf.json";
        private const string MeshDir = "Assets/_Project/Art/Models/Creatures/Meshes";
        private const string MatDir = "Assets/_Project/Art/Materials/Creatures";
        public const string PrefabPath = "Assets/_Project/Prefabs/Creatures/Prefab_ProceduralHexapodDrake.prefab";

        [MenuItem("Xianxia/M4/Import Hexapod Drake Prefab")]
        public static void ImportMenu() => EnsureDrakePrefab(true);

        public static GameObject EnsureDrakePrefab(bool forceRebuild = false)
        {
            if (!forceRebuild)
            {
                var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
                if (existing != null) return existing;
            }

            string fullPath = Path.Combine(Directory.GetCurrentDirectory(), SourcePath);
            if (!File.Exists(fullPath))
                throw new FileNotFoundException($"Missing drake glTF JSON: {fullPath}");

            Directory.CreateDirectory(MeshDir);
            Directory.CreateDirectory(MatDir);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));

            var gltf = JObject.Parse(File.ReadAllText(fullPath));
            var uri = gltf["buffers"][0]["uri"].Value<string>();
            int comma = uri.IndexOf(',');
            byte[] buf = Convert.FromBase64String(comma >= 0 ? uri.Substring(comma + 1) : uri);

            var accessors = (JArray)gltf["accessors"];
            var bufferViews = (JArray)gltf["bufferViews"];
            var matArr = (JArray)gltf["materials"];
            var meshArr = (JArray)gltf["meshes"];
            var skinArr = (JArray)gltf["skins"];
            var nodeArr = (JArray)gltf["nodes"];

            Material[] materials = BuildMaterials(matArr);
            Mesh[] meshes = BuildMeshes(meshArr, skinArr, nodeArr, accessors, bufferViews, buf);

            var root = new GameObject("ProceduralHexapodDrake");
            var rigOffset = new GameObject("DrakeRigOffset");
            rigOffset.transform.SetParent(root.transform, false);
            rigOffset.transform.localPosition = new Vector3(0f, -0.72f, 0f);

            Transform[] nodes = BuildHierarchy(nodeArr, rigOffset.transform);
            AttachRenderers(nodeArr, meshArr, skinArr, nodes, meshes, materials);
            WireController(root, nodes);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return prefab;
        }

        private static Material[] BuildMaterials(JArray matArr)
        {
            Shader cutSh = Shader.Find("Xianxia/URP/SharpBilinearCutawayLit");
            Shader litSh = Shader.Find("Universal Render Pipeline/Lit");
            var mats = new Material[matArr.Count];
            for (int i = 0; i < matArr.Count; i++)
            {
                string path = $"{MatDir}/Mat_Drake_{i}.mat";
                var pbr = matArr[i]["pbrMetallicRoughness"] as JObject;
                float metallic = pbr?["metallicFactor"]?.Value<float>() ?? 0f;
                float roughness = pbr?["roughnessFactor"]?.Value<float>() ?? 0.5f;
                float smoothness = Mathf.Clamp01(1f - roughness);
                Color baseCol = Color.white;
                if (pbr?["baseColorFactor"] is JArray bcf && bcf.Count >= 3)
                    baseCol = new Color(bcf[0].Value<float>(), bcf[1].Value<float>(), bcf[2].Value<float>(), bcf.Count >= 4 ? bcf[3].Value<float>() : 1f);

                bool isWingMembrane = (i == 4);
                Shader targetSh = isWingMembrane ? litSh : cutSh;
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) { m = new Material(targetSh); AssetDatabase.CreateAsset(m, path); } else m.shader = targetSh;

                if (isWingMembrane)
                {
                    m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.SetFloat("_Cull", 0f); m.SetFloat("_ZWrite", 0f);
                    m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    m.SetFloat("_AlphaClip", 0f);
                    m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    m.SetOverrideTag("RenderType", "Transparent");
                    m.renderQueue = 3000;
                    m.SetColor("_BaseColor", new Color(0.22f, 0.74f, 0.97f, 0.72f));
                    m.SetFloat("_Smoothness", 0.65f); m.SetFloat("_Metallic", 0.15f);
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", new Color(0.08f, 0.48f, 0.78f, 1f));
                }
                else
                {
                    bool useVcol = (i == 0 || i == 6);
                    m.SetColor("_BaseColor", useVcol ? Color.white : baseCol);
                    m.SetFloat("_UseVertexColor", useVcol ? 1f : 0f);
                    m.SetFloat("_Metallic", metallic);
                    m.SetFloat("_Smoothness", i == 2 ? 0.85f : smoothness);
                    m.SetFloat("_UseSharpBilinear", 0f);
                    m.SetFloat("_ExteriorDimStrength", 1f);
                    m.SetColor("_EmissionColor", i == 2 ? new Color(1.38f, 0.52f, 0.07f, 1f) * 2.2f : Color.black);
                }
                EditorUtility.SetDirty(m);
                mats[i] = m;
            }
            return mats;
        }

        private static Mesh[] BuildMeshes(JArray meshArr, JArray skinArr, JArray nodeArr, JArray accessors, JArray bufferViews, byte[] buf)
        {
            var meshes = new Mesh[meshArr.Count];
            var meshToSkin = new int[meshArr.Count];
            for (int i = 0; i < meshToSkin.Length; i++) meshToSkin[i] = -1;
            for (int ni = 0; ni < nodeArr.Count; ni++)
            {
                if (nodeArr[ni]["mesh"] != null && nodeArr[ni]["skin"] != null)
                    meshToSkin[nodeArr[ni]["mesh"].Value<int>()] = nodeArr[ni]["skin"].Value<int>();
            }

            for (int mi = 0; mi < meshArr.Count; mi++)
            {
                var prim = (JObject)meshArr[mi]["primitives"][0];
                var attrs = (JObject)prim["attributes"];
                var m = new Mesh { name = $"Mesh_Drake_{mi}" };
                m.SetVertices(ReadVec3(accessors[attrs["POSITION"].Value<int>()], bufferViews, buf));
                if (attrs["NORMAL"] != null) m.SetNormals(ReadVec3(accessors[attrs["NORMAL"].Value<int>()], bufferViews, buf));
                if (attrs["TEXCOORD_0"] != null) m.SetUVs(0, ReadVec2(accessors[attrs["TEXCOORD_0"].Value<int>()], bufferViews, buf));
                if (attrs["COLOR_0"] != null)
                {
                    var raw = ReadVec3(accessors[attrs["COLOR_0"].Value<int>()], bufferViews, buf);
                    var cols = new Color[raw.Length];
                    for (int k = 0; k < raw.Length; k++) cols[k] = new Color(raw[k].x, raw[k].y, raw[k].z, 1f).linear;
                    m.colors = cols;
                }
                if (prim["indices"] != null)
                    m.SetTriangles(ReadIndices(accessors[prim["indices"].Value<int>()], bufferViews, buf), 0);
                if (attrs["JOINTS_0"] != null && attrs["WEIGHTS_0"] != null)
                    m.boneWeights = ReadBoneWeights(accessors[attrs["JOINTS_0"].Value<int>()], accessors[attrs["WEIGHTS_0"].Value<int>()], bufferViews, buf);
                if (meshToSkin[mi] >= 0)
                    m.bindposes = ReadMat4Array(accessors[skinArr[meshToSkin[mi]]["inverseBindMatrices"].Value<int>()], bufferViews, buf);
                m.RecalculateBounds();

                string path = $"{MeshDir}/Mesh_Drake_{mi}.asset";
                if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(m, path);
                meshes[mi] = m;
            }
            return meshes;
        }

        private static Transform[] BuildHierarchy(JArray nodeArr, Transform rigOffset)
        {
            var nodes = new Transform[nodeArr.Count];
            for (int i = 0; i < nodeArr.Count; i++)
            {
                string nm = nodeArr[i]["name"]?.Value<string>();
                if (string.IsNullOrEmpty(nm)) nm = GetFriendlyNodeName(i);
                nodes[i] = new GameObject(nm).transform;
            }
            bool[] hasParent = new bool[nodeArr.Count];
            for (int i = 0; i < nodeArr.Count; i++)
            {
                if (nodeArr[i]["children"] is JArray ch)
                {
                    foreach (var c in ch)
                    {
                        int ci = c.Value<int>();
                        nodes[ci].SetParent(nodes[i], false);
                        hasParent[ci] = true;
                    }
                }
            }
            for (int i = 0; i < nodeArr.Count; i++)
            {
                if (!hasParent[i]) nodes[i].SetParent(rigOffset, false);
                if (nodeArr[i]["matrix"] is JArray m && m.Count == 16)
                {
                    Matrix4x4 mat = ToMat4(m);
                    nodes[i].localPosition = mat.GetPosition();
                    nodes[i].localRotation = mat.rotation;
                    nodes[i].localScale = Vector3.one;
                }
                else
                {
                    if (nodeArr[i]["translation"] is JArray t) nodes[i].localPosition = new Vector3(t[0].Value<float>(), t[1].Value<float>(), t[2].Value<float>());
                    if (nodeArr[i]["rotation"] is JArray r) nodes[i].localRotation = new Quaternion(r[0].Value<float>(), r[1].Value<float>(), r[2].Value<float>(), r[3].Value<float>());
                    if (nodeArr[i]["scale"] is JArray s) nodes[i].localScale = new Vector3(s[0].Value<float>(), s[1].Value<float>(), s[2].Value<float>());
                }
            }
            return nodes;
        }

        private static string GetFriendlyNodeName(int i) => i switch
        {
            0 => "Horn_L", 1 => "Eye_L", 2 => "Horn_R", 3 => "Eye_R",
            4 => "Head", 5 => "NeckMid", 6 => "NeckBase",
            7 => "Tail_5", 8 => "Tail_4", 9 => "Tail_3", 10 => "Tail_2", 11 => "Tail_1", 12 => "Tail_0",
            13 => "WingArm_L", 14 => "WingMembrane_L", 15 => "Wing_L",
            16 => "WingArm_R", 17 => "WingMembrane_R", 18 => "Wing_R",
            19 => "SpineRoot",
            21 => "Leg_FL_Foot", 22 => "Leg_FL_Knee", 23 => "Leg_FL_Hip",
            25 => "Leg_FR_Foot", 26 => "Leg_FR_Knee", 27 => "Leg_FR_Hip",
            29 => "Leg_ML_Foot", 30 => "Leg_ML_Knee", 31 => "Leg_ML_Hip",
            33 => "Leg_MR_Foot", 34 => "Leg_MR_Knee", 35 => "Leg_MR_Hip",
            37 => "Leg_BL_Foot", 38 => "Leg_BL_Knee", 39 => "Leg_BL_Hip",
            41 => "Leg_BR_Foot", 42 => "Leg_BR_Knee", 43 => "Leg_BR_Hip",
            _ => $"Node_{i}"
        };

        private static void AttachRenderers(JArray nodeArr, JArray meshArr, JArray skinArr, Transform[] nodes, Mesh[] meshes, Material[] mats)
        {
            for (int i = 0; i < nodeArr.Count; i++)
            {
                if (nodeArr[i]["mesh"] == null) continue;
                int mi = nodeArr[i]["mesh"].Value<int>();
                int matIdx = meshArr[mi]["primitives"][0]["material"]?.Value<int>() ?? 0;
                if (nodeArr[i]["skin"] != null)
                {
                    var skinObj = (JObject)skinArr[nodeArr[i]["skin"].Value<int>()];
                    var jArr = (JArray)skinObj["joints"];
                    var bones = new Transform[jArr.Count];
                    for (int k = 0; k < jArr.Count; k++) bones[k] = nodes[jArr[k].Value<int>()];
                    int rootIdx = skinObj["skeleton"]?.Value<int>() ?? jArr[0].Value<int>();
                    var smr = nodes[i].gameObject.AddComponent<SkinnedMeshRenderer>();
                    smr.sharedMesh = meshes[mi]; smr.sharedMaterial = mats[matIdx];
                    smr.bones = bones; smr.rootBone = nodes[rootIdx];
                    smr.updateWhenOffscreen = true; smr.shadowCastingMode = ShadowCastingMode.On; smr.receiveShadows = true;
                }
                else
                {
                    nodes[i].gameObject.AddComponent<MeshFilter>().sharedMesh = meshes[mi];
                    var mr = nodes[i].gameObject.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = mats[matIdx];
                    mr.shadowCastingMode = matIdx == 4 ? ShadowCastingMode.Off : ShadowCastingMode.On;
                    mr.receiveShadows = matIdx != 2;
                }
            }
        }

        private static void WireController(GameObject root, Transform[] nodes)
        {
            var ctrl = root.AddComponent<ProceduralCreatureController>();
            ctrl.ApplyHexapodDrakePreset();
            ctrl.legs[0].hipBone = nodes[23]; ctrl.legs[0].kneeBone = nodes[22]; ctrl.legs[0].footBone = nodes[21];
            ctrl.legs[1].hipBone = nodes[27]; ctrl.legs[1].kneeBone = nodes[26]; ctrl.legs[1].footBone = nodes[25];
            ctrl.legs[2].hipBone = nodes[31]; ctrl.legs[2].kneeBone = nodes[30]; ctrl.legs[2].footBone = nodes[29];
            ctrl.legs[3].hipBone = nodes[35]; ctrl.legs[3].kneeBone = nodes[34]; ctrl.legs[3].footBone = nodes[33];
            ctrl.legs[4].hipBone = nodes[39]; ctrl.legs[4].kneeBone = nodes[38]; ctrl.legs[4].footBone = nodes[37];
            ctrl.legs[5].hipBone = nodes[43]; ctrl.legs[5].kneeBone = nodes[42]; ctrl.legs[5].footBone = nodes[41];
            ctrl.leftWingBone = nodes[15];
            ctrl.rightWingBone = nodes[18];
            ctrl.neckBone = nodes[6];
            ctrl.headBone = nodes[4];
            ctrl.spineTailBones = new[] { nodes[12], nodes[11], nodes[10], nodes[9], nodes[8], nodes[7] };
            ctrl.restBodyHeight = 0.72f;
            ctrl.raycastUpOffset = 6f;
            ctrl.raycastDistance = 16f;
            ctrl.arenaClampRadius = 52f;
            ctrl.enableAutonomousEvasion = true;
            ctrl.useBuiltIn2BoneIK = true;
        }

        private static Matrix4x4 ToMat4(JArray m)
        {
            var mat = new Matrix4x4();
            for (int c = 0; c < 4; c++)
                mat.SetColumn(c, new Vector4(m[c * 4].Value<float>(), m[c * 4 + 1].Value<float>(), m[c * 4 + 2].Value<float>(), m[c * 4 + 3].Value<float>()));
            return mat;
        }

        private static (int off, int stride, int cnt) AccInfo(JToken acc, JArray bvs, int elemSize)
        {
            var bv = bvs[acc["bufferView"].Value<int>()];
            int off = (bv["byteOffset"]?.Value<int>() ?? 0) + (acc["byteOffset"]?.Value<int>() ?? 0);
            int stride = bv["byteStride"]?.Value<int>() ?? elemSize;
            return (off, stride, acc["count"].Value<int>());
        }

        private static Vector2[] ReadVec2(JToken acc, JArray bvs, byte[] buf)
        {
            var (off, stride, cnt) = AccInfo(acc, bvs, 8);
            var outArr = new Vector2[cnt];
            for (int i = 0; i < cnt; i++)
            {
                int o = off + i * stride;
                outArr[i] = new Vector2(BitConverter.ToSingle(buf, o), BitConverter.ToSingle(buf, o + 4));
            }
            return outArr;
        }

        private static Vector3[] ReadVec3(JToken acc, JArray bvs, byte[] buf)
        {
            var (off, stride, cnt) = AccInfo(acc, bvs, 12);
            var outArr = new Vector3[cnt];
            for (int i = 0; i < cnt; i++)
            {
                int o = off + i * stride;
                outArr[i] = new Vector3(BitConverter.ToSingle(buf, o), BitConverter.ToSingle(buf, o + 4), BitConverter.ToSingle(buf, o + 8));
            }
            return outArr;
        }

        private static int[] ReadIndices(JToken acc, JArray bvs, byte[] buf)
        {
            int ct = acc["componentType"].Value<int>();
            int es = ct == 5125 ? 4 : (ct == 5123 ? 2 : 1);
            var (off, stride, cnt) = AccInfo(acc, bvs, es);
            var outArr = new int[cnt];
            for (int i = 0; i < cnt; i++)
            {
                int o = off + i * stride;
                outArr[i] = ct == 5125 ? (int)BitConverter.ToUInt32(buf, o) : (ct == 5123 ? BitConverter.ToUInt16(buf, o) : buf[o]);
            }
            return outArr;
        }

        private static BoneWeight[] ReadBoneWeights(JToken jAcc, JToken wAcc, JArray bvs, byte[] buf)
        {
            int jCt = jAcc["componentType"].Value<int>();
            var (jOff, jStride, cnt) = AccInfo(jAcc, bvs, jCt == 5123 ? 8 : 4);
            var (wOff, wStride, _) = AccInfo(wAcc, bvs, 16);
            var outArr = new BoneWeight[cnt];
            for (int i = 0; i < cnt; i++)
            {
                int jo = jOff + i * jStride, wo = wOff + i * wStride;
                int j0 = jCt == 5123 ? BitConverter.ToUInt16(buf, jo) : buf[jo];
                int j1 = jCt == 5123 ? BitConverter.ToUInt16(buf, jo + 2) : buf[jo + 1];
                int j2 = jCt == 5123 ? BitConverter.ToUInt16(buf, jo + 4) : buf[jo + 2];
                int j3 = jCt == 5123 ? BitConverter.ToUInt16(buf, jo + 6) : buf[jo + 3];
                float w0 = BitConverter.ToSingle(buf, wo), w1 = BitConverter.ToSingle(buf, wo + 4);
                float w2 = BitConverter.ToSingle(buf, wo + 8), w3 = BitConverter.ToSingle(buf, wo + 12);
                float sum = w0 + w1 + w2 + w3;
                if (sum > 1e-6f) { w0 /= sum; w1 /= sum; w2 /= sum; w3 /= sum; } else w0 = 1f;
                outArr[i] = new BoneWeight { boneIndex0 = j0, weight0 = w0, boneIndex1 = j1, weight1 = w1, boneIndex2 = j2, weight2 = w2, boneIndex3 = j3, weight3 = w3 };
            }
            return outArr;
        }

        private static Matrix4x4[] ReadMat4Array(JToken acc, JArray bvs, byte[] buf)
        {
            var (off, stride, cnt) = AccInfo(acc, bvs, 64);
            var outArr = new Matrix4x4[cnt];
            for (int i = 0; i < cnt; i++)
            {
                int o = off + i * stride;
                var m = new Matrix4x4();
                for (int c = 0; c < 4; c++)
                {
                    int co = o + c * 16;
                    m.SetColumn(c, new Vector4(BitConverter.ToSingle(buf, co), BitConverter.ToSingle(buf, co + 4), BitConverter.ToSingle(buf, co + 8), BitConverter.ToSingle(buf, co + 12)));
                }
                outArr[i] = m;
            }
            return outArr;
        }
    }
}
