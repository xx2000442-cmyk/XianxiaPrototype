using UnityEngine;
using Xianxia.Core;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Trigger volume feeding the hysteresis-buffered SpatialModeController for a building interior.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class IndoorZoneTrigger : MonoBehaviour
    {
        public int floorLevel = 0;
        public float hysteresisSeconds = 0.25f;
        public BuildingFloorLayer buildingFloorLayer;
        public XianxiaCameraRig cameraRig;
        public CutawayShaderGlobals cutawayGlobals;
        public CultivatorController player;
        public Transform benchFocusAnchor;

        private SpatialModeController _modeController;

        public SpatialCameraMode CurrentMode => _modeController != null ? _modeController.CurrentMode : SpatialCameraMode.Outdoor;
        public bool IsConfirmedIndoor => _modeController != null && _modeController.IsConfirmedIndoor;

        private void Awake()
        {
            BoxCollider col = GetComponent<BoxCollider>();
            col.isTrigger = true;
            _modeController = new SpatialModeController(hysteresisSeconds);
        }

        private void OnEnable()
        {
            if (cameraRig != null)
                cameraRig.OnScrollRequestFirstPerson += HandleScrollFirstPerson;
        }

        private void OnDisable()
        {
            if (cameraRig != null)
                cameraRig.OnScrollRequestFirstPerson -= HandleScrollFirstPerson;
        }

        private void HandleScrollFirstPerson(bool wantFirstPerson)
        {
            if (player != null) player.SetFirstPersonPreference(wantFirstPerson);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (IsPlayerCollider(other))
            {
                _modeController.EnterIndoorZone(floorLevel);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (IsPlayerCollider(other))
            {
                _modeController.ExitIndoorZone();
            }
        }

        private void Update()
        {
            if (_modeController == null) return;

            if (player != null)
            {
                _modeController.SetFlightRequested(player.IsFlying);
                _modeController.SetBenchFocus(player.IsBenchFocused);
                _modeController.SetOutdoorFirstPerson(player.PreferFirstPersonOutdoors);
            }

            SpatialCameraMode mode = _modeController.Tick(Time.deltaTime);
            bool inside = mode == SpatialCameraMode.Indoor || mode == SpatialCameraMode.BenchFocus;

            if (cameraRig != null)
            {
                cameraRig.SetMode(mode, mode == SpatialCameraMode.BenchFocus ? benchFocusAnchor : null);
                cameraRig.SetFirstPerson(_modeController.IsFirstPersonActive);
            }

            if (buildingFloorLayer != null)
            {
                Vector3 fwdXZ = cameraRig != null ? cameraRig.CameraForwardXZ : Vector3.forward;
                buildingFloorLayer.ApplyCutaway(inside, _modeController.CurrentFloorLevel, fwdXZ);
            }

            if (cutawayGlobals != null)
            {
                bool fpActive = cameraRig != null && cameraRig.IsFirstPersonVisualActive;
                cutawayGlobals.cutawayEnabled = !inside && !fpActive;
            }
        }

        private bool IsPlayerCollider(Collider other)
        {
            if (player != null)
            {
                return other.gameObject == player.gameObject || other.transform.IsChildOf(player.transform);
            }
            return other.GetComponentInParent<CultivatorController>() != null;
        }
    }
}
