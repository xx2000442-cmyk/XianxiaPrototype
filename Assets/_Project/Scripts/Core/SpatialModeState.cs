using System;

namespace Xianxia.Core
{
    public enum SpatialCameraMode
    {
        Outdoor = 0,
        Flight = 1,
        Indoor = 2,
        BenchFocus = 3
    }

    /// <summary>
    /// Pure C# spatial state machine with hysteresis buffering to eliminate doorway camera jitter.
    /// </summary>
    public sealed class SpatialModeController
    {
        private readonly float _confirmDelaySeconds;
        private int _indoorZoneCount;
        private bool _flightRequested;
        private bool _benchFocusActive;
        private bool _confirmedIndoor;
        private bool _preferFirstPersonOutdoors;
        private float _indoorTransitionTimer;

        public SpatialCameraMode CurrentMode { get; private set; } = SpatialCameraMode.Outdoor;
        public int CurrentFloorLevel { get; private set; }
        public bool IsConfirmedIndoor => _confirmedIndoor;
        public bool PreferFirstPersonOutdoors => _preferFirstPersonOutdoors;
        public bool IsFirstPersonActive =>
            _preferFirstPersonOutdoors && (CurrentMode == SpatialCameraMode.Outdoor || CurrentMode == SpatialCameraMode.Flight);

        public event Action<SpatialCameraMode, SpatialCameraMode> OnModeChanged;

        public void SetOutdoorFirstPerson(bool enabled)
        {
            _preferFirstPersonOutdoors = enabled;
        }

        public void SetFloorLevel(int floorLevel)
        {
            CurrentFloorLevel = Math.Max(0, floorLevel);
        }

        public SpatialModeController(float confirmDelaySeconds = 0.25f)
        {
            _confirmDelaySeconds = confirmDelaySeconds >= 0f ? confirmDelaySeconds : 0.25f;
        }

        public void EnterIndoorZone(int floorLevel)
        {
            _indoorZoneCount++;
            CurrentFloorLevel = floorLevel;
        }

        public void ExitIndoorZone()
        {
            _indoorZoneCount = Math.Max(0, _indoorZoneCount - 1);
            if (_indoorZoneCount == 0)
            {
                _benchFocusActive = false;
            }
        }

        public void SetFlightRequested(bool flying)
        {
            _flightRequested = flying;
            if (flying)
            {
                _benchFocusActive = false;
            }
        }

        public void SetBenchFocus(bool focused)
        {
            _benchFocusActive = focused && (_confirmedIndoor || _indoorZoneCount > 0);
        }

        public SpatialCameraMode Tick(float deltaTime)
        {
            bool rawIndoor = _indoorZoneCount > 0 && !_flightRequested;
            if (rawIndoor != _confirmedIndoor)
            {
                _indoorTransitionTimer += Math.Max(0f, deltaTime);
                if (_indoorTransitionTimer >= _confirmDelaySeconds)
                {
                    _confirmedIndoor = rawIndoor;
                    _indoorTransitionTimer = 0f;
                }
            }
            else
            {
                _indoorTransitionTimer = 0f;
            }

            SpatialCameraMode nextMode = ResolveTargetMode();
            if (nextMode != CurrentMode)
            {
                SpatialCameraMode previous = CurrentMode;
                CurrentMode = nextMode;
                OnModeChanged?.Invoke(previous, nextMode);
            }

            return CurrentMode;
        }

        private SpatialCameraMode ResolveTargetMode()
        {
            if (_flightRequested)
            {
                return SpatialCameraMode.Flight;
            }

            if (_benchFocusActive)
            {
                return SpatialCameraMode.BenchFocus;
            }

            return _confirmedIndoor ? SpatialCameraMode.Indoor : SpatialCameraMode.Outdoor;
        }
    }
}
