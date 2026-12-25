using System;
using UnityEngine;

namespace ProceduralControl
{
    public enum ControlAlgorithm
    {
        SecondOrder, // t3ssel8r 经典二阶动力学
        PID,         // 经典 PID 控制
        SMC,         // 滑模变结构控制
        MPC,         // 模型预测控制 (有限时域滚动 Riccati)
        ADRC,        // 自抗扰控制 (线性扩张状态观测器 LESO)
        BangBang     // 时间最优邦邦控制
    }

    public enum CreatureMorph
    {
        HexapodDrake,   // 六足翼龙（6腿交错三角步态 + 双翼 + 防倒跑非完整约束）
        QuadrupedLizard,// 四足生物蜥蜴（4腿对角步态 + 防倒跑非完整约束）
        QuadrupedRobot  // 机械四足机器人（全向移动 + 刚体姿态）
    }

    public enum EvasionStage
    {
        Calm,    // 正常巡航 / 追踪目标
        Startle, // 阶段1：受惊微顿 + 展翼压低重心（模拟真实神经反应延迟）
        Sprint,  // 阶段2：垂直于瞄准线侧向爆发冲刺
        Juke     // 阶段3：二次变向假动作摆脱锁定
    }

    /// <summary>
    /// 升级版多形态程序化生物/机器人 Unity 控制器（兼容四足与六足翼龙）。
    /// 核心特性：
    /// 1. 6 种现代控制理论算法（SecondOrder / PID / SMC / MPC / ADRC / Bang-Bang）。
    /// 2. 兼容四足对角步态与六足交错三角步态（Tripod Gait: FL+MR+BL vs FR+ML+BR）。
    /// 3. 双翼程序化扇动（随冲刺速度、转弯倾角、受惊展翼实时驱动）。
    /// 4. 生物非完整约束（禁止倒退奔跑、强侧向抓地力阻尼、先转身再加速）。
    /// 5. 三阶段自主躲避 AI（Startle -> Sprint -> Juke）与复杂峡谷/台地 Physics.Raycast 地形贴合。
    /// 6. 可直接绑定本模拟器导出的 procedural_hexapod_drake_rigged.glb / lizard.glb 骨骼，或接入 Unity Animation Rigging。
    /// </summary>
    public class ProceduralCreatureController : MonoBehaviour
    {
        [Serializable]
        public class LegRig
        {
            public string name = "Leg";
            [Tooltip("步态分组：四足(0:FL,BR | 1:FR,BL)；六足三角步态(0:FL,MR,BL | 1:FR,ML,BR)")]
            [Range(0, 1)] public int gaitPair = 0;

            [Header("骨骼 / 连杆节点（内置 2-Bone IK 时填写）")]
            public Transform hipBone;
            public Transform kneeBone;
            public Transform footBone;

            [Header("可选：接入 Unity Animation Rigging 时填写")]
            public Transform externalIkTarget;

            [Header("相对机身的默认落脚点（局部坐标）")]
            public Vector3 restOffsetLocal = new Vector3(-1.3f, 0f, 1.0f);
            [Tooltip("内置 2-Bone IK 极向量方向（局部坐标：生物爬行向外偏，翼龙/机械蜘蛛略向上外偏）")]
            public Vector3 poleDirLocal = new Vector3(-0.75f, 0.7f, 0f);

            // Runtime state
            [HideInInspector] public Vector3 currentFootWorld;
            [HideInInspector] public Vector3 startFootWorld;
            [HideInInspector] public Vector3 targetFootWorld;
            [HideInInspector] public bool isStepping;
            [HideInInspector] public float stepProgress = 1f;
            [HideInInspector] public float upperLength = 0.78f;
            [HideInInspector] public float lowerLength = 1.02f;
        }

        [Header("生物形态与基础设置")]
        public CreatureMorph morph = CreatureMorph.HexapodDrake;
        public Transform target;
        public LayerMask groundLayer = ~0;
        public float restBodyHeight = 0.72f;
        public float raycastUpOffset = 3.5f;
        public float raycastDistance = 9.0f;

        [Header("现代控制算法选择")]
        public ControlAlgorithm algorithm = ControlAlgorithm.SecondOrder;
        public float maxAcceleration = 42f;
        public float linearDrag = 0.12f;

        [Header("1. 二阶动力学 (t3ssel8r)")]
        [Range(0.4f, 4.0f)] public float soFrequency = 1.35f;
        [Range(0.15f, 1.5f)] public float soDamping = 0.55f;
        [Range(-1.5f, 2.5f)] public float soResponse = 0.4f;

        [Header("2. 经典 PID")]
        public float pidKp = 16f;
        public float pidKi = 3.2f;
        public float pidKd = 6.2f;
        public float pidIntegralClamp = 6f;

        [Header("3. 滑模控制 (SMC)")]
        public float smcSlopeC = 2.8f;
        public float smcGainEps = 14f;
        public float smcBoundaryPhi = 0.45f;

        [Header("4. 模型预测控制 (MPC)")]
        [Range(6, 30)] public int mpcHorizon = 16;
        public float mpcStepDt = 0.06f;
        public float mpcWeightQ = 26f;
        public float mpcWeightR = 0.35f;
        public float mpcInputLimit = 28f;

        [Header("5. 自抗扰控制 (ADRC + LESO)")]
        public float adrcWc = 4.2f;
        public float adrcWo = 15.0f;
        public float adrcB0 = 1.0f;

        [Header("6. 时间最优邦邦控制 (Bang-Bang)")]
        public float bangUmax = 22f;
        public float bangDeadzone = 0.12f;
        public float bangNearDamp = 5.0f;

        [Header("防倒跑非完整约束（生物形态默认生效）")]
        [Tooltip("勾选后生物禁止倒退奔跑，必须先转向再加速，并施加侧向抓地力抑制螃蟹横移")]
        public bool enableNonHolonomicConstraint = true;
        public float turnSpeedDeg = 280f;
        [Range(0.05f, 0.6f)] public float lateralControlScale = 0.22f;
        [Range(2f, 20f)] public float lateralGripDamping = 9.5f;
        public float maxReverseSpeed = 0.05f;
        public float startleRecoilMaxSpeed = 0.45f;

