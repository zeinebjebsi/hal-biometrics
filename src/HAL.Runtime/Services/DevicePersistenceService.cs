using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace HAL.Runtime.Services
{
    /// <summary>
    /// Persists device connection configs to disk so they survive service restarts.
    /// </summary>
    public class DevicePersistenceService
    {
        private readonly string _filePath;
        private readonly object _lock = new object();

        public DevicePersistenceService(string filePath = null)
        {
            _filePath = filePath ?? Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "devices.json");
        }

        public string FilePath => _filePath;

        public List<PersistedDevice> LoadAll()
        {
            lock (_lock)
            {
                try
                {
                    if (!File.Exists(_filePath))
                        return new List<PersistedDevice>();

                    var json = File.ReadAllText(_filePath);
                    return JsonConvert.DeserializeObject<List<PersistedDevice>>(json)
                           ?? new List<PersistedDevice>();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DevicePersistence] Failed to load: {ex.Message}");
                    return new List<PersistedDevice>();
                }
            }
        }

        public void Save(PersistedDevice device)
        {
            lock (_lock)
            {
                try
                {
                    var devices = LoadAll();
                    devices.RemoveAll(d =>
                        d.IpAddress == device.IpAddress && d.Port == device.Port);
                    devices.Add(device);
                    File.WriteAllText(_filePath,
                        JsonConvert.SerializeObject(devices, Formatting.Indented));
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DevicePersistence] Failed to save: {ex.Message}");
                }
            }
        }

        public void Remove(string ipAddress, int port)
        {
            lock (_lock)
            {
                try
                {
                    var devices = LoadAll();
                    devices.RemoveAll(d => d.IpAddress == ipAddress && d.Port == port);
                    File.WriteAllText(_filePath,
                        JsonConvert.SerializeObject(devices, Formatting.Indented));
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DevicePersistence] Failed to remove: {ex.Message}");
                }
            }
        }
    }

    public class PersistedDevice
    {
        public string IpAddress { get; set; }
        public int Port { get; set; }
        public string VendorName { get; set; }
        public Dictionary<string, object> Options { get; set; }
    }
}
