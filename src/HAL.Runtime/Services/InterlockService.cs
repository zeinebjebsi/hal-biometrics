using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HAL.Abstractions;
using HAL.Core.Results;
using Microsoft.Extensions.Logging;

namespace HAL.Runtime.Services
{
    /// <summary>
    /// Service for managing door interlocks and mantraps.
    /// </summary>
    public class InterlockService : IInterlockService
    {
        private readonly ConcurrentDictionary<string, ConcurrentDictionary<int, InterlockGroup>> _deviceGroups;
        private readonly ConcurrentDictionary<string, ConcurrentDictionary<int, MantrapConfig>> _deviceMantraps;
        private readonly ConcurrentDictionary<string, ConcurrentDictionary<int, MantrapState>> _mantrapStates;
        private readonly ConcurrentBag<InterlockEvent> _events;
        private readonly ILogger _logger;

        public event EventHandler<InterlockEvent> OnInterlockEvent;

        public InterlockService(ILogger<InterlockService> logger = null)
        {
            _deviceGroups = new ConcurrentDictionary<string, ConcurrentDictionary<int, InterlockGroup>>();
            _deviceMantraps = new ConcurrentDictionary<string, ConcurrentDictionary<int, MantrapConfig>>();
            _mantrapStates = new ConcurrentDictionary<string, ConcurrentDictionary<int, MantrapState>>();
            _events = new ConcurrentBag<InterlockEvent>();
            _logger = logger;
        }

        #region Interlock Groups