        [Header("三阶段自主躲避 AI（炮台/威胁对抗）")]
        public bool enableAutonomousEvasion = true;
        [Tooltip("可选：拖入场景中的炮台或威胁源 Transform")]
        public Transform threatSource;
        public float threatDetectRadius = 18f;
        [Tooltip("威胁持续瞄准多久后触发受惊躲避（秒）")]
        public float lockTriggerSeconds = 0.85f;
        public float startleDuration = 0.16f;
        public float sprintDuration = 0.85f;
        public float jukeDuration = 0.55f;
        public float evasionDistance = 5.2f;
        public float evasionCooldown = 1.1f;
        public float arenaClampRadius = 13.5f;

        [Header("扰动测试")]
        public bool enableCrosswind = false;
        public Vector2 windForce = new Vector2(8.5f, 2.0f);
        public float impulseStrength = 26f;

        [Header("步态、地形翻越与机身动态")]
        public float stepDistanceThreshold = 0.68f;
        public float stepHeight = 0.38f;
        [Tooltip("翻越阶梯台地或陡坡时，按高度差额外抬腿的系数")]
        public float climbExtraLiftFactor = 0.65f;
        public float baseStepSpeed = 5.2f;
        public float velocityLeadTime = 0.16f;
        public float tiltFromAccel = 1.25f;
        public float slopeAlignmentWeight = 0.78f;
        public bool useBuiltIn2BoneIK = true;

        [Header("足部配置（六足填 6 条，四足填 4 条；可在右上角菜单一键填充预设）")]
        public LegRig[] legs = new LegRig[6];

        [Header("双翼程序化驱动（六足翼龙专用，可选）")]
        public Transform leftWingBone;
        public Transform rightWingBone;
        public float wingBaseFlapFreq = 3.2f;
        public float wingSpeedFlapGain = 1.15f;
        public float wingIdleAmplitudeDeg = 12f;
        public float wingSprintAmplitudeDeg = 38f;
        public float wingStartleFlareDeg = 46f;
        public float wingBankRollGain = 18f;

        [Header("可选：颈部、头部与脊柱尾巴骨骼链")]
        public Transform neckBone;
        public Transform headBone;
        [Tooltip("从躯干中部向尾尖依次拖入骨骼")]
        public Transform[] spineTailBones;
        public float spineWiggleGain = 3.2f;
        public float spinePhaseLag = 0.85f;
        public float headLookWeight = 0.65f;

        [Header("调试可视化 (Scene Gizmos)")]
        public bool drawGizmos = true;

        // ===== Public Telemetry (供 HUD / 示波器脚本读取) =====
        public float InstantError { get; private set; }
        public float CurrentSpeed => _vel.magnitude;
        public Vector2 LastControlAccel => _lastControlU;
        public Vector2 EstimatedDisturbance => _esoZ3;
        public EvasionStage CurrentEvasionStage => _evadeStage;
        public float PanicLevel => _panicLevel;

        // ===== Internal Physics & Control State =====
        private Vector2 _pos;
        private Vector2 _vel;
        private Vector2 _acc;
        private Vector2 _lastControlU;
        private Vector2 _prevTargetPos;
        private Vector2 _pidIntegral;
        private Vector2 _esoZ1, _esoZ2, _esoZ3;
        private Vector2[] _mpcPreview = new Vector2[24];
        private int _mpcPreviewCount;

        private float _bodyY;
        private float _yaw; // radians
        private float _pitch;
        private float _roll;
        private float _gaitClock;
        private float _wingPhase;
        private float _panicLevel;

        // Cached initial local rotations for additive procedural bone animation
        private Quaternion _leftWingBaseRot = Quaternion.identity;
        private Quaternion _rightWingBaseRot = Quaternion.identity;
        private Quaternion _neckBaseRot = Quaternion.identity;
        private Quaternion _headBaseRot = Quaternion.identity;
        private Quaternion[] _spineBaseRots;

        // Evasion AI runtime
        private EvasionStage _evadeStage = EvasionStage.Calm;
        private float _evadeTimer;
        private float _evadeCooldownTimer;
        private float _lockAccumTimer;
        private float _evadeSign = 1f;
        private Vector2 _evadeWaypoint;
        private Vector2 _lastThreatPos2D;

        private void Awake()
        {
            if (legs == null || legs.Length == 0)
            {
                if (morph == CreatureMorph.HexapodDrake) ApplyHexapodDrakePreset();
                else if (morph == CreatureMorph.QuadrupedLizard) ApplyQuadrupedLizardPreset();
                else ApplyQuadrupedRobotPreset();
            }
        }

        private void Start()
        {
            _pos = new Vector2(transform.position.x, transform.position.z);
            _bodyY = SampleGroundHeight(_pos.x, _pos.y, out _) + restBodyHeight;
            _yaw = transform.eulerAngles.y * Mathf.Deg2Rad;

            Vector2 initTarget = GetBaseTargetPos2D();
            _prevTargetPos = initTarget;
            _esoZ1 = _pos;
            _esoZ2 = Vector2.zero;
            _esoZ3 = Vector2.zero;

            CacheBoneBaseRotations();
            InitializeLegs();
        }

        private void CacheBoneBaseRotations()
        {
            if (leftWingBone != null) _leftWingBaseRot = leftWingBone.localRotation;
            if (rightWingBone != null) _rightWingBaseRot = rightWingBone.localRotation;
            if (neckBone != null) _neckBaseRot = neckBone.localRotation;
            if (headBone != null) _headBaseRot = headBone.localRotation;

            if (spineTailBones != null && spineTailBones.Length > 0)
            {
                _spineBaseRots = new Quaternion[spineTailBones.Length];
                for (int i = 0; i < spineTailBones.Length; i++)
                {
                    _spineBaseRots[i] = spineTailBones[i] != null ? spineTailBones[i].localRotation : Quaternion.identity;
                }
            }
        }

        private void InitializeLegs()
        {
            if (legs == null) return;
            foreach (var leg in legs)
            {
                if (leg == null) continue;
                if (leg.hipBone != null && leg.kneeBone != null && leg.footBone != null)
                {
                    leg.upperLength = Mathf.Max(0.15f, Vector3.Distance(leg.hipBone.position, leg.kneeBone.position));
                    leg.lowerLength = Mathf.Max(0.15f, Vector3.Distance(leg.kneeBone.position, leg.footBone.position));
                }

                Vector3 worldRest = LocalToWorldFoot(leg.restOffsetLocal);
                worldRest.y = SampleGroundHeight(worldRest.x, worldRest.z, out _);
                leg.currentFootWorld = worldRest;
                leg.startFootWorld = worldRest;
                leg.targetFootWorld = worldRest;
                leg.isStepping = false;
                leg.stepProgress = 1f;
            }
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.04f);
            if (dt <= 1e-5f) return;

