using ProceduralControl;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Xianxia.Runtime
{
    public enum DrakeCompanionMode { Follow = 0, Patrol = 1, FlightRace = 2 }

    /// <summary>
    /// Meadow companion driver for the rigged Hexapod Drake:
    /// registers as a foliage wind interactor, injects fluid wind wakes when running/flaring,
    /// steers follow/patrol/flight-race anchor safely outside the courtyard &amp; stone lanterns,
    /// and exposes live algorithm cycling (H), mode toggle (Shift+H), and startle/impulse testing (J).
    /// </summary>
    public sealed class HexapodDrakeMeadowCompanion : MonoBehaviour
    {
        public ProceduralCreatureController controller;
        public Transform playerTarget;
        public CultivatorController cultivator;
        public FluidWindFieldController fluidWind;
        public DrakeCompanionMode mode = DrakeCompanionMode.Follow;
        public bool autoRaceWhenFlying = true;
        public bool followPlayer = true;
        public float followDistance = 5.4f;
        public Vector2 pavilionAvoidHalf = new Vector2(17.2f, 15.2f);
        public float foliageInteractorRadius = 2.3f;

        public bool IsRacing { get; private set; }

        private Transform _anchor;
        private float _patrolTime;
        private string _toastText;
        private float _toastTimer;
        private bool _appliedRaceTuning;

        private void OnEnable()
        {
            FoliageWindGlobals.RegisterInteractor(transform, foliageInteractorRadius);
        }

        private void OnDisable()
        {
            FoliageWindGlobals.UnregisterInteractor(transform);
        }

        private void Start()
        {
            if (controller == null) controller = GetComponent<ProceduralCreatureController>();
            if (cultivator == null && playerTarget != null) cultivator = playerTarget.GetComponent<CultivatorController>();
            if (fluidWind == null) fluidWind = Object.FindAnyObjectByType<FluidWindFieldController>();
            var go = new GameObject("DrakeFollowAnchor");
            go.hideFlags = HideFlags.HideAndDontSave;
            _anchor = go.transform;
            _anchor.position = transform.position;
            if (controller != null) controller.target = _anchor;
        }

        private void OnDestroy()
        {
            if (_anchor != null) Destroy(_anchor.gameObject);
        }

        private void Update()
        {
            if (controller == null || _anchor == null) return;
            _patrolTime += Time.deltaTime;
            _toastTimer = Mathf.Max(0f, _toastTimer - Time.deltaTime);

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.hKey.wasPressedThisFrame)
                {
                    if (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed)
                    {
                        mode = (DrakeCompanionMode)(((int)mode + 1) % 3);
                        followPlayer = mode == DrakeCompanionMode.Follow;
                        string lbl = mode == DrakeCompanionMode.Follow ? "跟随修士" : (mode == DrakeCompanionMode.Patrol ? "草海巡游" : "御剑竞速");
                        ShowToast($"翼龙模式：{lbl}");
                    }
                    else
                    {
                        int next = ((int)controller.algorithm + 1) % 6;
                        controller.algorithm = (ControlAlgorithm)next;
                        ShowToast($"翼龙控制算法：{GetAlgoLabel(controller.algorithm)}");
                    }
                }
                if (kb.jKey.wasPressedThisFrame)
                {
                    Vector3 threat = playerTarget != null ? playerTarget.position : transform.position + transform.forward * 6f;
                    controller.NotifyIncomingThreat(threat);
                    controller.ApplyLateralImpulse();
                    ShowToast("翼龙受惊：三阶段规避 + 展翼冲刺");
                }
            }

            bool racing = (mode == DrakeCompanionMode.FlightRace) || (autoRaceWhenFlying && cultivator != null && cultivator.IsFlying);
            IsRacing = racing;
            if (racing != _appliedRaceTuning)
            {
                _appliedRaceTuning = racing;
                controller.maxAcceleration = racing ? 68f : 42f;
                controller.baseStepSpeed = racing ? 8.2f : 5.2f;
                controller.wingSprintAmplitudeDeg = racing ? 48f : 38f;
                controller.stepDistanceThreshold = racing ? 0.85f : 0.68f;
            }

            Vector3 desired;
            if (racing && playerTarget != null)
            {
                Vector3 fwd = (cultivator != null && cultivator.CurrentVelocity.sqrMagnitude > 1f)
                    ? new Vector3(cultivator.CurrentVelocity.x, 0f, cultivator.CurrentVelocity.z).normalized
                    : playerTarget.forward;
                fwd.y = 0f; if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                desired = playerTarget.position + fwd * 9.0f + right * 4.8f;
            }
            else if (mode == DrakeCompanionMode.Follow && playerTarget != null)
            {
                Vector3 backLeft = -playerTarget.forward * (followDistance * 0.85f) - playerTarget.right * (followDistance * 0.55f);
                desired = playerTarget.position + backLeft;
            }
            else
            {
                float x = -19f + Mathf.Sin(_patrolTime * 0.32f) * 10f;
                float z = -12f + Mathf.Sin(_patrolTime * 0.64f) * 12f;
                desired = new Vector3(x, transform.position.y, z);
            }
            _anchor.position = ClampOutsidePavilion(desired);

            if (fluidWind != null && (controller.CurrentSpeed > 1.2f || controller.PanicLevel > 0.2f))
            {
                Vector3 fwd = transform.forward;
                Vector2 posXZ = new Vector2(transform.position.x, transform.position.z);
                Vector2 velXZ = new Vector2(fwd.x, fwd.z).normalized * controller.CurrentSpeed;
                fluidWind.AddTransientSplat(posXZ, 2.8f + controller.PanicLevel * 1.4f, controller.PanicLevel * 6.5f, velXZ * 0.9f, 3.2f + controller.PanicLevel * 4.5f);
            }
        }

        private Vector3 ClampOutsidePavilion(Vector3 p)
        {
            if (Mathf.Abs(p.x) < pavilionAvoidHalf.x && Mathf.Abs(p.z) < pavilionAvoidHalf.y)
            {
                float dx = pavilionAvoidHalf.x - Mathf.Abs(p.x);
                float dz = pavilionAvoidHalf.y - Mathf.Abs(p.z);
                if (dx < dz) p.x = (p.x >= 0f ? 1f : -1f) * pavilionAvoidHalf.x;
                else p.z = (p.z >= 0f ? 1f : -1f) * pavilionAvoidHalf.y;
            }
            return p;
        }

        private void ShowToast(string msg) { _toastText = msg; _toastTimer = 3.0f; }

        private static string GetAlgoLabel(ControlAlgorithm a) => a switch
        {
            ControlAlgorithm.SecondOrder => "二阶动力学 (SecondOrder)",
            ControlAlgorithm.PID => "经典 PID",
            ControlAlgorithm.SMC => "滑模控制 (SMC)",
            ControlAlgorithm.MPC => "模型预测 (MPC)",
            ControlAlgorithm.ADRC => "自抗扰 (ADRC)",
            ControlAlgorithm.BangBang => "时间最优 (Bang-Bang)",
            _ => a.ToString()
        };

        private void OnGUI()
        {
            if (_toastTimer <= 0f || string.IsNullOrEmpty(_toastText)) return;
            float w = 360f, h = 36f;
            GUI.Box(new Rect((Screen.width - w) * 0.5f, Screen.height - 122f, w, h), _toastText);
        }
    }
}
