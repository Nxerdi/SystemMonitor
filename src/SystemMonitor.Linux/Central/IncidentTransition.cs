// Drafted by local Strata; nullable handling and recovery continuity corrected during review.
using System;

namespace SystemMonitor.Central
{
    public enum IncidentChange { None, Open, Resolve };

    public class IncidentRuntime
    {
        private bool _active;
        private long? _pendingOpen;
        private long? _pendingResolve;
        private long _startedAt;
        private long _lastSample;

        public bool Active
        {
            get => _active;
            set => _active = value;
        }

        public long? PendingOpen
        {
            get => _pendingOpen;
            set => _pendingOpen = value;
        }

        public long? PendingResolve
        {
            get => _pendingResolve;
            set => _pendingResolve = value;
        }

        public long StartedAt
        {
            get => _startedAt;
            set => _startedAt = value;
        }

        public long LastSample
        {
            get => _lastSample;
            set => _lastSample = value;
        }
    }

    public static class IncidentTransition
    {
        // Step processes one sample and returns the state change that occurred.
        // All timers are in seconds; now is the current timestamp (seconds).
        public static IncidentChange Step(IncidentRuntime state, double? value, double threshold, double hysteresis, int openSeconds, int resolveSeconds, long now)
        {
            // Clamp negative parameters to zero
            if (openSeconds < 0) openSeconds = 0;
            if (resolveSeconds < 0) resolveSeconds = 0;
            if (hysteresis < 0.0) hysteresis = 0.0;

            long lastSample = state.LastSample;
            bool active = state.Active;
            long? pendingOpen = state.PendingOpen;
            long? pendingResolve = state.PendingResolve;
            long startedAt = state.StartedAt;

            // Determine if time went backwards or gap > 60 seconds -> reset pending timers but keep active state
            bool resetPending = false;
            if (lastSample != 0 && (now < lastSample || now - lastSample > 60))
            {
                resetPending = true;
            }

            // Update LastSample every call
            state.LastSample = now;

            // Handle missing/invalid samples: never resolve active incident, discard pending timers
            bool validValue = value != null && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value);
            
            if (!validValue)
            {
                // Discard pending timers on missing samples but keep active state
                state.PendingOpen = null;
                state.PendingResolve = null;
                
                // If time reset condition also applies, ensure pending cleared (already done above)
                if (resetPending)
                {
                    state.PendingOpen = null;
                    state.PendingResolve = null;
                }
                
                return IncidentChange.None;
            }

            double v = value!.Value;

            // Alarm: strictly value > threshold
            bool isAlarm = v > threshold;
            
            // Recovery: value <= threshold - hysteresis
            double recoveryThreshold = threshold - hysteresis;
            bool isRecovery = v <= recoveryThreshold;

            // If time reset condition applies, clear pending timers before processing this sample
            if (resetPending)
            {
                state.PendingOpen = null;
                state.PendingResolve = null;
            }

            // Process based on current active state
            if (!active)
            {
                // Not currently active: look for onset of incident
                if (isAlarm)
                {
                    // First threshold sample sets pending open
                    if (state.PendingOpen == null)
                    {
                        state.PendingOpen = now;
                    }
                    
                    // Check if hold reached
                    long elapsed = now - state.PendingOpen.Value;
                    if (elapsed >= openSeconds)
                    {
                        // Emit Open, set StartedAt to first offending sample
                        state.Active = true;
                        state.StartedAt = state.PendingOpen.Value;
                        state.PendingOpen = null;
                        state.PendingResolve = null;
                        return IncidentChange.Open;
                    }
                }
                else
                {
                    // Not in alarm: clear pending open if unhealthy again (not applicable when inactive, but ensure clean)
                    state.PendingOpen = null;
                }
                
                return IncidentChange.None;
            }
            else
            {
                // Currently active: look for recovery
                if (isRecovery)
                {
                    // Start or continue pending resolve timer
                    if (state.PendingResolve == null)
                    {
                        state.PendingResolve = now;
                    }
                    
                    long elapsed = now - state.PendingResolve.Value;
                    if (elapsed >= resolveSeconds)
                    {
                        // Recovery hold reached: emit Resolve, Active=false
                        state.Active = false;
                        state.PendingOpen = null;
                        state.PendingResolve = null;
                        // Keep StartedAt until caller records elapsed time
                        return IncidentChange.Resolve;
                    }
                }
                else if (isAlarm)
                {
                    // Unhealthy again while active: clear pending recovery
                    state.PendingResolve = null;
                }
                else
                {
                    state.PendingResolve = null;
                    // Recovery requires consecutive healthy samples.
                    // Pending resolve remains if set, pending open should be null when active
                    state.PendingOpen = null;
                }
                
                return IncidentChange.None;
            }
        }
    }
}