            // 1. 更新三阶段自主躲避 AI，决定当前有效目标点
            Vector2 effectiveTarget = UpdateEvasionAndTarget(dt);
            Vector2 targetVel = (effectiveTarget - _prevTargetPos) / dt;
            _prevTargetPos = effectiveTarget;

            // 2. 运行现代控制算法，输出期望平面加速度 u
            Vector2 u = ComputeControlAcceleration(effectiveTarget, targetVel, dt);
            u = Vector2.ClampMagnitude(u, maxAcceleration);
            _lastControlU = u;

            // 3. 外部持续侧风扰动
            Vector2 dist = enableCrosswind ? windForce : Vector2.zero;

            // 4. 生物防倒跑非完整约束 vs 机械全向动力学
            bool useBioConstraint = enableNonHolonomicConstraint && morph != CreatureMorph.QuadrupedRobot;
            if (useBioConstraint)
            {
                StepNonHolonomicBiologicalPhysics(u, dist, effectiveTarget, dt);
            }
            else
            {
                _acc = u + dist;
                _vel += _acc * dt;
                _vel *= Mathf.Max(0f, 1f - linearDrag * dt);
                _pos += _vel * dt;
                UpdateHolonomicYaw(dt);
            }

            // 数值安全保护
            if (!IsFinite(_pos) || !IsFinite(_vel))
            {
                _pos = new Vector2(transform.position.x, transform.position.z);
                _vel = Vector2.zero;
                _acc = Vector2.zero;
            }

            InstantError = Vector2.Distance(effectiveTarget, _pos);

            // 5. 更新步态（四足对角 / 六足交错三角）与复杂地形落脚点
            UpdateGaitAndFeet(dt);

            // 6. 机身高度、坡面法线拟合与加减速俯仰/侧倾
            UpdateBodyTransform(dt);

            // 7. 求解每条腿的 2-Bone IK（或驱动外部 Animation Rigging Target）
            UpdateLegsIK();

            // 8. 驱动双翼、颈头预瞄与脊柱尾巴次级运动
            UpdateWings(dt);
            UpdateSpineHeadTail(effectiveTarget, dt);
        }

        // =========================================================================
        // 外部交互 API（可在你的炮台/伤害/测试脚本中直接调用）
        // =========================================================================

        /// <summary>施加瞬时侧向物理冲击（用于测试控制算法抗扰恢复能力）</summary>
        [ContextMenu("测试：施加侧向冲击")]
        public void ApplyLateralImpulse()
        {
            float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            _vel += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (impulseStrength * 0.28f);
            _panicLevel = Mathf.Min(1f, _panicLevel + 0.65f);
        }

        /// <summary>外部炮台开火或激光擦身时调用，立即触发三阶段生物躲避</summary>
        public void NotifyIncomingThreat(Vector3 threatWorldPos)
        {
            _lastThreatPos2D = new Vector2(threatWorldPos.x, threatWorldPos.z);
            if (!enableAutonomousEvasion) return;

            if (_evadeStage == EvasionStage.Calm && _evadeCooldownTimer <= 0f)
            {
                BeginStartleStage();
            }
            else if (_evadeStage == EvasionStage.Sprint && _evadeTimer > 0.25f)
            {
                BeginJukeStage();
            }
        }

        [ContextMenu("测试：触发一次受惊躲避")]
        public void TriggerStartle()
        {
            Vector3 fakeThreat = threatSource != null
                ? threatSource.position
                : transform.position + transform.forward * 8f;
            NotifyIncomingThreat(fakeThreat);
        }

        // =========================================================================
        // 三阶段自主躲避 AI (Startle -> Sprint -> Juke)
        // =========================================================================

        private Vector2 GetBaseTargetPos2D()
        {
            if (target != null) return new Vector2(target.position.x, target.position.z);
            return new Vector2(transform.position.x, transform.position.z);
        }

        private Vector2 UpdateEvasionAndTarget(float dt)
        {
            Vector2 baseTarget = GetBaseTargetPos2D();
            _evadeCooldownTimer = Mathf.Max(0f, _evadeCooldownTimer - dt);

            if (!enableAutonomousEvasion)
            {
                _evadeStage = EvasionStage.Calm;
                _panicLevel = Mathf.MoveTowards(_panicLevel, 0f, dt * 1.4f);
                return baseTarget;
            }

            // 自动感知场景中的威胁源（例如炮台）
            if (threatSource != null)
            {
                Vector2 t2D = new Vector2(threatSource.position.x, threatSource.position.z);
                float distToThreat = Vector2.Distance(_pos, t2D);
                if (distToThreat <= threatDetectRadius)
                {
                    _lastThreatPos2D = t2D;
                    _lockAccumTimer += dt;
                    if (_evadeStage == EvasionStage.Calm && _evadeCooldownTimer <= 0f && _lockAccumTimer >= lockTriggerSeconds)
                    {
                        BeginStartleStage();
                    }
                }
                else
                {
                    _lockAccumTimer = Mathf.Max(0f, _lockAccumTimer - dt * 1.5f);
                }
            }

            switch (_evadeStage)
            {
                case EvasionStage.Calm:
                    _panicLevel = Mathf.MoveTowards(_panicLevel, 0f, dt * 1.2f);
                    return baseTarget;

                case EvasionStage.Startle:
                    _evadeTimer += dt;
                    _panicLevel = Mathf.MoveTowards(_panicLevel, 1f, dt * 8f);
                    if (_evadeTimer >= startleDuration)
                    {
                        BeginSprintStage();
                    }
                    // 受惊瞬间略微停顿/微退，蓄力转身
                    return _pos;

                case EvasionStage.Sprint:
                    _evadeTimer += dt;
                    _panicLevel = Mathf.MoveTowards(_panicLevel, 0.85f, dt * 2f);
                    if (_evadeTimer >= sprintDuration || Vector2.Distance(_pos, _evadeWaypoint) < 0.75f)
                    {
                        // 若威胁仍在近处，接一次二次变向 Juke；否则回到 Calm
                        if (threatSource != null && Vector2.Distance(_pos, _lastThreatPos2D) < threatDetectRadius * 0.75f)
                        {
                            BeginJukeStage();
                        }
                        else
                        {
                            EndEvasion();
                        }
                    }
                    return _evadeWaypoint;

                case EvasionStage.Juke:
                    _evadeTimer += dt;
                    _panicLevel = Mathf.MoveTowards(_panicLevel, 0.7f, dt * 1.8f);
                    if (_evadeTimer >= jukeDuration || Vector2.Distance(_pos, _evadeWaypoint) < 0.75f)
                    {
                        EndEvasion();
                    }
                    return _evadeWaypoint;

                default:
                    return baseTarget;
            }
        }