        public Task<OperationResult> ConfigureGroupAsync(
            string deviceId,
            InterlockGroup group,
            CancellationToken ct = default)
        {
            var groups = _deviceGroups.GetOrAdd(deviceId,
                _ => new ConcurrentDictionary<int, InterlockGroup>());

            groups[group.GroupId] = group;

            _logger?.LogInformation(
                "Configured interlock group {GroupId} ({Type}) on device {DeviceId}",
                group.GroupId, group.Type, deviceId);

            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult<IEnumerable<InterlockGroup>>> GetGroupsAsync(
            string deviceId,
            CancellationToken ct = default)
        {
            if (_deviceGroups.TryGetValue(deviceId, out var groups))
            {
                return Task.FromResult(OperationResult<IEnumerable<InterlockGroup>>.Ok(groups.Values.ToList()));
            }

            return Task.FromResult(OperationResult<IEnumerable<InterlockGroup>>.Ok(Enumerable.Empty<InterlockGroup>()));
        }

        public Task<OperationResult<InterlockGroup>> GetGroupAsync(
            string deviceId,
            int groupId,
            CancellationToken ct = default)
        {
            if (_deviceGroups.TryGetValue(deviceId, out var groups) &&
                groups.TryGetValue(groupId, out var group))
            {
                return Task.FromResult(OperationResult<InterlockGroup>.Ok(group));
            }

            return Task.FromResult(OperationResult<InterlockGroup>.Fail($"Group not found: {groupId}"));
        }

        public Task<OperationResult> DeleteGroupAsync(
            string deviceId,
            int groupId,
            CancellationToken ct = default)
        {
            if (_deviceGroups.TryGetValue(deviceId, out var groups))
            {
                groups.TryRemove(groupId, out _);
            }

            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> SetGroupEnabledAsync(
            string deviceId,
            int groupId,
            bool enabled,
            CancellationToken ct = default)
        {
            if (_deviceGroups.TryGetValue(deviceId, out var groups) &&
                groups.TryGetValue(groupId, out var group))
            {
                group.Enabled = enabled;
            }

            return Task.FromResult(OperationResult.Ok());
        }

        #endregion

        #region Mantrap Operations

        public Task<OperationResult> ConfigureMantrapAsync(
            string deviceId,
            MantrapConfig config,
            CancellationToken ct = default)
        {
            var mantraps = _deviceMantraps.GetOrAdd(deviceId,
                _ => new ConcurrentDictionary<int, MantrapConfig>());

            mantraps[config.MantrapId] = config;

            // Initialize state
            var states = _mantrapStates.GetOrAdd(deviceId,
                _ => new ConcurrentDictionary<int, MantrapState>());

            states[config.MantrapId] = new MantrapState
            {
                MantrapId = config.MantrapId,
                EntryLocked = false,
                ExitLocked = true
            };

            _logger?.LogInformation(
                "Configured mantrap {MantrapId} on device {DeviceId}",
                config.MantrapId, deviceId);

            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult<MantrapConfig>> GetMantrapConfigAsync(
            string deviceId,
            int mantrapId,
            CancellationToken ct = default)
        {
            if (_deviceMantraps.TryGetValue(deviceId, out var mantraps) &&
                mantraps.TryGetValue(mantrapId, out var config))
            {
                return Task.FromResult(OperationResult<MantrapConfig>.Ok(config));
            }

            return Task.FromResult(OperationResult<MantrapConfig>.Fail($"Mantrap not found: {mantrapId}"));
        }

        public Task<OperationResult<MantrapState>> GetMantrapStateAsync(
            string deviceId,
            int mantrapId,
            CancellationToken ct = default)
        {
            if (_mantrapStates.TryGetValue(deviceId, out var states) &&
                states.TryGetValue(mantrapId, out var state))
            {
                return Task.FromResult(OperationResult<MantrapState>.Ok(state));
            }

            return Task.FromResult(OperationResult<MantrapState>.Fail($"Mantrap state not found: {mantrapId}"));
        }

        public Task<OperationResult> RequestMantrapEntryAsync(
            string deviceId,
            int mantrapId,
            string userId,
            CancellationToken ct = default)
        {
            if (!_mantrapStates.TryGetValue(deviceId, out var states) ||
                !states.TryGetValue(mantrapId, out var state))
            {
                return Task.FromResult(OperationResult.Fail($"Mantrap not found: {mantrapId}"));
            }

            if (!_deviceMantraps.TryGetValue(deviceId, out var mantraps) ||
                !mantraps.TryGetValue(mantrapId, out var config))
            {
                return Task.FromResult(OperationResult.Fail($"Mantrap config not found: {mantrapId}"));
            }

            // Check if exit door is closed
            if (state.ExitDoorOpen && config.RequireBothDoorsToClose)
            {
                RaiseEvent(deviceId, mantrapId, "Entry denied - exit door open", userId, false);
                return Task.FromResult(OperationResult.Fail("Exit door must be closed before entry"));
            }

            // Check occupancy
            if (state.CurrentOccupancy >= config.MaxOccupancy)
            {
                RaiseEvent(deviceId, mantrapId, "Entry denied - max occupancy", userId, false);
                return Task.FromResult(OperationResult.Fail("Mantrap at maximum occupancy"));
            }

            // Allow entry
            state.EntryDoorOpen = true;
            state.EntryLocked = false;
            state.ExitLocked = true;
            state.Occupied = true;
            state.OccupiedSince = DateTime.UtcNow;
            state.CurrentUserId = userId;
            state.CurrentOccupancy++;

            RaiseEvent(deviceId, mantrapId, "Entry granted", userId, true);

            _logger?.LogInformation("Mantrap {MantrapId} entry granted for user {UserId}", mantrapId, userId);

            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> RequestMantrapExitAsync(
            string deviceId,
            int mantrapId,
            string userId,
            CancellationToken ct = default)
        {
            if (!_mantrapStates.TryGetValue(deviceId, out var states) ||
                !states.TryGetValue(mantrapId, out var state))
            {
                return Task.FromResult(OperationResult.Fail($"Mantrap not found: {mantrapId}"));
            }

            if (!_deviceMantraps.TryGetValue(deviceId, out var mantraps) ||
                !mantraps.TryGetValue(mantrapId, out var config))
            {
                return Task.FromResult(OperationResult.Fail($"Mantrap config not found: {mantrapId}"));
            }

            // Check if entry door is closed
            if (state.EntryDoorOpen && config.RequireBothDoorsToClose)
            {
                RaiseEvent(deviceId, mantrapId, "Exit denied - entry door open", userId, false);
                return Task.FromResult(OperationResult.Fail("Entry door must be closed before exit"));
            }

            // Allow exit
            state.ExitDoorOpen = true;
            state.ExitLocked = false;
            state.EntryLocked = true;

            RaiseEvent(deviceId, mantrapId, "Exit granted", userId, true);

            _logger?.LogInformation("Mantrap {MantrapId} exit granted for user {UserId}", mantrapId, userId);

            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> ResetMantrapAsync(
            string deviceId,
            int mantrapId,
            CancellationToken ct = default)
        {
            if (_mantrapStates.TryGetValue(deviceId, out var states) &&
                states.TryGetValue(mantrapId, out var state))
            {
                state.EntryDoorOpen = false;
                state.ExitDoorOpen = false;
                state.Occupied = false;
                state.CurrentOccupancy = 0;
                state.OccupiedSince = null;
                state.CurrentUserId = null;
                state.EntryLocked = false;
                state.ExitLocked = true;
                state.InEmergencyMode = false;

                RaiseEvent(deviceId, mantrapId, "Mantrap reset", null, true);
            }

            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> ActivateEmergencyModeAsync(
            string deviceId,
            int mantrapId,
            CancellationToken ct = default)
        {
            if (_mantrapStates.TryGetValue(deviceId, out var states) &&
                states.TryGetValue(mantrapId, out var state))
            {
                state.InEmergencyMode = true;
                state.EntryLocked = false;
                state.ExitLocked = false;

                RaiseEvent(deviceId, mantrapId, "Emergency mode activated", null, true);

                _logger?.LogWarning("Mantrap {MantrapId} emergency mode activated", mantrapId);
            }

            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> DeactivateEmergencyModeAsync(
            string deviceId,
            int mantrapId,
            CancellationToken ct = default)
        {
            if (_mantrapStates.TryGetValue(deviceId, out var states) &&
                states.TryGetValue(mantrapId, out var state))
            {
                state.InEmergencyMode = false;

                RaiseEvent(deviceId, mantrapId, "Emergency mode deactivated", null, true);

                _logger?.LogInformation("Mantrap {MantrapId} emergency mode deactivated", mantrapId);
            }

            return Task.FromResult(OperationResult.Ok());
        }

        #endregion

        #region Validation

        public Task<OperationResult<bool>> CanOpenDoorAsync(
            string deviceId,
            int doorId,
            CancellationToken ct = default)
        {
            if (!_deviceGroups.TryGetValue(deviceId, out var groups))
            {
                return Task.FromResult(OperationResult<bool>.Ok(true));
            }

            // Find group containing this door
            var group = groups.Values.FirstOrDefault(g => g.Enabled && g.DoorIds.Contains(doorId));
            if (group == null)
            {
                return Task.FromResult(OperationResult<bool>.Ok(true));
            }

            // Check if any other door in the group is open
            // In a real implementation, this would query actual door states
            // For now, we'll allow the operation

            return Task.FromResult(OperationResult<bool>.Ok(true));
        }

        public Task<OperationResult<IEnumerable<InterlockEvent>>> GetEventsAsync(
            string deviceId,
            DateTime? from = null,
            DateTime? to = null,
            int? groupId = null,
            CancellationToken ct = default)
        {
            var results = _events.AsEnumerable();

            if (!string.IsNullOrEmpty(deviceId))
                results = results.Where(e => e.GroupId.ToString().StartsWith(deviceId));

            if (from.HasValue)
                results = results.Where(e => e.Timestamp >= from.Value);

            if (to.HasValue)
                results = results.Where(e => e.Timestamp <= to.Value);

            if (groupId.HasValue)
                results = results.Where(e => e.GroupId == groupId.Value);

            return Task.FromResult(OperationResult<IEnumerable<InterlockEvent>>.Ok(
                results.OrderByDescending(e => e.Timestamp).ToList()));
        }

        #endregion

        private void RaiseEvent(string deviceId, int groupId, string eventType, string userId, bool accessGranted)
        {
            var evt = new InterlockEvent
            {
                Timestamp = DateTime.UtcNow,
                GroupId = groupId,
                EventType = eventType,
                UserId = userId,
                AccessGranted = accessGranted
            };

            _events.Add(evt);
            OnInterlockEvent?.Invoke(this, evt);
        }
    }
}
