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
    /// Service for managing anti-passback rules.
    /// </summary>
    public class AntiPassbackService : IAntiPassbackService
    {
        private readonly ConcurrentDictionary<string, ConcurrentDictionary<int, AntiPassbackZone>> _deviceZones;
        private readonly ConcurrentDictionary<string, UserPassbackState> _userStates;
        private readonly ConcurrentBag<AntiPassbackViolation> _violations;
        private readonly ILogger _logger;

        public event EventHandler<AntiPassbackViolation> OnViolation;

        public AntiPassbackService(ILogger<AntiPassbackService> logger = null)
        {
            _deviceZones = new ConcurrentDictionary<string, ConcurrentDictionary<int, AntiPassbackZone>>();
            _userStates = new ConcurrentDictionary<string, UserPassbackState>();
            _violations = new ConcurrentBag<AntiPassbackViolation>();
            _logger = logger;
        }

        public Task<OperationResult> ConfigureZoneAsync(
            string deviceId,
            AntiPassbackZone zone,
            CancellationToken ct = default)
        {
            var deviceZones = _deviceZones.GetOrAdd(deviceId,
                _ => new ConcurrentDictionary<int, AntiPassbackZone>());

            deviceZones[zone.ZoneId] = zone;

            _logger?.LogInformation(
                "Configured anti-passback zone {ZoneId} ({Mode}) on device {DeviceId}",
                zone.ZoneId, zone.Mode, deviceId);

            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult<IEnumerable<AntiPassbackZone>>> GetZonesAsync(
            string deviceId,
            CancellationToken ct = default)
        {
            if (_deviceZones.TryGetValue(deviceId, out var zones))
            {
                return Task.FromResult(OperationResult<IEnumerable<AntiPassbackZone>>.Ok(zones.Values.ToList()));
            }

            return Task.FromResult(OperationResult<IEnumerable<AntiPassbackZone>>.Ok(Enumerable.Empty<AntiPassbackZone>()));
        }

        public Task<OperationResult<AntiPassbackZone>> GetZoneAsync(
            string deviceId,
            int zoneId,
            CancellationToken ct = default)
        {
            if (_deviceZones.TryGetValue(deviceId, out var zones) &&
                zones.TryGetValue(zoneId, out var zone))
            {
                return Task.FromResult(OperationResult<AntiPassbackZone>.Ok(zone));
            }

            return Task.FromResult(OperationResult<AntiPassbackZone>.Fail($"Zone not found: {zoneId}"));
        }

        public Task<OperationResult> DeleteZoneAsync(
            string deviceId,
            int zoneId,
            CancellationToken ct = default)
        {
            if (_deviceZones.TryGetValue(deviceId, out var zones))
            {
                zones.TryRemove(zoneId, out _);
            }

            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult<UserPassbackState>> GetUserStateAsync(
            string userId,
            CancellationToken ct = default)
        {
            if (_userStates.TryGetValue(userId, out var state))
            {
                return Task.FromResult(OperationResult<UserPassbackState>.Ok(state));
            }

            return Task.FromResult(OperationResult<UserPassbackState>.Ok(new UserPassbackState { UserId = userId }));
        }

        public Task<OperationResult> ResetUserStateAsync(
            string userId,
            CancellationToken ct = default)
        {
            _userStates.TryRemove(userId, out _);
            _logger?.LogInformation("Reset passback state for user {UserId}", userId);
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> ResetZoneAsync(
            int zoneId,
            CancellationToken ct = default)
        {
            var usersToReset = _userStates.Values
                .Where(s => s.CurrentZoneId == zoneId)
                .Select(s => s.UserId)
                .ToList();

            foreach (var userId in usersToReset)
            {
                _userStates.TryRemove(userId, out _);
            }

            _logger?.LogInformation("Reset passback state for {Count} users in zone {ZoneId}", usersToReset.Count, zoneId);
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult<IEnumerable<AntiPassbackViolation>>> GetViolationsAsync(
            DateTime? from = null,
            DateTime? to = null,
            string userId = null,
            int? zoneId = null,
            CancellationToken ct = default)
        {
            var results = _violations.AsEnumerable();

            if (from.HasValue)
                results = results.Where(v => v.Timestamp >= from.Value);

            if (to.HasValue)
                results = results.Where(v => v.Timestamp <= to.Value);

            if (!string.IsNullOrEmpty(userId))
                results = results.Where(v => v.UserId == userId);

            if (zoneId.HasValue)
                results = results.Where(v => v.ZoneId == zoneId.Value);

            return Task.FromResult(OperationResult<IEnumerable<AntiPassbackViolation>>.Ok(
                results.OrderByDescending(v => v.Timestamp).ToList()));
        }

        public Task<OperationResult<bool>> ValidateAccessAsync(
            string userId,
            int doorId,
            bool isEntry,
            CancellationToken ct = default)
        {
            // Find zone containing this door
            AntiPassbackZone zone = null;
            string deviceId = null;

            foreach (var kvp in _deviceZones)
            {
                foreach (var z in kvp.Value.Values)
                {
                    if ((isEntry && z.EntryDoors.Contains(doorId)) ||
                        (!isEntry && z.ExitDoors.Contains(doorId)))
                    {
                        zone = z;
                        deviceId = kvp.Key;
                        break;
                    }
                }
                if (zone != null) break;
            }

            if (zone == null || zone.Mode == AntiPassbackMode.Disabled)
            {
                return Task.FromResult(OperationResult<bool>.Ok(true));
            }

            var userState = _userStates.GetOrAdd(userId, _ => new UserPassbackState { UserId = userId });

            // Check for violation
            bool isViolation = false;
            string violationType = null;

            if (isEntry)
            {
                // Check if already inside
                if (userState.IsInside && userState.CurrentZoneId == zone.ZoneId && !zone.AllowMultipleEntries)
                {
                    isViolation = true;
                    violationType = "Already inside zone";
                }
            }
            else
            {
                // Check if requires entry before exit
                if (zone.RequireEntryBeforeExit && !userState.IsInside)
                {
                    isViolation = true;
                    violationType = "Exit without entry";
                }
            }

            // Check timed anti-passback
            if (zone.Mode == AntiPassbackMode.Timed && zone.ResetTimeout.HasValue)
            {
                var lastTime = isEntry ? userState.LastEntryTime : userState.LastExitTime;
                if (lastTime.HasValue && DateTime.UtcNow - lastTime.Value < zone.ResetTimeout.Value)
                {
                    isViolation = true;
                    violationType = "Timed restriction active";
                }
            }

            if (isViolation)
            {
                var violation = new AntiPassbackViolation
                {
                    Timestamp = DateTime.UtcNow,
                    UserId = userId,
                    ZoneId = zone.ZoneId,
                    ZoneName = zone.Name,
                    DoorId = doorId,
                    DeviceId = deviceId,
                    Mode = zone.Mode,
                    AccessGranted = zone.Mode == AntiPassbackMode.Soft,
                    ViolationType = violationType
                };

                _violations.Add(violation);
                OnViolation?.Invoke(this, violation);

                _logger?.LogWarning(
                    "Anti-passback violation: User {UserId} at door {DoorId} - {ViolationType}",
                    userId, doorId, violationType);

                // Soft mode allows access despite violation
                return Task.FromResult(OperationResult<bool>.Ok(zone.Mode == AntiPassbackMode.Soft));
            }

            return Task.FromResult(OperationResult<bool>.Ok(true));
        }

        public Task<OperationResult> RecordAccessAsync(
            string userId,
            int doorId,
            bool isEntry,
            CancellationToken ct = default)
        {
            var userState = _userStates.GetOrAdd(userId, _ => new UserPassbackState { UserId = userId });

            // Find zone containing this door
            int? zoneId = null;
            foreach (var deviceZones in _deviceZones.Values)
            {
                foreach (var zone in deviceZones.Values)
                {
                    if ((isEntry && zone.EntryDoors.Contains(doorId)) ||
                        (!isEntry && zone.ExitDoors.Contains(doorId)))
                    {
                        zoneId = zone.ZoneId;
                        break;
                    }
                }
                if (zoneId.HasValue) break;
            }

            if (isEntry)
            {
                userState.LastEntryTime = DateTime.UtcNow;
                userState.IsInside = true;
                userState.CurrentZoneId = zoneId;
            }
            else
            {
                userState.LastExitTime = DateTime.UtcNow;
                userState.IsInside = false;
                userState.CurrentZoneId = null;
            }

            userState.LastDoorId = doorId;

            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> SetEnabledAsync(
            string deviceId,
            bool enabled,
            CancellationToken ct = default)
        {
            if (_deviceZones.TryGetValue(deviceId, out var zones))
            {
                foreach (var zone in zones.Values)
                {
                    zone.Mode = enabled ? zone.Mode : AntiPassbackMode.Disabled;
                }
            }

            return Task.FromResult(OperationResult.Ok());
        }
    }
}