        private void BeginStartleStage()
        {
            _evadeStage = EvasionStage.Startle;
            _evadeTimer = 0f;
            _lockAccumTimer = 0f;
            _panicLevel = 1f;
            _evadeSign = UnityEngine.Random.value > 0.5f ? 1f : -1f;
        }

        private void BeginSprintStage()
        {
            _evadeStage = EvasionStage.Sprint;
            _evadeTimer = 0f;
            _evadeWaypoint = ComputeLateralEscapePoint(_evadeSign, evasionDistance);
        }

        private void BeginJukeStage()
        {
            _evadeStage = EvasionStage.Juke;
            _evadeTimer = 0f;
            _evadeSign = -_evadeSign;
            _evadeWaypoint = ComputeLateralEscapePoint(_evadeSign, evasionDistance * 0.72f);
        }

        private void EndEvasion()
        {
            _evadeStage = EvasionStage.Calm;
            _evadeTimer = 0f;
            _evadeCooldownTimer = evasionCooldown;
        }

        private Vector2 ComputeLateralEscapePoint(float sideSign, float dist)
        {
            Vector2 fromThreat = _pos - _lastThreatPos2D;
            if (fromThreat.sqrMagnitude < 1e-4f) fromThreat = new Vector2(Mathf.Sin(_yaw), Mathf.Cos(_yaw));
            fromThreat.Normalize();

            // 垂直于炮台瞄准线的侧向逃逸矢量 + 少量远离分量
            Vector2 perp = new Vector2(-fromThreat.y, fromThreat.x) * sideSign;
            Vector2 escapeDir = (perp * 0.85f + fromThreat * 0.35f).normalized;
            Vector2 candidate = _pos + escapeDir * dist;

            // 防止逃出竞技场边界
            if (candidate.magnitude > arenaClampRadius)
            {
                candidate = candidate.normalized * arenaClampRadius;
            }
            return candidate;
        }

        // =========================================================================
        // 生物非完整约束（解决倒着跑与螃蟹横移）
        // =========================================================================

