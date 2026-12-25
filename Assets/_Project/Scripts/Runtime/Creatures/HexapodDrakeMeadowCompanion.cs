using ProceduralControl;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Meadow companion driver for the rigged Hexapod Drake:
    /// registers as a foliage wind interactor, steers follow/patrol anchor safely outside the Alchemy Hall,
    /// and exposes live algorithm cycling (H), patrol toggle (Shift+H), and startle/impulse testing (J).
    /// </summary>
    public sealed class HexapodDrakeMeadowCompanion : MonoBehaviour
    {
        public ProceduralCreatureController controller;
        public Transform playerTarget;
        public bool followPlayer = true;
        public float followDistance = 5.4f;
        public Vector2 pavilionAvoidHalf = new Vector2(17.2f, 15.2f);
        public float foliageInteractorRadius = 2.3f;

        private Transform _anchor;
        private float _patrolTime;
        private string _toastText;
        private float _toastTimer;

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
                        followPlayer = !followPlayer;
                        ShowToast(followPlayer ? "翼龙模式：跟随修士" : "翼龙模式：草海巡游");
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

            Vector3 desired;
            if (followPlayer && playerTarget != null)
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