        private void StepNonHolonomicBiologicalPhysics(Vector2 u, Vector2 dist, Vector2 effectiveTarget, float dt)
        {
            Vector2 fwd = new Vector2(Mathf.Sin(_yaw), Mathf.Cos(_yaw));
            Vector2 right = new Vector2(Mathf.Cos(_yaw), -Mathf.Sin(_yaw));

            float uFwd = Vector2.Dot(u, fwd);
            float uLat = Vector2.Dot(u, right);
            float vFwd = Vector2.Dot(_vel, fwd);

            // 1. 禁止倒退奔跑：前进时允许急刹车，速度降下来后阻断倒退加速
            if (uFwd < 0f)
            {
                if (vFwd > 0.2f)
                {
                    uFwd = Mathf.Max(uFwd, -26f); // 急刹
                }
                else
                {
                    uFwd = _evadeStage == EvasionStage.Startle ? Mathf.Max(uFwd, -1.8f) : 0f;
                }
            }
            else
            {
                // 2. 按朝向对齐度平滑节流：目标在身后时先转身再全力冲刺
                Vector2 toTarget = effectiveTarget - _pos;
                if (toTarget.magnitude > 0.35f)
                {
                    float align = Vector2.Dot(toTarget.normalized, fwd);
                    float throttle = Mathf.Clamp((align + 0.25f) / 1.05f, 0.12f, 1.0f);
                    uFwd *= throttle;
                }
            }

            // 3. 强侧向爪部抓地力：大幅抑制横移控制分量
            uLat *= lateralControlScale;

            Vector2 effU = fwd * uFwd + right * uLat;
            _acc = effU + dist;
            _vel += _acc * dt;

            // 4. 在速度空间再次投影：强侧滑阻尼 + 硬限制倒退速度
            vFwd = Vector2.Dot(_vel, fwd);
            float vLat = Vector2.Dot(_vel, right);

            vLat *= Mathf.Exp(-lateralGripDamping * dt);
            float minAllowedFwd = _evadeStage == EvasionStage.Startle ? -startleRecoilMaxSpeed : -maxReverseSpeed;
            if (vFwd < minAllowedFwd) vFwd = minAllowedFwd;

            _vel = (fwd * vFwd + right * vLat) * Mathf.Max(0f, 1f - linearDrag * dt);
            _pos += _vel * dt;

            // 5. 朝向驱动：优先转向目标/意图方向，确保始终朝前奔跑
            Vector2 desiredDir = effectiveTarget - _pos;
            if (desiredDir.sqrMagnitude < 0.16f && _vel.sqrMagnitude > 0.04f)
            {
                desiredDir = _vel;
            }
            if (desiredDir.sqrMagnitude > 0.02f)
            {
                float targetYaw = Mathf.Atan2(desiredDir.x, desiredDir.y);
                float maxTurnRad = turnSpeedDeg * Mathf.Deg2Rad * (_evadeStage != EvasionStage.Calm ? 1.45f : 1f) * dt;
                float delta = Mathf.DeltaAngle(_yaw * Mathf.Rad2Deg, targetYaw * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                _yaw += Mathf.Clamp(delta, -maxTurnRad, maxTurnRad);
            }
        }

        private void UpdateHolonomicYaw(float dt)
        {
            if (_vel.sqrMagnitude > 0.09f)
            {
                float targetYaw = Mathf.Atan2(_vel.x, _vel.y);
                float delta = Mathf.DeltaAngle(_yaw * Mathf.Rad2Deg, targetYaw * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                _yaw += delta * Mathf.Min(1f, dt * 6f);
            }
        }

        // =========================================================================
        // 6 种现代控制理论算法
        // =========================================================================

        private Vector2 ComputeControlAcceleration(Vector2 targetPos, Vector2 targetVel, float dt)
        {
            Vector2 err = targetPos - _pos;
            _mpcPreviewCount = 0;

            switch (algorithm)
            {
                case ControlAlgorithm.SecondOrder:
                {
                    float w = 2f * Mathf.PI * soFrequency;
                    float k1 = soDamping / (Mathf.PI * soFrequency);
                    float k2 = 1f / (w * w);
                    float k3 = soResponse * soDamping / (2f * Mathf.PI * soFrequency);
                    return (targetPos + k3 * targetVel - _pos - k1 * _vel) / Mathf.Max(1e-4f, k2);
                }

                case ControlAlgorithm.PID:
                {
                    _pidIntegral += err * dt;
                    _pidIntegral = Vector2.ClampMagnitude(_pidIntegral, pidIntegralClamp);
                    return pidKp * err + pidKi * _pidIntegral + pidKd * (targetVel - _vel);
                }

                case ControlAlgorithm.SMC:
                {
                    Vector2 eDot = targetVel - _vel;
                    Vector2 s = eDot + smcSlopeC * err;
                    Vector2 sat = new Vector2(
                        Mathf.Clamp(s.x / Mathf.Max(0.05f, smcBoundaryPhi), -1f, 1f),
                        Mathf.Clamp(s.y / Mathf.Max(0.05f, smcBoundaryPhi), -1f, 1f)
                    );
                    return smcSlopeC * eDot + smcGainEps * sat;
                }

                case ControlAlgorithm.MPC:
                    return SolveMPC(targetPos, targetVel);

                case ControlAlgorithm.ADRC:
                {
                    float beta1 = 3f * adrcWo;
                    float beta2 = 3f * adrcWo * adrcWo;
                    float beta3 = adrcWo * adrcWo * adrcWo;

                    Vector2 eObs = _esoZ1 - _pos;
                    _esoZ1 += (_esoZ2 - beta1 * eObs) * dt;
                    _esoZ2 += (_esoZ3 - beta2 * eObs + adrcB0 * _lastControlU) * dt;
                    _esoZ3 += (-beta3 * eObs) * dt;

                    float kp = adrcWc * adrcWc;
                    float kd = 2f * adrcWc;
                    Vector2 u0 = kp * (targetPos - _esoZ1) + kd * (targetVel - _esoZ2);
                    return (u0 - _esoZ3) / Mathf.Max(0.1f, adrcB0);
                }

                case ControlAlgorithm.BangBang:
                    return new Vector2(
                        ComputeBangAxis(err.x, -_vel.x),
                        ComputeBangAxis(err.y, -_vel.y)
                    );

                default:
                    return Vector2.zero;
            }
        }

        private float ComputeBangAxis(float e, float eDot)
        {
            if (Mathf.Abs(e) < bangDeadzone && Mathf.Abs(eDot) < 0.35f)
            {
                return e * 12f + eDot * bangNearDamp;
            }
            float sw = e + (eDot * Mathf.Abs(eDot)) / (2f * Mathf.Max(1f, bangUmax));
            return sw >= 0f ? bangUmax : -bangUmax;
        }

        private Vector2 SolveMPC(Vector2 targetPos, Vector2 targetVel)
        {
            float h = Mathf.Max(0.02f, mpcStepDt);
            int N = Mathf.Clamp(mpcHorizon, 6, _mpcPreview.Length);
            float p00 = mpcWeightQ, p01 = 0f, p11 = mpcWeightQ * 0.2f;
            float k0 = 0f, k1 = 0f;

            for (int i = 0; i < N; i++)
            {
                float b0 = 0.5f * h * h;
                float b1 = h;
                float pb0 = p00 * b0 + p01 * b1;
                float pb1 = p01 * b0 + p11 * b1;
                float denom = mpcWeightR + b0 * pb0 + b1 * pb1;

                float a00 = 1f, a01 = h, a11 = 1f;
                float pa00 = p00 * a00;
                float pa01 = p00 * a01 + p01 * a11;
                float pa10 = p01 * a00;
                float pa11 = p01 * a01 + p11 * a11;

                k0 = (b0 * pa00 + b1 * pa10) / denom;
                k1 = (b0 * pa01 + b1 * pa11) / denom;

                float np00 = mpcWeightQ + a00 * pa00 - k0 * (b0 * pa00 + b1 * pa10);
                float np01 = a00 * pa01 - k0 * (b0 * pa01 + b1 * pa11);
                float np11 = mpcWeightQ * 0.12f + a01 * pa01 + a11 * pa11 - k1 * (b0 * pa01 + b1 * pa11);
                p00 = np00; p01 = np01; p11 = np11;
            }

            Vector2 u = -k0 * (_pos - targetPos) - k1 * (_vel - targetVel);
            u = Vector2.ClampMagnitude(u, mpcInputLimit);

            // 生成预测轨迹供 Gizmo 可视化
            Vector2 sp = _pos, sv = _vel;
            _mpcPreviewCount = N;
            for (int i = 0; i < N; i++)
            {
                Vector2 ui = Vector2.ClampMagnitude(-k0 * (sp - targetPos) - k1 * (sv - targetVel), mpcInputLimit);
                sp += sv * h + 0.5f * ui * h * h;
                sv += ui * h;
                _mpcPreview[i] = sp;
            }
            return u;
        }

        // =========================================================================
        // 步态调度（四足对角 / 六足交错三角）与复杂地形落脚
        // =========================================================================

        private void UpdateGaitAndFeet(float dt)
        {
            if (legs == null || legs.Length == 0) return;

            float speed = _vel.magnitude;
            _gaitClock += dt * (2.6f + speed * 1.15f);

            bool pair0Stepping = false;
            bool pair1Stepping = false;
            foreach (var leg in legs)
            {
                if (leg != null && leg.isStepping)
                {
                    if (leg.gaitPair == 0) pair0Stepping = true;
                    else pair1Stepping = true;
                }
            }

            float dynamicStepSpeed = baseStepSpeed + speed * 0.72f + _panicLevel * 2.2f;

            foreach (var leg in legs)
            {
                if (leg == null) continue;

                // 计算理想落脚点（叠加前瞻速度偏移）
                Vector3 idealWorld = LocalToWorldFoot(leg.restOffsetLocal);
                idealWorld.x += _vel.x * velocityLeadTime;
                idealWorld.z += _vel.y * velocityLeadTime;
                idealWorld.y = SampleGroundHeight(idealWorld.x, idealWorld.z, out _);

                if (!leg.isStepping)
                {
                    float flatDist = Vector2.Distance(
                        new Vector2(leg.currentFootWorld.x, leg.currentFootWorld.z),
                        new Vector2(idealWorld.x, idealWorld.z)
                    );
                    float heightDiff = Mathf.Abs(idealWorld.y - leg.currentFootWorld.y);

                    bool otherPairBusy = (leg.gaitPair == 0) ? pair1Stepping : pair0Stepping;
                    // 只有另一组支撑脚稳定着地时（或拉扯过大强制迈步），当前组才抬脚
                    if ((!otherPairBusy && (flatDist > stepDistanceThreshold || heightDiff > 0.45f))
                        || flatDist > stepDistanceThreshold * 1.95f)
                    {
                        leg.isStepping = true;
                        leg.stepProgress = 0f;
                        leg.startFootWorld = leg.currentFootWorld;
                        leg.targetFootWorld = idealWorld;
                        if (leg.gaitPair == 0) pair0Stepping = true;
                        else pair1Stepping = true;
                    }
                }
                else
                {
                    leg.stepProgress += dt * dynamicStepSpeed;
                    // 实时微调空中落点以跟上急转弯
                    leg.targetFootWorld = Vector3.Lerp(leg.targetFootWorld, idealWorld, Mathf.Min(1f, dt * 8f));

                    float t = Mathf.Clamp01(leg.stepProgress);
                    float smooth = t * t * (3f - 2f * t);
                    Vector3 foot = Vector3.Lerp(leg.startFootWorld, leg.targetFootWorld, smooth);

                    // 翻越阶梯巨石时按高差自适应增加抬腿高度
                    float climbDelta = Mathf.Abs(leg.targetFootWorld.y - leg.startFootWorld.y);
                    float arcHeight = stepHeight + climbDelta * climbExtraLiftFactor;
                    foot.y += Mathf.Sin(t * Mathf.PI) * arcHeight;
                    leg.currentFootWorld = foot;

                    if (t >= 1f)
                    {
                        leg.isStepping = false;
                        leg.currentFootWorld = leg.targetFootWorld;
                    }
                }
            }
        }

        // =========================================================================
        // 机身姿态、坡面拟合与次级运动
        // =========================================================================

        private void UpdateBodyTransform(float dt)
        {
            float centerGroundY = SampleGroundHeight(_pos.x, _pos.y, out Vector3 groundNormal);

            // 结合所有着地脚的平均高度，防止翻越狭窄岩脊时腹部穿模
            float avgFootY = centerGroundY;
            int validFeet = 0;
            if (legs != null)
            {
                float sumY = 0f;
                foreach (var leg in legs)
                {
                    if (leg == null) continue;
                    sumY += SampleGroundHeight(leg.currentFootWorld.x, leg.currentFootWorld.z, out _);
                    validFeet++;
                }
                if (validFeet > 0) avgFootY = sumY / validFeet;
            }

            float baseGround = Mathf.Max(centerGroundY, avgFootY * 0.7f + centerGroundY * 0.3f);
            float crouchOffset = (_evadeStage == EvasionStage.Startle) ? -0.14f : 0f;
            float bob = Mathf.Sin(_gaitClock * 2f) * Mathf.Min(0.055f, _vel.magnitude * 0.012f);
            float targetY = baseGround + restBodyHeight + crouchOffset + bob;
            _bodyY = Mathf.Lerp(_bodyY, targetY, Mathf.Min(1f, dt * 11f));

            // 将世界加速度与地形法线投影到机身局部坐标系，计算俯仰与侧倾
            Vector3 fwd = new Vector3(Mathf.Sin(_yaw), 0f, Mathf.Cos(_yaw));
            Vector3 right = new Vector3(Mathf.Cos(_yaw), 0f, -Mathf.Sin(_yaw));
            Vector3 acc3 = new Vector3(_acc.x, 0f, _acc.y);

            float accelPitch = Mathf.Clamp(Vector3.Dot(acc3, fwd) * tiltFromAccel * 0.008f, -0.28f, 0.28f);
            float accelRoll = Mathf.Clamp(-Vector3.Dot(acc3, right) * tiltFromAccel * 0.011f, -0.35f, 0.35f);

            float slopePitch = -Mathf.Asin(Mathf.Clamp(Vector3.Dot(groundNormal, fwd), -0.65f, 0.65f)) * slopeAlignmentWeight;
            float slopeRoll = Mathf.Asin(Mathf.Clamp(Vector3.Dot(groundNormal, right), -0.65f, 0.65f)) * slopeAlignmentWeight;

            _pitch = Mathf.Lerp(_pitch, accelPitch + slopePitch, Mathf.Min(1f, dt * 9f));
            _roll = Mathf.Lerp(_roll, accelRoll + slopeRoll, Mathf.Min(1f, dt * 9f));

            transform.position = new Vector3(_pos.x, _bodyY, _pos.y);
            transform.rotation = Quaternion.Euler(_pitch * Mathf.Rad2Deg, _yaw * Mathf.Rad2Deg, _roll * Mathf.Rad2Deg);
        }

        private void UpdateLegsIK()
        {
            if (legs == null) return;
            foreach (var leg in legs)
            {
                if (leg == null) continue;

                if (leg.externalIkTarget != null)
                {
                    leg.externalIkTarget.position = leg.currentFootWorld;
                }

                if (useBuiltIn2BoneIK && leg.hipBone != null && leg.kneeBone != null && leg.footBone != null)
                {
                    Vector3 hipPos = leg.hipBone.position;
                    Vector3 poleWorld = transform.TransformDirection(leg.poleDirLocal).normalized;
                    Vector3 kneePos = SolveTwoBoneIK(hipPos, leg.currentFootWorld, poleWorld, leg.upperLength, leg.lowerLength);

                    AimBoneAt(leg.hipBone, kneePos, poleWorld);
                    AimBoneAt(leg.kneeBone, leg.currentFootWorld, poleWorld);
                    leg.footBone.position = leg.currentFootWorld;
                }
            }
        }

        private void UpdateWings(float dt)
        {
            if (leftWingBone == null && rightWingBone == null) return;

            float speed = _vel.magnitude;
            float freq = wingBaseFlapFreq + speed * wingSpeedFlapGain + _panicLevel * 4.5f;
            _wingPhase += dt * freq;

            float amp = Mathf.Lerp(wingIdleAmplitudeDeg, wingSprintAmplitudeDeg, Mathf.Clamp01(speed / 7f));
            float flapDeg = Mathf.Sin(_wingPhase) * amp;
            float flareDeg = (_evadeStage == EvasionStage.Startle ? wingStartleFlareDeg : _panicLevel * 24f);
            float bankDeg = _roll * Mathf.Rad2Deg * (wingBankRollGain / 25f);

            if (leftWingBone != null)
            {
                Quaternion flap = Quaternion.Euler(0f, -flareDeg * 0.35f, flapDeg + flareDeg * 0.55f + bankDeg);
                leftWingBone.localRotation = _leftWingBaseRot * flap;
            }
            if (rightWingBone != null)
            {
                Quaternion flap = Quaternion.Euler(0f, flareDeg * 0.35f, -(flapDeg + flareDeg * 0.55f) + bankDeg);
                rightWingBone.localRotation = _rightWingBaseRot * flap;
            }
        }

        private void UpdateSpineHeadTail(Vector2 effectiveTarget, float dt)
        {
            float speed = _vel.magnitude;

            // 颈部与头部预瞄目标（或警惕地看向威胁源）
            Vector2 lookTarget2D = (_evadeStage == EvasionStage.Startle) ? _lastThreatPos2D : effectiveTarget;
            Vector2 toLook = lookTarget2D - _pos;
            float lookYawOffset = 0f;
            if (toLook.sqrMagnitude > 0.25f)
            {
                float desiredYawDeg = Mathf.Atan2(toLook.x, toLook.y) * Mathf.Rad2Deg;
                lookYawOffset = Mathf.Clamp(Mathf.DeltaAngle(_yaw * Mathf.Rad2Deg, desiredYawDeg), -45f, 45f) * headLookWeight;
            }

            if (neckBone != null)
            {
                Quaternion targetNeck = _neckBaseRot * Quaternion.Euler(0f, lookYawOffset * 0.45f, 0f);
                neckBone.localRotation = Quaternion.Slerp(neckBone.localRotation, targetNeck, Mathf.Min(1f, dt * 10f));
            }
            if (headBone != null)
            {
                Quaternion targetHead = _headBaseRot * Quaternion.Euler(0f, lookYawOffset * 0.55f, 0f);
                headBone.localRotation = Quaternion.Slerp(headBone.localRotation, targetHead, Mathf.Min(1f, dt * 12f));
            }

            // 脊柱与尾巴行波摆动
            if (spineTailBones != null && _spineBaseRots != null)
            {
                float wiggleAmp = Mathf.Min(18f, (0.4f + speed * 0.85f) * spineWiggleGain);
                for (int i = 0; i < spineTailBones.Length; i++)
                {
                    if (spineTailBones[i] == null) continue;
                    float wave = Mathf.Sin(_gaitClock - i * spinePhaseLag) * wiggleAmp * (0.65f + i * 0.18f);
                    spineTailBones[i].localRotation = _spineBaseRots[i] * Quaternion.Euler(0f, wave, 0f);
                }
            }
        }

        // =========================================================================
        // 数学与地形工具函数
        // =========================================================================

        private Vector3 LocalToWorldFoot(Vector3 localOffset)
        {
            float c = Mathf.Cos(_yaw);
            float s = Mathf.Sin(_yaw);
            float wx = _pos.x + localOffset.x * c + localOffset.z * s;
            float wz = _pos.y - localOffset.x * s + localOffset.z * c;
            return new Vector3(wx, _bodyY, wz);
        }

        private float SampleGroundHeight(float x, float z, out Vector3 normal)
        {
            Vector3 origin = new Vector3(x, _bodyY + raycastUpOffset, z);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, raycastDistance, groundLayer, QueryTriggerInteraction.Ignore))
            {
                normal = hit.normal;
                return hit.point.y;
            }
            normal = Vector3.up;
            return 0f;
        }

        private static Vector3 SolveTwoBoneIK(Vector3 hip, Vector3 foot, Vector3 poleDir, float l1, float l2)
        {
            Vector3 toFoot = foot - hip;
            float dist = Mathf.Clamp(toFoot.magnitude, 0.05f, (l1 + l2) * 0.995f);
            Vector3 dir = toFoot.normalized;

            float cosA = Mathf.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist), -1f, 1f);
            float sinA = Mathf.Sqrt(Mathf.Max(0f, 1f - cosA * cosA));

            Vector3 bendDir = poleDir - dir * Vector3.Dot(poleDir, dir);
            if (bendDir.sqrMagnitude < 1e-4f) bendDir = Vector3.up;
            bendDir.Normalize();

            return hip + dir * (cosA * l1) + bendDir * (sinA * l1);
        }

        private static void AimBoneAt(Transform bone, Vector3 targetPos, Vector3 upHint)
        {
            Vector3 dir = targetPos - bone.position;
            if (dir.sqrMagnitude > 1e-6f)
            {
                bone.rotation = Quaternion.LookRotation(dir.normalized, upHint);
            }
        }

        private static bool IsFinite(Vector2 v)
        {
            return !(float.IsNaN(v.x) || float.IsInfinity(v.x) || float.IsNaN(v.y) || float.IsInfinity(v.y));
        }

        // =========================================================================
        // Inspector 一键形态预设（ContextMenu）
        // =========================================================================

        [ContextMenu("自动填充六足翼龙预设 (6腿交错三角步态)")]
        public void ApplyHexapodDrakePreset()
        {
            morph = CreatureMorph.HexapodDrake;
            restBodyHeight = 0.72f;
            enableNonHolonomicConstraint = true;
            legs = new[]
            {
                new LegRig { name = "FL", gaitPair = 0, restOffsetLocal = new Vector3(-1.32f, 0f,  1.05f), poleDirLocal = new Vector3(-0.7f, 0.75f,  0.2f) },
                new LegRig { name = "FR", gaitPair = 1, restOffsetLocal = new Vector3( 1.32f, 0f,  1.05f), poleDirLocal = new Vector3( 0.7f, 0.75f,  0.2f) },
                new LegRig { name = "ML", gaitPair = 1, restOffsetLocal = new Vector3(-1.42f, 0f, -0.06f), poleDirLocal = new Vector3(-0.8f, 0.65f,  0.0f) },
                new LegRig { name = "MR", gaitPair = 0, restOffsetLocal = new Vector3( 1.42f, 0f, -0.06f), poleDirLocal = new Vector3( 0.8f, 0.65f,  0.0f) },
                new LegRig { name = "BL", gaitPair = 0, restOffsetLocal = new Vector3(-1.30f, 0f, -1.12f), poleDirLocal = new Vector3(-0.7f, 0.75f, -0.2f) },
                new LegRig { name = "BR", gaitPair = 1, restOffsetLocal = new Vector3( 1.30f, 0f, -1.12f), poleDirLocal = new Vector3( 0.7f, 0.75f, -0.2f) },
            };
        }

        [ContextMenu("自动填充四足蜥蜴预设 (4腿对角步态)")]
        public void ApplyQuadrupedLizardPreset()
        {
            morph = CreatureMorph.QuadrupedLizard;
            restBodyHeight = 0.54f;
            enableNonHolonomicConstraint = true;
            legs = new[]
            {
                new LegRig { name = "FL", gaitPair = 0, restOffsetLocal = new Vector3(-1.02f, 0f,  0.72f), poleDirLocal = new Vector3(-0.9f, 0.35f,  0.1f) },
                new LegRig { name = "FR", gaitPair = 1, restOffsetLocal = new Vector3( 1.02f, 0f,  0.72f), poleDirLocal = new Vector3( 0.9f, 0.35f,  0.1f) },
                new LegRig { name = "BL", gaitPair = 1, restOffsetLocal = new Vector3(-1.02f, 0f, -0.92f), poleDirLocal = new Vector3(-0.9f, 0.35f, -0.1f) },
                new LegRig { name = "BR", gaitPair = 0, restOffsetLocal = new Vector3( 1.02f, 0f, -0.92f), poleDirLocal = new Vector3( 0.9f, 0.35f, -0.1f) },
            };
        }

        [ContextMenu("自动填充机械四足预设 (4腿全向)")]
        public void ApplyQuadrupedRobotPreset()
        {
            morph = CreatureMorph.QuadrupedRobot;
            restBodyHeight = 0.92f;
            enableNonHolonomicConstraint = false;
            legs = new[]
            {
                new LegRig { name = "FL", gaitPair = 0, restOffsetLocal = new Vector3(-1.18f, 0f,  1.05f), poleDirLocal = new Vector3(-0.4f, 0.9f,  0.2f) },
                new LegRig { name = "FR", gaitPair = 1, restOffsetLocal = new Vector3( 1.18f, 0f,  1.05f), poleDirLocal = new Vector3( 0.4f, 0.9f,  0.2f) },
                new LegRig { name = "BL", gaitPair = 1, restOffsetLocal = new Vector3(-1.18f, 0f, -1.05f), poleDirLocal = new Vector3(-0.4f, 0.9f, -0.2f) },
                new LegRig { name = "BR", gaitPair = 0, restOffsetLocal = new Vector3( 1.18f, 0f, -1.05f), poleDirLocal = new Vector3( 0.4f, 0.9f, -0.2f) },
            };
        }

        // =========================================================================
        // Scene View 调试 Gizmos
        // =========================================================================

        private void OnDrawGizmos()
        {
            if (!drawGizmos || !Application.isPlaying) return;

            // 落脚点与步态分组着色（Pair 0: 青色，Pair 1: 琥珀色）
            if (legs != null)
            {
                foreach (var leg in legs)
                {
                    if (leg == null) continue;
                    Gizmos.color = leg.gaitPair == 0 ? new Color(0.22f, 0.74f, 0.97f) : new Color(0.98f, 0.75f, 0.14f);
                    Gizmos.DrawSphere(leg.currentFootWorld, 0.08f);
                    if (leg.isStepping)
                    {
                        Gizmos.DrawWireSphere(leg.targetFootWorld, 0.12f);
                        Gizmos.DrawLine(leg.currentFootWorld, leg.targetFootWorld);
                    }
                }
            }

            Vector3 bodyPos = transform.position;

            // 控制加速度矢量（青绿色）
            Gizmos.color = Color.green;
            Gizmos.DrawLine(bodyPos, bodyPos + new Vector3(_lastControlU.x, 0f, _lastControlU.y) * 0.12f);

            // ADRC 扰动估计矢量（紫色）
            if (algorithm == ControlAlgorithm.ADRC && _esoZ3.sqrMagnitude > 0.25f)
            {
                Gizmos.color = new Color(0.75f, 0.35f, 1f);
                Gizmos.DrawLine(bodyPos + Vector3.up * 0.5f, bodyPos + Vector3.up * 0.5f - new Vector3(_esoZ3.x, 0f, _esoZ3.y) * 0.12f);
            }

            // MPC 预测轨迹（橙黄色）
            if (algorithm == ControlAlgorithm.MPC && _mpcPreviewCount > 1)
            {
                Gizmos.color = new Color(1f, 0.65f, 0.1f);
                for (int i = 0; i < _mpcPreviewCount - 1; i++)
                {
                    Vector3 a = new Vector3(_mpcPreview[i].x, _bodyY, _mpcPreview[i].y);
                    Vector3 b = new Vector3(_mpcPreview[i + 1].x, _bodyY, _mpcPreview[i + 1].y);
                    Gizmos.DrawLine(a, b);
                }
            }

            // 自主躲避状态与逃逸目标点（红色）
            if (_evadeStage != EvasionStage.Calm)
            {
                Gizmos.color = Color.red;
                Vector3 wp = new Vector3(_evadeWaypoint.x, _bodyY, _evadeWaypoint.y);
                Gizmos.DrawWireSphere(wp, 0.35f);
                Gizmos.DrawLine(bodyPos, wp);
            }
        }
    }
}